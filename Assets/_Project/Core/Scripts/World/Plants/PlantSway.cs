using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 플레이어가 지나가면 덤불·풀·알로에 같은 땅 위 식물이 옆으로 밀렸다가 1초쯤 출렁이며 돌아온다(12-31 사용자).
    /// 식물은 지형 나무·디테일이라 오브젝트가 없어서, 미는 자리만 전역 배열로 넘기고 셰이더(Shared PlantSway.hlsl)가 정점을 옮긴다.
    /// 플레이어는 매 프레임 <see cref="Walk"/>로 자리를 알린다: 내 생존자는 사냥(IslandField)이, 다른 사람은 그 아바타(LocalMulti)가.
    /// 모든 PC가 자기 화면의 자리로 계산하므로 네트워크로는 아무것도 보내지 않는다.
    /// </summary>
    public static class PlantSway
    {
        // PlantSway.hlsl의 CE_SWAY_MAX와 같아야 한다.
        const int MaxSpots = 24;
        // 몸이 식물을 미는 반지름(m), 가는 쪽으로 쓸리는 정도.
        const float BodyRadius = 1f, Drag = .35f;
        // 지나간 자리에 이 간격(m)마다 출렁임을 하나 남긴다. 몸이 이만큼 멀어져야 출렁이기 시작한다.
        const float WakeGap = .6f, WakeRelease = .5f;
        // 출렁임: 이어지는 시간(초), 1초에 흔들리는 횟수, 줄어드는 빠르기, 세기.
        const float WakeSeconds = 1.2f, WakeRate = 1.9f, WakeDecay = 3.5f, WakePower = .8f;
        // 베거나 꺾은 덤불은 조금 더 빠르게 떤다.
        const float ShakeRate = 2.6f, ShakePower = .7f;
        // 카메라에서 이보다 먼 자리(m)는 풀도 안 그려지므로 넘기지 않는다.
        const float FarAway = 50f;
        // 한 프레임에 이보다 멀리(m) 옮겨졌으면 걸은 것이 아니라 순간이동이다.
        const float JumpGap = 3f;

        sealed class Walker
        {
            public Vector3 feet, wakeAt, way;
            public int frame;
        }

        struct Wake
        {
            public Vector3 at, way;
            public float radius, age;
            // 이 사람이 아직 위에 서 있으면 출렁이지 않고 기다린다. 덤불을 벤 것이면 null.
            public Walker from;
            public bool live, shake;
        }

        static readonly Dictionary<Object, Walker> walkers = new Dictionary<Object, Walker>();
        static readonly List<Object> gone = new List<Object>();
        // 돌려 쓴다. 넘치면 가장 오래된 것부터 덮는다.
        static readonly Wake[] wakes = new Wake[32];
        static int nextWake;
        static readonly Vector4[] spots = new Vector4[MaxSpots], pushes = new Vector4[MaxSpots];
        static int count;
        static Vector3 eye;

        static readonly int SpotsId = Shader.PropertyToID("_CE_SwaySpots"), PushesId = Shader.PropertyToID("_CE_SwayPushes");
        static readonly int BoundsId = Shader.PropertyToID("_CE_SwayBounds"), CountId = Shader.PropertyToID("_CE_SwayCount");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Clear();

        /// <summary>who가 지금 feet(발밑)에 있다. 식물을 미는 동안 매 프레임 부른다. 부르지 않으면 두 프레임 뒤 빠진다.</summary>
        public static void Walk(Object who, Vector3 feet)
        {
            if (who == null) return;
            if (!walkers.TryGetValue(who, out var w) || (feet - w.feet).sqrMagnitude > JumpGap * JumpGap)
                walkers[who] = w = new Walker { feet = feet, wakeAt = feet };
            var step = new Vector3(feet.x - w.feet.x, 0, feet.z - w.feet.z);
            float speed = Time.deltaTime > 0 ? step.magnitude / Time.deltaTime : 0;
            var way = speed > .2f ? step.normalized * (Drag * Mathf.Clamp01(speed / 3f)) : Vector3.zero;
            w.way = Vector3.Lerp(w.way, way, 1 - Mathf.Exp(-10 * Time.deltaTime));
            w.feet = feet;
            w.frame = Time.frameCount;
            if (Flat(feet, w.wakeAt) < WakeGap * WakeGap) return;
            Add(new Wake { at = w.wakeAt, way = w.way, radius = BodyRadius, from = w });
            w.wakeAt = feet;
        }

        /// <summary>root(뿌리)에 선 덤불을 way 쪽으로 한 번 흔든다(베거나 꺾었을 때). radius: 덤불 전체가 들어가는 반지름(m).</summary>
        public static void Shake(Vector3 root, float radius, Vector3 way)
        {
            if ((root - eye).sqrMagnitude > FarAway * FarAway) return;
            // 참가자는 벤 순간과 방장이 허락한 순간에 두 번 부를 수 있다.
            foreach (var other in wakes)
                if (other.live && other.shake && other.age < .4f && Flat(other.at, root) < .01f) return;
            way.y = 0;
            way = way.sqrMagnitude > 1e-6f ? way.normalized : Vector3.right;
            Add(new Wake { at = root, way = way, radius = radius, shake = true });
        }

        /// <summary>매 프레임 한 번: 출렁임을 진행하고 셰이더에 넘긴다. camera: 보는 자리.</summary>
        public static void Tick(Vector3 camera, float dt)
        {
            eye = camera;
            count = 0;
            gone.Clear();
            foreach (var pair in walkers)
            {
                if (pair.Key == null || Time.frameCount - pair.Value.frame > 1) gone.Add(pair.Key);
                else Put(pair.Value.feet, BodyRadius, pair.Value.way, 1);
            }
            foreach (var who in gone) walkers.Remove(who);

            // 새것부터 담아, 자리가 모자라면 거의 멈춘 오래된 것이 빠진다.
            for (int n = 1; n <= wakes.Length; n++)
            {
                ref var w = ref wakes[(nextWake - n + wakes.Length) % wakes.Length];
                if (!w.live) continue;
                if (w.from != null)
                {
                    if (Time.frameCount - w.from.frame <= 1 && Flat(w.from.feet, w.at) < WakeRelease * WakeRelease) continue;
                    w.from = null;
                }
                w.age += dt;
                if (w.age >= WakeSeconds)
                {
                    w.live = false;
                    continue;
                }
                // 0에서 시작해 밀렸던 반대쪽으로 먼저 넘어갔다가 점점 잦아든다. 끝에서 딱 멈추지 않게 마지막은 0으로 눌러 준다.
                float fade = Mathf.Exp(-WakeDecay * w.age) * (1 - w.age / WakeSeconds);
                if (w.shake) Put(w.at, w.radius, w.way * (Mathf.Sin(w.age * ShakeRate * 2 * Mathf.PI) * fade * ShakePower), 0);
                else
                {
                    float swing = -Mathf.Sin(w.age * WakeRate * 2 * Mathf.PI) * fade * WakePower;
                    Put(w.at, w.radius, w.way * swing, swing);
                }
            }
            Send();
        }

        /// <summary>모두 비운다(섬을 나갈 때).</summary>
        public static void Clear()
        {
            walkers.Clear();
            System.Array.Clear(wakes, 0, wakes.Length);
            count = nextWake = 0;
            Shader.SetGlobalFloat(CountId, 0);
        }

        static void Add(Wake wake)
        {
            wake.live = true;
            wakes[nextWake] = wake;
            nextWake = (nextWake + 1) % wakes.Length;
        }

        static void Put(Vector3 at, float radius, Vector3 way, float outward)
        {
            if (count >= MaxSpots || (at - eye).sqrMagnitude > FarAway * FarAway) return;
            spots[count] = new Vector4(at.x, at.y, at.z, radius);
            pushes[count] = new Vector4(way.x, 0, way.z, outward);
            count++;
        }

        static void Send()
        {
            Shader.SetGlobalFloat(CountId, count);
            if (count == 0) return;
            // 셰이더가 먼 식물을 바로 건너뛰도록 모든 자리를 감싸는 원을 같이 넘긴다.
            Vector4 low = spots[0], high = spots[0];
            for (int i = 1; i < count; i++)
            {
                low = Vector4.Min(low, spots[i]);
                high = Vector4.Max(high, spots[i]);
            }
            var middle = (low + high) * .5f;
            float reach = 0;
            for (int i = 0; i < count; i++) reach = Mathf.Max(reach, Mathf.Sqrt(Flat(spots[i], middle)) + spots[i].w);
            Shader.SetGlobalVector(BoundsId, new Vector4(middle.x, 0, middle.z, reach));
            Shader.SetGlobalVectorArray(SpotsId, spots);
            Shader.SetGlobalVectorArray(PushesId, pushes);
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x, z = a.z - b.z;
            return x * x + z * z;
        }
    }
}
