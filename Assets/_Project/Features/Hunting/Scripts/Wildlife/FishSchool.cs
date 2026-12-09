using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 생존자 근처 얕은 물(바다·연못)에서 헤엄치는 물고기. 돌 창으로 찔러 잡는다(IslandField의 창 낚시).
    /// - 생존자가 물가에 있을 때만 주변 물에 몇 마리를 만들고, 멀어지면 없앤다(섬 전체에 두지 않음).
    /// - 천천히 물속을 돌아다니다가, 낚시 중이면 겨누는 곳 근처로 자주 지나간다. 빗나가면 놀라서 흩어진다.
    /// - 물인지는 IWaterMap(섬 생성)에 묻는다. 연못 수면 높이는 모르므로 가까운 물가 땅 높이를 수면으로 본다.
    /// 로컬 멀티에서는 PC마다 자기 물고기를 따로 본다(동기화하지 않음).
    /// </summary>
    public sealed class FishSchool : System.IDisposable
    {
        /// <summary>날생선 색(은회색). 모닥불 꼬챙이에서 구울 때 이 색에서 갈색으로 바뀐다.</summary>
        public static readonly Color Scales = new Color(.58f, .64f, .68f);
        static readonly Color Back = new Color(.28f, .36f, .4f);

        // 한 번에 있는 물고기 수, 생존자에게서 만드는 거리(m), 이보다 멀면 없앰, 생존자가 물에서 이만큼 안이어야 만듦(모두 임시값).
        const int MaxFish = 5;
        const float SpawnNear = 2f, SpawnFar = 8f, DespawnRange = 25f, WaterSearch = 8f;
        // 수면 바로 아래(.1m)에 있으면 바다 셰이더의 물가 거품(_FoamDistance)에 덮여 하얗게 보여서(12-09) 조금 깊이 헤엄친다.
        // 헤엄 빠르기·놀라 달아나는 빠르기(m/s), 달아나는 시간(초), 수면 아래 깊이(m).
        const float SwimSpeed = .5f, FleeSpeed = 3f, FleeSeconds = 2.5f, SwimDepth = .35f, MinSeaDepth = .55f;
        // 다음 목표까지 거리(m), 낚시 중 겨누는 곳으로 가는 비율, 그 둘레(m).
        const float WanderRange = 2.5f, LureChance = .5f, LureRange = .8f;
        // 이 지점과 앞뒤·좌우 InWaterProbe(m) 모두 바로 옆이 물이어야 물 안으로 본다(물가 땅에 걸치지 않게).
        const float InWaterProbe = .3f, SpawnEvery = .5f;
        static readonly Vector3[] Probes = { Vector3.zero, Vector3.forward, Vector3.back, Vector3.left, Vector3.right };

        sealed class Fish
        {
            public Transform body;
            public Vector3 goal;
            public float speed, flee, wiggle;
        }

        readonly IWaterMap water;
        readonly Transform parent;
        readonly Material paint;
        readonly Mesh mesh;
        readonly List<Fish> fish = new List<Fish>();
        float spawnClock;

        public FishSchool(IWaterMap water, Transform parent, Material paint)
        {
            this.water = water;
            this.parent = parent;
            this.paint = paint;
            mesh = BuildMesh(1);
        }

        /// <summary>물고기 모양(길이 약 .3m × scale, 로컬 +z가 머리). 모닥불 꼬챙이·창끝에도 같은 모양을 쓴다.</summary>
        public static Mesh BuildMesh(float scale)
        {
            var s = new TreeCritters.Sculpt();
            s.Blob(new Vector3(0, 0, .02f) * scale, new Vector3(.04f, .05f, .13f) * scale, Scales, 7, 4);
            s.Blob(new Vector3(0, .02f, .02f) * scale, new Vector3(.03f, .03f, .11f) * scale, Back, 6, 3);
            // 꼬리지느러미: 납작한 두 장.
            s.Cone(new Vector3(0, 0, -.1f) * scale, new Vector3(0, .05f, -.17f) * scale, .015f * scale, Back, 3);
            s.Cone(new Vector3(0, 0, -.1f) * scale, new Vector3(0, -.05f, -.17f) * scale, .015f * scale, Back, 3);
            return s.Build("Fish");
        }

        /// <summary>lure: 낚시 중 겨누는 곳(물고기가 자주 지나감). 낚시 중이 아니면 null.</summary>
        public void Tick(float dt, Vector3 player, Vector3? lure)
        {
            if (water == null) return;
            for (int i = fish.Count - 1; i >= 0; i--)
            {
                var f = fish[i];
                var gap = f.body.position - player;
                gap.y = 0;
                if (gap.sqrMagnitude > DespawnRange * DespawnRange) Remove(i);
                else Swim(f, dt, lure);
            }
            if ((spawnClock -= dt) > 0) return;
            spawnClock = SpawnEvery;
            if (fish.Count < MaxFish && water.WaterNear(player, WaterSearch) != WaterKind.None) TrySpawn(player);
        }

        void TrySpawn(Vector3 player)
        {
            for (int tries = 0; tries < 4; tries++)
            {
                float a = Random.value * Mathf.PI * 2, r = Random.Range(SpawnNear, SpawnFar);
                var at = player + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r;
                if (!SwimPoint(at, player.y, out var point)) continue;
                var body = Body(parent);
                body.position = point;
                body.rotation = Quaternion.Euler(0, Random.value * 360, 0);
                fish.Add(new Fish { body = body, goal = point, speed = SwimSpeed, wiggle = Random.value * 10 });
                return;
            }
        }

        // 인벤토리의 물고기 모델(fish.fbx)이 있으면 그것을, 없으면 예전 코드 모양을 쓴다.
        Transform Body(Transform under)
        {
            var model = ItemModelShape.Fish(ResourceType.Fish, "Fish", under);
            if (model != null)
            {
                return model;
            }
            var body = new GameObject("Fish", typeof(MeshFilter), typeof(MeshRenderer)).transform;
            body.SetParent(under, false);
            body.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = body.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = paint;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return body;
        }

        void Swim(Fish f, float dt, Vector3? lure)
        {
            f.flee -= dt;
            f.wiggle += dt * (f.flee > 0 ? 14 : 6);
            var gap = f.goal - f.body.position;
            gap.y = 0;
            if (gap.sqrMagnitude < .05f)
            {
                PickGoal(f, lure);
                return;
            }
            float speed = f.flee > 0 ? FleeSpeed : f.speed;
            var dir = gap.normalized;
            var step = dir * Mathf.Min(gap.magnitude, speed * dt);
            var next = f.body.position + step;
            next.y = Mathf.MoveTowards(f.body.position.y, f.goal.y, dt);
            f.body.position = next;
            // 몸을 좌우로 흔들며 나아간다.
            var face = Quaternion.LookRotation(dir) * Quaternion.Euler(0, Mathf.Sin(f.wiggle) * 12, 0);
            f.body.rotation = Quaternion.RotateTowards(f.body.rotation, face, 360 * dt);
        }

        void PickGoal(Fish f, Vector3? lure)
        {
            var from = f.body.position;
            for (int tries = 0; tries < 4; tries++)
            {
                Vector3 at;
                if (lure.HasValue && Random.value < LureChance)
                    at = lure.Value + Flat(Random.insideUnitCircle * LureRange);
                else
                    at = from + Flat(Random.insideUnitCircle * WanderRange);
                if (!SwimPoint(at, from.y, out var point)) continue;
                f.goal = point;
                f.speed = SwimSpeed * Random.Range(.6f, 1.3f);
                return;
            }
        }

        /// <summary>point 둘레 radius(m) 안의 물고기가 놀라 반대쪽으로 달아난다(빗나간 창).</summary>
        public void Scare(Vector3 point, float radius)
        {
            foreach (var f in fish)
            {
                var away = f.body.position - point;
                away.y = 0;
                if (away.sqrMagnitude > radius * radius) continue;
                if (away.sqrMagnitude < 1e-4f) away = Random.insideUnitSphere;
                away.y = 0;
                var at = f.body.position + away.normalized * WanderRange;
                if (SwimPoint(at, f.body.position.y, out var p)) f.goal = p;
                f.flee = FleeSeconds;
            }
        }

        /// <summary>point에서 수평 radius(m) 안의 가장 가까운 물고기를 잡는다(없앰). 잡았으면 true.</summary>
        public bool TryCatch(Vector3 point, float radius)
        {
            int best = -1;
            float bestGap = radius * radius;
            for (int i = 0; i < fish.Count; i++)
            {
                var gap = fish[i].body.position - point;
                gap.y = 0;
                if (gap.sqrMagnitude > bestGap) continue;
                bestGap = gap.sqrMagnitude;
                best = i;
            }
            if (best < 0) return false;
            Remove(best);
            return true;
        }

        /// <summary>point에서 수평 radius(m) 안에 물고기가 있는지(겨누는 표시 색).</summary>
        public bool Any(Vector3 point, float radius)
        {
            foreach (var f in fish)
            {
                var gap = f.body.position - point;
                gap.y = 0;
                if (gap.sqrMagnitude <= radius * radius) return true;
            }
            return false;
        }

        /// <summary>at이 물고기가 헤엄칠 수 있는 물 안이면 그 수면 바로 아래 점.</summary>
        public bool SwimPoint(Vector3 at, float nearY, out Vector3 point)
        {
            point = at;
            if (!TrySurface(at, nearY, out float surface)) return false;
            foreach (var probe in Probes)
                if (!water.TryFindShore(new Vector3(at.x, nearY, at.z) + probe * InWaterProbe, .15f, out _, out _)) return false;
            point = new Vector3(at.x, surface - SwimDepth, at.z);
            return true;
        }

        /// <summary>at의 수면 높이. 바다는 해수면, 연못은 가까운 물가 땅 높이로 본다.</summary>
        public bool TrySurface(Vector3 at, float nearY, out float surface)
        {
            surface = 0;
            // 바다는 물고기가 잠길 만큼(MinSeaDepth) 깊어야 한다.
            if (water.TryGetWaterColumn(at, out surface, out float depth) && depth > 0) return depth >= MinSeaDepth;
            if (!water.TryFindShore(new Vector3(at.x, nearY, at.z), WanderRange * 2, out var edge, out _)) return false;
            surface = edge.y;
            return true;
        }

        static Vector3 Flat(Vector2 v) => new Vector3(v.x, 0, v.y);

        void Remove(int i)
        {
            if (fish[i].body) Object.Destroy(fish[i].body.gameObject);
            fish.RemoveAt(i);
        }

        public void Dispose()
        {
            foreach (var f in fish) if (f.body) Object.Destroy(f.body.gameObject);
            fish.Clear();
            Object.Destroy(mesh);
        }
    }
}
