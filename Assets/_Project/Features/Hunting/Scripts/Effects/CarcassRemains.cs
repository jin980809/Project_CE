using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 짐승을 손질한 자리에 남는 뼈와 피 웅덩이.
    /// 사슴·늑대·멧돼지·토끼는 전용 모델을 쓴다. 그 밖의 동물에는 기본 뼈 모양을 쓴다.
    /// 피 웅덩이는 생존자 핏자국과 같은 BloodTrail을 더 오래 남게 해서 쓴다.
    /// 뼈는 LifeSeconds 뒤에 땅속으로 가라앉아 사라지고, MaxPiles보다 많아지면 오래된 것부터 지운다.
    /// 로컬 멀티: 같은 자리·크기·시드(seed)를 주면 어느 PC에서나 똑같은 모양이 나온다(IslandField.RemainsLeft로 알림).
    /// 방장은 남아 있는 무더기를 Collect로 모아 늦게 들어온 사람에게 보낸다.
    /// </summary>
    public sealed class CarcassRemains : System.IDisposable
    {
        public enum Kind : byte { Generic, Deer, Wolf, Boar, Rabbit }

        /// <summary>남은 무더기 하나(네트워크로 보낼 때). Age는 남은 지 몇 초 됐는지.</summary>
        public struct Entry
        {
            public Vector3 Point;
            public float Size;
            public int Seed;
            public float Age;
            public Kind Species;
            /// <summary>썩어서 남은 뼈: 피와 냄새가 없다.</summary>
            public bool Dry;
        }

        // 수치는 아직 기획 확정 전이라 임시값.
        const int MaxPiles = 12;
        const float SpeciesVisualScale = 2f;
        const float LifeSeconds = 300f, SinkSeconds = 4f, SinkDepth = .3f;
        // 12-31 플레이테스트: 피가 보이는 시간은 240 → 120초. 늑대가 냄새를 맡는 시간은 예전 그대로 둔다.
        const float BloodLifeSeconds = 120f, ScentSeconds = 240f;
        static readonly Color BoneColor = new Color(.85f, .81f, .7f);

        sealed class Pile
        {
            public GameObject root;
            public Mesh mesh;
            public Vector3 rest, down, point;
            public float age, size;
            public int seed;
            public Kind species;
            public bool dry;
        }

        struct Request
        {
            public Vector3 point;
            public float size, age;
            public int seed, frame;
            public Kind species;
            public bool dry;
        }

        readonly int groundMask;
        readonly BloodTrail blood;
        readonly List<Pile> piles = new List<Pile>();
        readonly List<Request> pending = new List<Request>();
        readonly List<CombineInstance> parts = new List<CombineInstance>();
        Material material;
        Mesh capsule, sphere;

        public CarcassRemains(int groundMask)
        {
            this.groundMask = groundMask;
            blood = new BloodTrail(groundMask, BloodLifeSeconds);
            seenDigs = TerrainDig.Current?.Digs?.Count ?? 0;
        }

        /// <summary>
        /// point(사체 가운데)에 뼈와 피 웅덩이를 남긴다. size는 늑대 크기를 1로 본 몸 크기, seed는 뼈 배치를 정하는 수.
        /// age는 이미 지난 시간(늦게 들어온 사람에게 보낼 때), dry면 피 없이 뼈만. 사체는 이 프레임 끝에야 지워지므로,
        /// 그 몸에 바닥 찾기가 걸리지 않게 다음 프레임에 놓는다.
        /// </summary>
        public void Leave(Vector3 point, float size, int seed, Kind species, float age = 0, bool dry = false)
        {
            if (age >= LifeSeconds) return;
            pending.Add(new Request { point = point, size = size, seed = seed, species = species, age = age, dry = dry, frame = Time.frameCount });
        }

        /// <summary>방장: 늦게 들어온 사람에게 보낼, 지금 남아 있는(곧 놓일 것 포함) 무더기.</summary>
        public void Collect(List<Entry> list)
        {
            list.Clear();
            foreach (var p in piles) list.Add(new Entry { Point = p.point, Size = p.size, Seed = p.seed, Age = p.age, Species = p.species, Dry = p.dry });
            foreach (var r in pending) list.Add(new Entry { Point = r.point, Size = r.size, Seed = r.seed, Age = r.age, Species = r.species, Dry = r.dry });
        }

        /// <summary>피 냄새가 아직 남은 손질 자리(늑대가 맡고 옴). 늑대를 손질한 자리는 뺀다.</summary>
        public void CollectFresh(List<Vector3> into)
        {
            foreach (var p in piles)
                if (!p.dry && p.age < ScentSeconds && p.species != Kind.Wolf) into.Add(p.point);
        }

        /// <summary>매 프레임 부른다.</summary>
        public void Tick(float dt)
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (pending[i].frame >= Time.frameCount) continue;
                var r = pending[i];
                pending.RemoveAt(i);
                // 모든 PC에서 같은 모양이 나오게 시드로 난수를 고정했다가 되돌린다.
                var saved = Random.state;
                Random.InitState(r.seed);
                Place(r);
                Random.state = saved;
            }
            WipeDug();
            blood.Tick(dt, Vector3.zero, false, false);
            for (int i = piles.Count - 1; i >= 0; i--)
            {
                var p = piles[i];
                p.age += dt;
                if (p.age >= LifeSeconds)
                {
                    Destroy(p);
                    piles.RemoveAt(i);
                    continue;
                }
                float sink = Mathf.InverseLerp(LifeSeconds - SinkSeconds, LifeSeconds, p.age);
                if (sink > 0) p.root.transform.position = p.rest + p.down * (SinkDepth * p.size * sink);
            }
        }

        // 삽으로 판 자리의 뼈는 지운다(12-11). 핏자국은 BloodTrail이 스스로 지운다. 판 자리는 모든 PC가 같다.
        int seenDigs;

        void WipeDug()
        {
            var digs = TerrainDig.Current?.Digs;
            int count = digs?.Count ?? 0;
            if (count < seenDigs) seenDigs = 0;
            if (count == seenDigs) return;
            for (int d = seenDigs; d < count; d++)
            {
                var at = digs[d].At;
                for (int i = piles.Count - 1; i >= 0; i--)
                {
                    float reach = TerrainDig.Radius + .5f * piles[i].size;
                    if ((new Vector2(piles[i].point.x, piles[i].point.z) - at).sqrMagnitude >= reach * reach) continue;
                    Destroy(piles[i]);
                    piles.RemoveAt(i);
                }
            }
            seenDigs = count;
        }

        void Place(Request r)
        {
            float size = r.size;
            if (!Physics.Raycast(r.point + Vector3.up, Vector3.down, out var hit, 3f, groundMask, QueryTriggerInteraction.Ignore)) return;
            // 피 웅덩이: 가운데 큰 방울 몇 개와 둘레로 튄 작은 방울. 늦게 들어와 이미 말랐을 때는 남기지 않는다.
            // (늦게 받은 방울은 새로 떨어진 것처럼 처음부터 흐려진다. 조금 오래 남는 것은 괜찮다.)
            if (!r.dry && r.age < BloodLifeSeconds)
            {
                for (int i = 0; i < 4; i++) blood.Splash(hit.point, .18f * size, Random.Range(.2f, .3f) * size);
                for (int i = 0; i < 7; i++) blood.Splash(hit.point, .6f * size, Random.Range(.07f, .14f) * size);
            }

            if (piles.Count >= MaxPiles)
            {
                Destroy(piles[0]);
                piles.RemoveAt(0);
            }
            var root = new GameObject("CarcassRemains");
            // 기울어진 비탈이면 바닥 면을 따라 눕는다. 너무 가파르면 반만 따른다.
            var up = hit.normal.y < .7f ? Vector3.Slerp(Vector3.up, hit.normal, .5f) : hit.normal;
            var rotation = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0, Random.Range(0f, 360f), 0);
            root.transform.SetPositionAndRotation(hit.point, rotation);
            var prefab = ModelFor(r.species);
            Mesh fallback = null;
            if (prefab != null)
            {
                var visual = WorldPropModels.Create(prefab, root.transform);
                visual.localScale *= SpeciesVisualScale;
                foreach (var renderer in visual.GetComponentsInChildren<Renderer>())
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            else
            {
                Shapes();
                parts.Clear();
                BuildSkeleton();
                fallback = new Mesh { name = "CarcassRemains", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                fallback.CombineMeshes(parts.ToArray(), true, true);
                parts.Clear();
                root.transform.localScale = Vector3.one * size;
                root.AddComponent<MeshFilter>().sharedMesh = fallback;
                var renderer = root.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            piles.Add(new Pile
            {
                root = root, mesh = fallback, rest = hit.point, down = -up, point = r.point,
                size = size, seed = r.seed, species = r.species, age = r.age, dry = r.dry
            });
        }

        private static GameObject ModelFor(Kind species) => species switch
        {
            Kind.Deer => WorldPropModels.Load("deer_bones"),
            Kind.Wolf => WorldPropModels.Load("wolf_bones"),
            Kind.Boar => WorldPropModels.Load("boar_bones"),
            Kind.Rabbit => WorldPropModels.Load("rabbit_bones"),
            _ => null,
        };

        // 늑대 크기(몸길이 약 1.2m) 기준 뼈 배치. +Z가 머리 쪽. 갈비뼈 일부와 다리뼈 위치는 무더기마다 다르게.
        void BuildSkeleton()
        {
            // 등뼈와 골반.
            Bone(new Vector3(0, .04f, -.4f), new Vector3(0, .05f, .38f), .055f);
            Lump(new Vector3(0, .045f, -.43f), new Vector3(.2f, .06f, .13f), Quaternion.identity);
            // 갈비뼈: 등뼈에서 양옆으로 휘어 내려온다. 몇 개는 빠져 있다(뜯겨 나간 것처럼).
            for (int i = 0; i < 5; i++)
            {
                float z = .25f - i * .085f;
                float reach = .2f - Mathf.Abs(i - 1.5f) * .02f;
                for (int side = -1; side <= 1; side += 2)
                {
                    if (Random.value < .2f) continue;
                    var a = new Vector3(side * .03f, .06f, z);
                    var b = new Vector3(side * reach * .6f, .12f, z - .03f);
                    var c = new Vector3(side * reach, .025f, z - .07f);
                    Bone(a, b, .022f);
                    Bone(b, c, .02f);
                }
            }
            // 두개골과 아래턱.
            var tilt = Quaternion.Euler(-8, Random.Range(-25f, 25f), Random.Range(-30f, 30f));
            Lump(new Vector3(0, .07f, .52f), new Vector3(.12f, .1f, .2f), tilt);
            Lump(new Vector3(0, .055f, .62f), new Vector3(.07f, .06f, .12f), tilt);
            Bone(new Vector3(-.035f, .02f, .5f), new Vector3(-.015f, .02f, .68f), .022f);
            Bone(new Vector3(.035f, .02f, .5f), new Vector3(.015f, .02f, .68f), .022f);
            // 다리뼈: 둘레에 흩어져 있다. 양 끝은 뭉툭한 관절.
            for (int i = 0; i < 4; i++)
            {
                var spot = Random.insideUnitCircle * .55f;
                var center = new Vector3(spot.x, .025f, spot.y);
                var way = Quaternion.Euler(0, Random.Range(0f, 360f), 0) * Vector3.forward * Random.Range(.11f, .16f);
                Bone(center - way, center + way, .035f);
                Lump(center - way, Vector3.one * .055f, Quaternion.identity);
                Lump(center + way, Vector3.one * .05f, Quaternion.identity);
            }
        }

        // from → to 사이 캡슐(기본 캡슐은 높이 2, 지름 1).
        void Bone(Vector3 from, Vector3 to, float thickness)
        {
            var along = to - from;
            float length = along.magnitude;
            if (length < 1e-4f) return;
            var rotation = Quaternion.FromToRotation(Vector3.up, along / length);
            var scale = new Vector3(thickness, Mathf.Max(length, thickness) * .5f, thickness);
            parts.Add(new CombineInstance { mesh = capsule, transform = Matrix4x4.TRS((from + to) * .5f, rotation, scale) });
        }

        // 납작하거나 길쭉한 덩어리(기본 구는 지름 1).
        void Lump(Vector3 center, Vector3 size, Quaternion rotation)
        {
            parts.Add(new CombineInstance { mesh = sphere, transform = Matrix4x4.TRS(center, rotation, size) });
        }

        // 기본 도형 메시와 머티리얼은 처음 한 번만 가져온다. 머티리얼은 기본 도형의 것(URP Lit)을 복사해 뼈 색만 칠한다.
        void Shapes()
        {
            if (material != null) return;
            var temp = RuntimeMaterials.CreatePrimitive(PrimitiveType.Capsule);
            capsule = temp.GetComponent<MeshFilter>().sharedMesh;
            material = new Material(temp.GetComponent<Renderer>().sharedMaterial) { name = "Bone" };
            Object.Destroy(temp);
            temp = RuntimeMaterials.CreatePrimitive(PrimitiveType.Sphere);
            sphere = temp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(temp);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", BoneColor);
            if (material.HasProperty("_Color")) material.SetColor("_Color", BoneColor);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", .25f);
        }

        static void Destroy(Pile p)
        {
            if (p.root != null) Object.Destroy(p.root);
            if (p.mesh != null) Object.Destroy(p.mesh);
        }

        public void Dispose()
        {
            foreach (var p in piles) Destroy(p);
            piles.Clear();
            pending.Clear();
            blood.Dispose();
            if (material != null) Object.Destroy(material);
        }
    }
}
