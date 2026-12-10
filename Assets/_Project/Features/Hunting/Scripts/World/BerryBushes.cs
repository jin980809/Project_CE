using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 섬의 덤불(지형 나무로 심은 Bush 프로토타입)에서 열매를 딴 기록과 가지·풀을 꺾은 기록(12-10).
    /// 맨손으로 좌클릭하면 IslandField가 조준점이 열매 송이(AimsAtBerries)·덤불 몸통(AimsAtBush) 중 무엇을 가리키는지 묻는다.
    /// 덤불은 지형 나무라 콜라이더도 오브젝트도 없어서, 지형 데이터에서 위치를 읽어 둔다.
    /// 딴 덤불은 RegrowSeconds 뒤에 다시 열린다. 저장하지 않으므로 씬을 다시 열면 모두 열려 있다.
    ///
    /// 열매가 열리는 덤불(12-08): 모든 덤불이 아니라 FruitChance만큼만 열린다. 어느 덤불인지는 덤불 위치로 정하는데,
    /// 덤불 위치는 섬 시드로 정해지므로 같은 시드면 모든 PC에서 같은 덤불이 열린다(따로 보내지 않음).
    /// 열린 덤불에는 빨간 열매 모양을 얹고, 따면 사라졌다가 다시 열릴 때 보인다.
    /// 로컬 멀티에서 누가 땄는지는 IslandField(Net)가 방장에게 물어서 맞춘다(PickKey로 적용).
    /// </summary>
    public sealed class BerryBushes
    {
        // 다시 열리는 시간(초, 임시값), 덤불 반지름 = 지형 나무 가로 크기 × 이 값(m, Bush 모델 기준 임시값).
        // 다시 열리는 시간과 열매가 열리는 덤불 비율. 기획 수치표에 없는 값이라 IslandField 인스펙터에서 정한다(12-08 "우선 60%·5분").
        public readonly float RegrowSeconds, FruitChance;

        public BerryBushes(float fruitChance = .6f, float regrowSeconds = 300f)
        {
            FruitChance = Mathf.Clamp01(fruitChance);
            RegrowSeconds = Mathf.Max(1f, regrowSeconds);
        }
        // 열매 모양을 다시 맞추는 간격(초). 다시 열리는 것은 분 단위라 자주 볼 필요가 없다.
        const float ShowInterval = .5f;
        static readonly Color BerryColor = new Color(.72f, .08f, .12f), BerryShine = new Color(.9f, .2f, .22f);
        const float RadiusPerScale = .45f;
        // 프리팹 이름이 이것으로 시작하는 지형 나무를 덤불로 본다(WorldGen의 Bush1~3).
        const string BushPrefix = "Bush";

        readonly List<Vector3> centers = new List<Vector3>();
        readonly List<float> radii = new List<float>();
        // 덤불 위치(반올림) → 다시 열리는 시각. 섬을 다시 만들어 순서가 바뀌어도 같은 덤불을 찾게 위치로 기억한다.
        readonly Dictionary<Vector3Int, float> pickedUntil = new Dictionary<Vector3Int, float>();
        Terrain source;
        int sourceCount = -1;
        // 열매 모양(열리는 덤불마다 하나, 덤불 번호 순서. 열리지 않는 덤불은 null).
        readonly List<GameObject> fruit = new List<GameObject>();
        readonly Dictionary<Vector3Int, int> indexOf = new Dictionary<Vector3Int, int>();
        Mesh berryMesh;
        Transform fruitRoot;
        float nextShow;
        bool shapesDirty;

        /// <summary>position에서 덤불 가장자리까지 reach(m) 안인 가장 가까운 덤불 번호. 없으면 -1.</summary>
        public int Find(Vector3 position, float reach)
        {
            Refresh();
            int best = -1;
            float bestGap = reach;
            for (int i = 0; i < centers.Count; i++)
            {
                var c = centers[i];
                if (Mathf.Abs(c.y - position.y) > 3f) continue;
                float dx = c.x - position.x, dz = c.z - position.z;
                float gap = Mathf.Sqrt(dx * dx + dz * dz) - radii[i];
                if (gap > bestGap) continue;
                bestGap = gap;
                best = i;
            }
            return best;
        }

        public Vector3 Center(int bush) => centers[bush];
        public float Radius(int bush) => radii[bush];
        public bool Ready(int bush) => Bears(bush) && RegrowLeft(bush) <= 0;

        /// <summary>이 덤불에 열매가 열리는지(덤불 위치로 정해서 모든 PC가 같다).</summary>
        public bool Bears(int bush) => Hash01(Key(bush)) < FruitChance;

        /// <summary>네트워크로 주고받는 덤불 이름(위치를 반올림한 값).</summary>
        public Vector3Int KeyOf(int bush) => Key(bush);

        /// <summary>그 이름의 덤불 번호. 없으면 -1.</summary>
        public int IndexOf(Vector3Int key)
        {
            Refresh();
            return indexOf.TryGetValue(key, out int i) ? i : -1;
        }

        /// <summary>다른 PC에서 딴 덤불을 적용한다(left초 뒤 다시 열림).</summary>
        public void PickKey(Vector3Int key, float left)
        {
            pickedUntil[key] = Time.time + Mathf.Max(0, left);
            nextShow = 0;
        }

        /// <summary>지금 비어 있는 덤불과 다시 열리기까지 남은 시간(늦게 들어온 사람에게 보냄).</summary>
        public void CollectPicked(List<Vector3Int> keys, List<float> lefts)
        {
            keys.Clear();
            lefts.Clear();
            foreach (var pair in pickedUntil)
            {
                float left = pair.Value - Time.time;
                if (left <= 0) continue;
                keys.Add(pair.Key);
                lefts.Add(left);
            }
        }

        /// <summary>매 프레임: 섬이 바뀌었으면 열매 모양을 다시 만들고, 가끔 딴 덤불·다시 열린 덤불의 모양을 맞춘다.</summary>
        public void Tick(Transform parent, Material paint)
        {
            Refresh();
            if (shapesDirty) BuildShapes(parent, paint);
            if (Time.time < nextShow) return;
            nextShow = Time.time + ShowInterval;
            for (int i = 0; i < fruit.Count; i++)
            {
                var shape = fruit[i];
                if (shape == null) continue;
                bool show = RegrowLeft(i) <= 0;
                if (shape.activeSelf != show) shape.SetActive(show);
            }
        }

        public void Dispose()
        {
            ClearShapes();
            if (berryMesh) Object.Destroy(berryMesh);
            if (fruitRoot) Object.Destroy(fruitRoot.gameObject);
        }

        // 덤불 반지름 1m 기준의 열매 송이(위쪽 바깥에 빙 둘러 붙임). 덤불마다 반지름만큼 키워 쓴다.
        Mesh BerryMesh()
        {
            if (berryMesh) return berryMesh;
            var s = new TreeCritters.Sculpt();
            for (int i = 0; i < 9; i++)
            {
                var at = BerryPoint(i);
                s.Blob(at, Vector3.one * .07f, i % 3 == 0 ? BerryShine : BerryColor, 5, 3);
                s.Blob(at + new Vector3(.05f, -.03f, .02f), Vector3.one * .055f, BerryColor, 5, 3);
            }
            berryMesh = s.Build("Berries");
            return berryMesh;
        }

        void BuildShapes(Transform parent, Material paint)
        {
            shapesDirty = false;
            ClearShapes();
            if (paint == null) return;
            if (fruitRoot == null)
            {
                fruitRoot = new GameObject("Berries").transform;
                fruitRoot.SetParent(parent, false);
            }
            var mesh = BerryMesh();
            for (int i = 0; i < centers.Count; i++)
            {
                if (!Bears(i))
                {
                    fruit.Add(null);
                    continue;
                }
                var go = new GameObject("Berries " + i, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(fruitRoot, false);
                go.transform.SetPositionAndRotation(centers[i], Quaternion.Euler(0, (i * 47) % 360, 0));
                go.transform.localScale = Vector3.one * radii[i];
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = paint;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.SetActive(RegrowLeft(i) <= 0);
                fruit.Add(go);
            }
        }

        void ClearShapes()
        {
            foreach (var go in fruit) if (go) Object.Destroy(go);
            fruit.Clear();
        }

        // 덤불 이름 → 0~1. 같은 덤불이면 어느 PC에서나 같은 값.
        static float Hash01(Vector3Int k)
        {
            unchecked
            {
                uint h = (uint)k.x * 73856093u ^ (uint)k.y * 19349663u ^ (uint)k.z * 83492791u;
                h ^= h >> 13;
                h *= 0x5bd1e995u;
                h ^= h >> 15;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        // ---- 조준 (12-10): 맨손 좌클릭은 열매 송이를 가리키면 열매 따기, 덤불 몸통을 가리키면 가지·풀 꺾기.

        // 열매 송이 하나를 가리킨 것으로 보는 거리(덤불 반지름 비율, 최소 m). 송이 공 크기(.07)보다 넉넉하게.
        const float BerryAimShare = .2f, BerryAimMin = .12f;
        // 덤불 몸통 공: 가운데는 지형 위 반지름 × 이 비율 높이, 크기는 반지름 × 이 비율.
        const float BodyRise = .45f, BodyShare = 1.05f;

        /// <summary>ray가 이 덤불의 열매 송이를 가리키는지(열매가 보일 때만). 가리키면 그 거리(m)를 돌려준다.</summary>
        public bool AimsAtBerries(int bush, Ray ray, float range, out float distance)
        {
            distance = float.MaxValue;
            if (!Ready(bush)) return false;
            var center = centers[bush];
            float radius = radii[bush];
            var turn = Quaternion.Euler(0, (bush * 47) % 360, 0);
            float slack = Mathf.Max(BerryAimMin, BerryAimShare * radius);
            for (int i = 0; i < 9; i++)
            {
                var at = center + turn * (BerryPoint(i) * radius);
                float along = Vector3.Dot(at - ray.origin, ray.direction);
                if (along < 0 || along > range) continue;
                if ((ray.GetPoint(along) - at).sqrMagnitude > slack * slack) continue;
                distance = Mathf.Min(distance, along);
            }
            return distance < float.MaxValue;
        }

        /// <summary>ray가 이 덤불 몸통(공으로 봄)을 지나는지. 지나면 들어가는 거리(m).</summary>
        public bool AimsAtBush(int bush, Ray ray, float range, out float distance)
        {
            distance = float.MaxValue;
            float radius = radii[bush] * BodyShare;
            var center = centers[bush] + Vector3.up * (radii[bush] * BodyRise);
            float along = Vector3.Dot(center - ray.origin, ray.direction);
            float gap2 = (ray.GetPoint(along) - center).sqrMagnitude;
            if (gap2 > radius * radius) return false;
            float enter = along - Mathf.Sqrt(radius * radius - gap2);
            if (enter > range || along + radius < 0) return false;
            distance = Mathf.Max(0, enter);
            return true;
        }

        // BerryMesh의 송이 자리(덤불 반지름 1m 기준, 덤불이 돌기 전).
        static Vector3 BerryPoint(int i)
        {
            float a = i * 2.39996f, h = .35f + .45f * ((i * 37) % 9) / 8f;
            float r = Mathf.Sqrt(Mathf.Max(0, 1 - h * h * .6f)) * .9f;
            return new Vector3(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r);
        }

        // ---- 가지·풀 꺾기 (12-10)
        // 덤불마다 StripsPerBush번 꺾으면 다 꺾인 것으로 보고, RegrowSeconds 뒤에 다시 꺾을 수 있다.
        // PC마다 따로 센다(열매처럼 방장에게 묻지 않음: 같은 덤불을 여럿이 꺾어도 큰일이 아니라서).
        public const int StripsPerBush = 3;
        readonly Dictionary<Vector3Int, int> strips = new Dictionary<Vector3Int, int>();
        readonly Dictionary<Vector3Int, float> strippedUntil = new Dictionary<Vector3Int, float>();

        /// <summary>지금 이 덤불에서 가지·풀을 꺾을 수 있는지.</summary>
        public bool CanStrip(int bush) => StripLeft(bush) <= 0;

        /// <summary>다 꺾인 덤불이 다시 자라기까지 남은 시간(초). 꺾을 수 있으면 0.</summary>
        public float StripLeft(int bush)
        {
            var key = Key(bush);
            if (!strippedUntil.TryGetValue(key, out var until)) return 0;
            if (until > Time.time) return until - Time.time;
            strippedUntil.Remove(key);
            strips.Remove(key);
            return 0;
        }

        /// <summary>한 번 꺾는다. StripsPerBush번째면 다 꺾여 RegrowSeconds 동안 쉰다.</summary>
        public void Strip(int bush)
        {
            var key = Key(bush);
            strips.TryGetValue(key, out int done);
            done++;
            if (done < StripsPerBush) strips[key] = done;
            else
            {
                strips.Remove(key);
                strippedUntil[key] = Time.time + RegrowSeconds;
            }
        }

        public float RegrowLeft(int bush) =>
            pickedUntil.TryGetValue(Key(bush), out var until) ? Mathf.Max(0, until - Time.time) : 0;

        public void Pick(int bush) => pickedUntil[Key(bush)] = Time.time + RegrowSeconds;

        Vector3Int Key(int bush) => Vector3Int.RoundToInt(centers[bush] * 4f);

        // 지형이 바뀌었거나(섬을 다시 만듦) 나무 수가 바뀌었을 때만 다시 읽는다.
        void Refresh()
        {
            var terrain = Terrain.activeTerrain;
            if (terrain == null || terrain.terrainData == null)
            {
                if (centers.Count > 0) shapesDirty = true;
                centers.Clear();
                radii.Clear();
                indexOf.Clear();
                source = null;
                return;
            }
            var data = terrain.terrainData;
            if (terrain == source && data.treeInstanceCount == sourceCount) return;
            source = terrain;
            sourceCount = data.treeInstanceCount;
            centers.Clear();
            radii.Clear();
            indexOf.Clear();
            shapesDirty = true;

            var prototypes = data.treePrototypes;
            var isBush = new bool[prototypes.Length];
            for (int p = 0; p < prototypes.Length; p++)
                isBush[p] = prototypes[p].prefab != null && prototypes[p].prefab.name.StartsWith(BushPrefix, System.StringComparison.OrdinalIgnoreCase);

            var origin = terrain.GetPosition();
            var size = data.size;
            foreach (var tree in data.treeInstances)
            {
                if (tree.prototypeIndex < 0 || tree.prototypeIndex >= isBush.Length || !isBush[tree.prototypeIndex]) continue;
                var center = origin + Vector3.Scale(tree.position, size);
                indexOf[Vector3Int.RoundToInt(center * 4f)] = centers.Count;
                centers.Add(center);
                radii.Add(RadiusPerScale * tree.widthScale);
            }
        }
    }
}
