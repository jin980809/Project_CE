using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 섬의 덤불(지형 나무로 심은 Bush 프로토타입)에서 열매를 딴 기록과 가지·풀을 꺾은 기록(12-10).
    /// 맨손으로 좌클릭하면 IslandField가 조준점이 열매 송이(AimsAtBerries)·덤불 몸통(AimsAtBush) 중 무엇을 가리키는지 묻는다.
    /// 덤불은 지형 나무라 콜라이더도 오브젝트도 없어서, 지형 데이터에서 위치를 읽고 크기는 프리팹 모델에서 잰다.
    /// 돌산 위 덤불은 오브젝트로 놓여 있어 Core PropBushes 목록에서 같이 읽는다(12-11).
    /// 딴 덤불은 다음 날 아침 다시 열린다(12-28). 가지·풀은 다시 자라지 않고 꺾을 때마다 덤불이 작아지며, 열매까지 다 딴 덤불은 영영 사라진다(12-21).
    /// 이 상태는 모든 PC가 같고(IslandField.Net) 저장된다(BushSaveSection).
    ///
    /// 열매가 열리는 덤불(12-08): 모든 덤불이 아니라 FruitChance만큼만 열린다. 어느 덤불인지는 덤불 위치로 정하는데,
    /// 덤불 위치는 섬 시드로 정해지므로 같은 시드면 모든 PC에서 같은 덤불이 열린다(따로 보내지 않음).
    /// 열린 덤불에는 빨간 열매 모양을 얹고, 따면 사라졌다가 다시 열릴 때 보인다.
    /// 로컬 멀티에서 누가 땄는지는 IslandField(Net)가 방장에게 물어서 맞춘다(PickKey로 적용).
    ///
    /// 흰 아웃라인(12-10, Highlight): 가리킨 덤불은 같은 프리팹 사본(보이지 않음)을 그 자리에 놓고 Core OutlineMarker로
    /// 바깥 테두리만 그린다. 가리킨 열매는 열매 모양 오브젝트에 같은 방식으로 붙인다.
    /// </summary>
    public sealed class BerryBushes
    {
        // 열매가 열리는 덤불 비율. 기획 수치표에 없는 값이라 IslandField 인스펙터에서 정한다.
        public readonly float FruitChance;

        /// <summary>지금 딴 덤불이 다시 열릴 때(다음 날 아침)까지 남은 초(12-28 GDD).</summary>
        public static float RegrowSeconds => Mathf.Max(1f, WorldClock.CycleSeconds - WorldClock.Time);

        // 모두 자서 밤을 건너뛰면 남은 초가 맞지 않으므로 날이 바뀐 것을 보고 연다. -1이면 지금 날짜부터 새로 본다.
        private int seenDay = -1;
        // 날이 바뀐 직후(초)만 아침으로 본다. 늦게 들어와 방장 날짜로 한꺼번에 맞춰진 것은 아침이 아니다.
        private const float DawnSeconds = 10f;

        private void OpenAtDawn()
        {
            int day = WorldClock.Day;
            if (day == seenDay) return;
            if (seenDay >= 0 && day > seenDay && WorldClock.Time < DawnSeconds) pickedUntil.Clear();
            seenDay = day;
        }

        public BerryBushes(float fruitChance)
        {
            FruitChance = Mathf.Clamp01(fruitChance);
        }
        // 열매 모양을 다시 맞추는 간격(초). 다시 열리는 것은 분 단위라 자주 볼 필요가 없다.
        const float ShowInterval = .5f;
        static readonly Color BerryColor = new Color(.72f, .08f, .12f), BerryShine = new Color(.9f, .2f, .22f);
        // 열매 한 알 크기(m). 덤불 크기와 상관없이 같다.
        const float BerrySize = .08f, BerrySmall = .065f;
        // 모델을 못 잴 때의 덤불 반지름·높이 = 지형 나무 크기 × 이 값(m).
        const float FallbackRadius = .45f, FallbackHeight = .9f;
        // 모델에서 잰 가로 크기 중 이만큼을 덤불 몸통으로 본다. 잎은 네모 판에 그린 그림이라 판 끝은 비어 있다(12-10 화면으로 맞춤).
        const float RadiusShare = .6f;
        // 프리팹 이름이 이것으로 시작하는 지형 나무를 덤불로 본다(WorldGen의 Bush1~3).
        const string BushPrefix = "Bush";

        struct Bush
        {
            public Vector3 center;
            // 지금 보이는 크기. 가지를 꺾을 때마다 줄어든다(Resize).
            public float radius, height, yaw;
            public int prototype;
            public Vector3 scale;
            // 꺾기 전 크기.
            public float fullRadius, fullHeight;
            public Vector3 fullScale;
            // 지형 데이터의 나무 번호(사라지게 할 때 크기를 0으로 바꿈).
            public int instance;
            // 오브젝트로 놓은 덤불(돌산 위, Core PropBushes). 지형 나무면 null.
            public GameObject obj;
        }

        readonly List<Bush> list = new List<Bush>();
        // 덤불 번호를 CellSize(m) 칸으로 나눈 것. 매 프레임 섬 전체 덤불을 훑지 않고 근처 칸만 본다(12-17 프로파일러).
        const float CellSize = 8f;
        readonly Dictionary<Vector2Int, List<int>> cells = new Dictionary<Vector2Int, List<int>>();
        readonly List<int> near = new List<int>();
        float largestRadius;
        // 덤불 위치(반올림) → 다시 열리는 시각. 섬을 다시 만들어 순서가 바뀌어도 같은 덤불을 찾게 위치로 기억한다.
        readonly Dictionary<Vector3Int, float> pickedUntil = new Dictionary<Vector3Int, float>();
        Terrain source;
        int sourceCount = -1;
        int propVersion = -1;
        GameObject[] prototypePrefabs = new GameObject[0];
        // 열매 모양(열리는 덤불마다 하나, 덤불 번호 순서. 열리지 않는 덤불은 null).
        readonly List<GameObject> fruit = new List<GameObject>();
        readonly Dictionary<Vector3Int, int> indexOf = new Dictionary<Vector3Int, int>();
        // 덤불 크기(반지름·높이 0.1m 단위)마다 열매 송이 모양 하나.
        readonly Dictionary<Vector2Int, Mesh> berryMeshes = new Dictionary<Vector2Int, Mesh>();
        Transform fruitRoot;
        // 열매 재질: 공용 그림 재질의 사본에 "덤불과 같이 밀림"만 켠 것.
        Material fruitPaint;
        static readonly int SwayId = Shader.PropertyToID("_PlantSway");
        float nextShow;
        bool shapesDirty;

        /// <summary>position에서 덤불 가장자리까지 reach(m) 안인 가장 가까운 덤불 번호. 없으면 -1.</summary>
        public int Find(Vector3 position, float reach)
        {
            Refresh();
            int best = -1;
            float bestGap = reach;
            CollectNear(position, reach);
            foreach (int i in near)
            {
                var b = list[i];
                if (Cleared(i)) continue;
                if (position.y < b.center.y - 3f || position.y > b.center.y + b.height + 3f) continue;
                float dx = b.center.x - position.x, dz = b.center.z - position.z;
                float gap = Mathf.Sqrt(dx * dx + dz * dz) - b.radius;
                if (gap > bestGap) continue;
                bestGap = gap;
                best = i;
            }
            return best;
        }

        /// <summary>
        /// position에서 reach(m) 안 덤불 가운데 E가 향할 덤불 번호. 없으면 -1(12-11).
        /// 캐릭터 정면(forward) 기준: 몸이 보는 쪽 FacingAngle 안이거나, 몸이 덤불에 붙어 있으면 TouchAngle 안인 덤불 중 각이 가장 작은 것.
        /// 카메라 기준이면 몸이 뒤돌아 있어도 카메라가 가리키는 덤불이 잡혀서 바꿨다. 가장 가까운 덤불 하나만 보지 않아 작은 덤불이 모여 있어도 고를 수 있다.
        /// </summary>
        public int FindAimed(Vector3 position, float reach, Vector3 forward)
        {
            Refresh();
            int best = -1;
            float bestDistance = float.MaxValue;
            CollectNear(position, reach);
            foreach (int i in near)
            {
                var b = list[i];
                if (Cleared(i)) continue;
                if (position.y < b.center.y - 3f || position.y > b.center.y + b.height + 3f) continue;
                float dx = b.center.x - position.x, dz = b.center.z - position.z;
                float edge = reach + b.radius;
                if (dx * dx + dz * dz > edge * edge) continue;
                var flat = new Vector3(forward.x, 0, forward.z);
                var toBush = new Vector3(dx, 0, dz);
                bool touching = toBush.magnitude <= b.radius + TouchGap;
                float score = flat.sqrMagnitude > 1e-6f && toBush.sqrMagnitude > 1e-6f ? Vector3.Angle(flat, toBush) : 0f;
                if (score > (touching ? TouchAngle : FacingAngle)) continue;
                if (score >= bestDistance) continue;
                bestDistance = score;
                best = i;
            }
            return best;
        }

        // position에서 가장자리까지 수평 거리가 reach 안일 수 있는 덤불 번호를 near에 담는다. 번호 순서를 지켜 전체를 훑을 때와 같은 덤불이 골라진다.
        void CollectNear(Vector3 position, float reach)
        {
            near.Clear();
            float r = reach + largestRadius;
            var min = CellOf(position.x - r, position.z - r);
            var max = CellOf(position.x + r, position.z + r);
            for (int x = min.x; x <= max.x; x++)
                for (int y = min.y; y <= max.y; y++)
                    if (cells.TryGetValue(new Vector2Int(x, y), out var cell)) near.AddRange(cell);
            near.Sort();
        }

        /// <summary>position에서 가장자리까지 reach(m) 안일 수 있는, 사라지지 않은 덤불 번호를 into에 담는다(칼로 벨 덤불 후보).</summary>
        public void CollectAround(Vector3 position, float reach, List<int> into)
        {
            into.Clear();
            Refresh();
            CollectNear(position, reach);
            foreach (int i in near) if (!Cleared(i)) into.Add(i);
        }

        static Vector2Int CellOf(float x, float z) => new Vector2Int(Mathf.FloorToInt(x / CellSize), Mathf.FloorToInt(z / CellSize));

        void IndexCells()
        {
            cells.Clear();
            largestRadius = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                largestRadius = Mathf.Max(largestRadius, b.radius);
                var key = CellOf(b.center.x, b.center.z);
                if (!cells.TryGetValue(key, out var cell)) cells[key] = cell = new List<int>();
                cell.Add(i);
            }
        }

        public Vector3 Center(int bush) => list[bush].center;
        public float Radius(int bush) => list[bush].radius;
        public float Height(int bush) => list[bush].height;
        public bool Ready(int bush) => Bears(bush) && RegrowLeft(bush) <= 0 && !Cleared(bush);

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
            OpenAtDawn();
            TickSizes();
            TickCleared();
            for (int i = 0; i < fruit.Count; i++)
            {
                var shape = fruit[i];
                if (shape == null) continue;
                bool show = Ready(i);
                if (shape.activeSelf != show) shape.SetActive(show);
            }
        }

        public void Dispose()
        {
            Highlight(-1, false);
            ClearedBushes.Clear();
            ClearShapes();
            foreach (var mesh in berryMeshes.Values) if (mesh) Object.Destroy(mesh);
            berryMeshes.Clear();
            if (fruitRoot) Object.Destroy(fruitRoot.gameObject);
            if (fruitPaint) Object.Destroy(fruitPaint);
            DisposeOutline();
        }

        // 그 크기 덤불의 열매 송이(위쪽 바깥에 빙 둘러 붙임). 알 크기는 덤불 크기와 상관없이 같다.
        Mesh BerryMesh(float radius, float height)
        {
            var size = new Vector2Int(Mathf.RoundToInt(radius * 10), Mathf.RoundToInt(height * 10));
            if (berryMeshes.TryGetValue(size, out var mesh) && mesh) return mesh;
            var s = new TreeCritters.Sculpt();
            var stretch = new Vector3(size.x * .1f, size.y * .1f, size.x * .1f);
            for (int i = 0; i < 9; i++)
            {
                var at = Vector3.Scale(BerryPoint(i), stretch);
                s.Blob(at, Vector3.one * BerrySize, i % 3 == 0 ? BerryShine : BerryColor, 5, 3);
                s.Blob(at + new Vector3(.06f, -.035f, .025f), Vector3.one * BerrySmall, BerryColor, 5, 3);
            }
            mesh = s.Build("Berries");
            berryMeshes[size] = mesh;
            return mesh;
        }

        static Quaternion BerryTurn(int bush) => Quaternion.Euler(0, (bush * 47) % 360, 0);

        void BuildShapes(Transform parent, Material paint)
        {
            shapesDirty = false;
            Highlight(-1, false);
            ClearShapes();
            if (paint == null) return;
            if (fruitPaint == null)
            {
                fruitPaint = new Material(paint) { name = "Berries" };
                fruitPaint.SetFloat(SwayId, 1);
            }
            if (fruitRoot == null)
            {
                fruitRoot = new GameObject("Berries").transform;
                fruitRoot.SetParent(parent, false);
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (!Bears(i))
                {
                    fruit.Add(null);
                    continue;
                }
                var b = list[i];
                var go = new GameObject("Berries " + i, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(fruitRoot, false);
                go.transform.SetPositionAndRotation(b.center, BerryTurn(i));
                go.GetComponent<MeshFilter>().sharedMesh = BerryMesh(b.radius, b.height);
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = fruitPaint;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.SetActive(Ready(i));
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

        // 열매 송이 하나를 가리킨 것으로 보는 거리(m). 알 크기(.08)보다 넉넉하게.
        const float BerryAim = .3f;
        // 덤불 몸통(타원체)을 이만큼 키워서 본다(가장자리를 겨눠도 되게).
        const float BodyMargin = 1.15f;
        // 몸이 보는 쪽 이 각(도) 안이면 그 덤불. 덤불에 붙어 있으면(가장자리에서 TouchGap m 안) 조금 더 넓게 본다(덤불 안에 서면 가운데가 옆으로 감).
        const float FacingAngle = 50f, TouchAngle = 80f, TouchGap = .35f;
        // 작은 덤불 몸통 판정의 가장 작은 반지름·반높이(m).
        const float MinAimRadius = .5f, MinAimHeight = .45f;

        Vector3 BerryAt(int bush, int i)
        {
            var b = list[bush];
            return b.center + BerryTurn(bush) * Vector3.Scale(BerryPoint(i), new Vector3(b.radius, b.height, b.radius));
        }

        /// <summary>ray가 이 덤불의 열매 송이를 가리키는지(열매가 보일 때만). 가리키면 그 거리(m)를 돌려준다.</summary>
        public bool AimsAtBerries(int bush, Ray ray, float range, out float distance)
        {
            distance = float.MaxValue;
            if (!Ready(bush)) return false;
            for (int i = 0; i < 9; i++)
            {
                var at = BerryAt(bush, i);
                float along = Vector3.Dot(at - ray.origin, ray.direction);
                if (along < 0 || along > range) continue;
                if ((ray.GetPoint(along) - at).sqrMagnitude > BerryAim * BerryAim) continue;
                distance = Mathf.Min(distance, along);
            }
            return distance < float.MaxValue;
        }

        /// <summary>ray가 이 덤불 몸통(땅 위 반쪽 타원체로 봄)을 지나는지. 지나면 들어가는 거리(m).</summary>
        public bool AimsAtBush(int bush, Ray ray, float range, out float distance)
        {
            distance = float.MaxValue;
            var b = list[bush];
            // 높이를 반지름에 맞춰 눌러 공으로 바꿔 잰다.
            // 작은 덤불은 가리키기 어려워서 판정 크기에 아래 한계를 둔다(12-11).
            float rx = Mathf.Max(b.radius, MinAimRadius) * BodyMargin, ry = Mathf.Max(MinAimHeight, b.height * .6f) * BodyMargin;
            var squash = new Vector3(1, rx / ry, 1);
            var center = b.center + Vector3.up * (b.height * .4f);
            var origin = Vector3.Scale(ray.origin - center, squash);
            var dir = Vector3.Scale(ray.direction, squash);
            float scale = dir.magnitude;
            if (scale < 1e-5f) return false;
            dir /= scale;
            float along = -Vector3.Dot(origin, dir);
            float gap2 = (origin + dir * along).sqrMagnitude;
            if (gap2 > rx * rx) return false;
            float enter = (along - Mathf.Sqrt(rx * rx - gap2)) / scale;
            float leave = (along + Mathf.Sqrt(rx * rx - gap2)) / scale;
            if (leave < 0 || enter > range) return false;
            distance = Mathf.Max(0, enter);
            return true;
        }

        // 열매 송이 자리(덤불 반지름·높이 1 기준, 덤불이 돌기 전). 높이의 35~80%, 그 높이의 덤불 겉면 근처.
        static Vector3 BerryPoint(int i)
        {
            float a = i * 2.39996f, h = .35f + .45f * ((i * 37) % 9) / 8f;
            float r = Mathf.Sqrt(Mathf.Max(0, 1 - h * h * .6f)) * .9f;
            return new Vector3(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r);
        }

        // ---- 흰 아웃라인 (12-10, 그리기는 Core OutlineMarker)
        // 덤불은 지형 나무라 오브젝트가 없어서, 같은 프리팹 사본을 그 자리에 놓고 렌더러는 끈 채 아웃라인만 붙인다.
        // 열매는 열매 모양 오브젝트에 바로 붙인다.

        readonly OutlineMarker bushOutline = new OutlineMarker(), berryOutline = new OutlineMarker();
        GameObject bushCopy;
        int outlinedBush = -1;

        /// <summary>
        /// 가리킨 것에 흰 아웃라인을 그린다. berries면 그 덤불의 열매를, 아니면 덤불을. bush가 음수면 모두 끈다.
        /// 매 프레임 불러도 바뀔 때만 일한다.
        /// </summary>
        public void Highlight(int bush, bool berries)
        {
            if (bush >= list.Count) bush = -1;
            int wantBush = bush >= 0 && !berries ? bush : -1;
            bool berriesShown = bush >= 0 && berries && bush < fruit.Count && fruit[bush] != null && fruit[bush].activeSelf;
            if (wantBush != outlinedBush)
            {
                DestroyCopy();
                if (wantBush >= 0) MakeCopy(wantBush);
            }
            berryOutline.Set(berriesShown ? fruit[bush] : null);
        }

        // 지형 나무와 같은 자리·방향·크기로 프리팹 사본을 놓는다. 사본은 보이지 않고 아웃라인 모양만 빌려준다.
        void MakeCopy(int bush)
        {
            var b = list[bush];
            // 오브젝트 덤불은 사본 없이 그 오브젝트에 바로 그린다.
            if (b.obj != null)
            {
                bushOutline.Set(b.obj);
                outlinedBush = bush;
                return;
            }
            if (b.prototype < 0 || b.prototype >= prototypePrefabs.Length || prototypePrefabs[b.prototype] == null) return;
            bushCopy = Object.Instantiate(prototypePrefabs[b.prototype], b.center, Quaternion.Euler(0, b.yaw, 0));
            bushCopy.name = "Bush outline";
            bushCopy.transform.localScale = Vector3.Scale(bushCopy.transform.localScale, b.scale);
            foreach (var c in bushCopy.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            foreach (var behaviour in bushCopy.GetComponentsInChildren<MonoBehaviour>()) Object.Destroy(behaviour);
            foreach (var r in bushCopy.GetComponentsInChildren<Renderer>()) r.enabled = false;
            bushOutline.Set(bushCopy, includeHidden: true);
            outlinedBush = bush;
        }

        void DestroyCopy()
        {
            bushOutline.Clear();
            if (bushCopy) Object.Destroy(bushCopy);
            bushCopy = null;
            outlinedBush = -1;
        }

        void DisposeOutline()
        {
            DestroyCopy();
            berryOutline.Clear();
        }

        // ---- 가지·풀 꺾기 (12-10)
        // 작은 덤불은 1번, 중간은 2번, 큰 덤불은 3번(MaxStrips) 꺾을 수 있고 다시 자라지 않는다. 꺾을 때마다 덤불이 작아진다(12-21).
        // 꺾는 것은 방장에게 묻지 않고 바로 하지만, 모두에게 같은 크기로 보이게 횟수는 방장을 거쳐 나눈다.
        const int MostStrips = 3;
        // 처음 크기(덤불 몸통 너비와 높이의 평균, m)가 이보다 작으면 작은 덤불 / 중간 덤불.
        // 지금 섬(Bush1~3 모델, 배율 0.8~2.4)에서 작은·중간·큰 덤불이 거의 3분의 1씩 나오는 값이다.
        const float SmallSize = 2.3f, MediumSize = 3.3f;
        // 다 꺾을 때까지 줄어드는 크기를 횟수로 나눠 줄인다: 큰 덤불 78% → 56% → 사라짐, 중간 67% → 사라짐, 작은 것은 바로 사라짐.
        const float StripShrink = .66f;
        readonly Dictionary<Vector3Int, int> strips = new Dictionary<Vector3Int, int>();
        // 횟수가 바뀌어 크기를 다시 맞출 덤불.
        readonly HashSet<Vector3Int> resize = new HashSet<Vector3Int>();
        // 지형·오브젝트의 크기를 바꾸기 전 값. 같은 섬의 덤불을 다시 읽을 때 줄어든 크기를 처음 크기로 잘못 재지 않게 한다.
        readonly Dictionary<Vector3Int, Vector3> untouched = new Dictionary<Vector3Int, Vector3>();

        /// <summary>지금 이 덤불에서 가지·풀을 꺾을 수 있는지.</summary>
        public bool CanStrip(int bush) => StripsOf(Key(bush)) < MaxStrips(bush);

        /// <summary>이 덤불에서 가지·풀을 꺾을 수 있는 횟수. 처음 크기로 정해서 모든 PC가 같다.</summary>
        public int MaxStrips(int bush)
        {
            var b = list[bush];
            float size = b.fullRadius + b.fullHeight * .5f;
            return size < SmallSize ? 1 : size < MediumSize ? 2 : MostStrips;
        }

        // 섬이 아직 없어 모르는 덤불은 가장 많은 횟수로 본다.
        int MaxStrips(Vector3Int key) => indexOf.TryGetValue(key, out int bush) ? MaxStrips(bush) : MostStrips;

        /// <summary>그 이름의 덤불에서 지금까지 꺾은 횟수.</summary>
        public int StripsOf(Vector3Int key) => strips.TryGetValue(key, out int done) ? done : 0;

        /// <summary>한 번 꺾는다. 보이는 크기는 손이 닿은 뒤 <see cref="ShowStrips"/>로 바꾼다.</summary>
        public void Strip(int bush)
        {
            var key = Key(bush);
            strips[key] = Mathf.Min(MaxStrips(bush), StripsOf(key) + 1);
        }

        /// <summary>꺾은 횟수에 맞게 덤불을 작게 보인다.</summary>
        public void ShowStrips(Vector3Int key)
        {
            resize.Add(key);
            nextShow = 0;
        }

        /// <summary>다른 PC에서 꺾은 횟수를 적용한다. 내가 방금 꺾은 것이 되돌아가지 않게 늘어날 때만 바꾼다.</summary>
        public void SetStrips(Vector3Int key, int count)
        {
            count = Mathf.Clamp(count, 0, MaxStrips(key));
            if (count <= StripsOf(key)) return;
            strips[key] = count;
            ShowStrips(key);
        }

        /// <summary>조금이라도 꺾인 덤불과 꺾은 횟수(늦게 들어온 사람에게 보냄).</summary>
        public void CollectStrips(List<Vector3Int> keys, List<int> counts)
        {
            keys.Clear();
            counts.Clear();
            foreach (var pair in strips)
            {
                if (clearedUntil.ContainsKey(pair.Key)) continue;
                keys.Add(pair.Key);
                counts.Add(pair.Value);
            }
        }

        void TickSizes()
        {
            if (resize.Count == 0) return;
            foreach (var key in resize)
                if (indexOf.TryGetValue(key, out int bush)) Resize(key, bush);
            resize.Clear();
        }

        void Resize(Vector3Int key, int bush)
        {
            var b = list[bush];
            // 다 꺾었어도 사라지기 전까지는 마지막 한 번이 남은 크기로 둔다.
            int most = MaxStrips(bush);
            float share = 1f - StripShrink * Mathf.Min(StripsOf(key), most - 1) / most;
            b.radius = b.fullRadius * share;
            b.height = b.fullHeight * share;
            b.scale = b.fullScale * share;
            list[bush] = b;
            if (bush == outlinedBush) Highlight(-1, false);
            if (bush < fruit.Count && fruit[bush] != null) fruit[bush].GetComponent<MeshFilter>().sharedMesh = BerryMesh(b.radius, b.height);
            if (!hidden.Contains(key)) SetVisible(bush, true);
        }

        public float RegrowLeft(int bush) =>
            pickedUntil.TryGetValue(Key(bush), out var until) ? Mathf.Max(0, until - Time.time) : 0;

        public void Pick(int bush) => pickedUntil[Key(bush)] = Time.time + RegrowSeconds;

        Vector3Int Key(int bush) => Vector3Int.RoundToInt(list[bush].center * 4f);

        // ---- 다 딴 덤불 사라짐 (12-11)
        // 열매가 없고(안 열리는 덤불이거나 다 땀) 가지·잎도 다 꺾은 덤불은 지형에서 사라지고 열매도 가지도 다시 나지 않는다(12-21).
        // 사라지면 그 자리를 팔 수 있다(Core ClearedBushes).
        // 지형 나무는 지우면 번호가 밀려서, 크기를 0으로 바꿔 숨긴다(지형 데이터는 섬을 만들 때 새로 만든 것이라 에셋은 안 바뀐다).
        // 멀티는 IslandField(Net)가 방장을 거쳐 모두에게 알리고, 방장은 저장한다(BushSaveSection).

        /// <summary>사라진 덤불이 다시 자라기까지(초). 다시 자라지 않으므로 아주 긴 시간으로 둔다(무한대는 저장 파일에 못 씀).</summary>
        public const float ClearSeconds = 1e7f;
        // 다시 자랄 자리가 막혀 있으면 이만큼(초) 뒤에 다시 본다.
        const float RegrowRetry = 60f;
        readonly Dictionary<Vector3Int, float> clearedUntil = new Dictionary<Vector3Int, float>();
        // 지형에서 지금 숨겨 둔 덤불.
        readonly HashSet<Vector3Int> hidden = new HashSet<Vector3Int>();
        readonly List<Vector3Int> clearKeys = new List<Vector3Int>();
        readonly Collider[] blockers = new Collider[8];
        // 숨길 때부터 이미 무언가(돌산 바위 등)에 닿아 있던 덤불. 다시 자랄 때 이것은 막힌 것으로 보지 않는다.
        readonly HashSet<Vector3Int> touching = new HashSet<Vector3Int>();

        public bool Cleared(int bush) => clearedUntil.ContainsKey(Key(bush));

        /// <summary>열매도 없고 가지·잎도 다 꺾여 사라질 때가 됐는지.</summary>
        public bool ShouldClear(int bush) => bush >= 0 && bush < list.Count && !Cleared(bush) && !CanStrip(bush) && !Ready(bush);

        /// <summary>이 덤불을 사라지게 한다(left초 뒤 다시 자람). 다른 PC에서 온 소식·저장본도 이것으로 적용한다.</summary>
        public void ClearKey(Vector3Int key, float left)
        {
            clearedUntil[key] = Time.time + Mathf.Max(1f, left);
            Highlight(-1, false);
            nextShow = 0;
        }

        /// <summary>사라진 덤불과 다시 자라기까지 남은 시간(늦게 들어온 사람·저장용).</summary>
        public void CollectCleared(List<Vector3Int> keys, List<float> lefts)
        {
            keys.Clear();
            lefts.Clear();
            foreach (var pair in clearedUntil)
            {
                keys.Add(pair.Key);
                lefts.Add(Mathf.Max(1f, pair.Value - Time.time));
            }
        }

        /// <summary>손댄 덤불 전부(저장·아침 되돌리기용).</summary>
        public void CollectStates(List<BushState> states)
        {
            states.Clear();
            var keys = new HashSet<Vector3Int>(pickedUntil.Keys);
            keys.UnionWith(strips.Keys);
            keys.UnionWith(clearedUntil.Keys);
            foreach (var key in keys)
            {
                bool cleared = clearedUntil.ContainsKey(key);
                float left = !cleared && pickedUntil.TryGetValue(key, out var until) ? Mathf.Max(0, until - Time.time) : 0;
                int done = cleared ? 0 : StripsOf(key);
                if (cleared || left > 0 || done > 0) states.Add(new BushState { Key = key, BerryLeft = left, Strips = done, Cleared = cleared });
            }
        }

        /// <summary>저장본 되살리기: 덤불을 통째로 바꾼다(저장본에 없는 것은 손대지 않은 처음 모습).</summary>
        public void RestoreStates(IReadOnlyList<BushState> states)
        {
            clearKeys.Clear();
            clearKeys.AddRange(clearedUntil.Keys);
            foreach (var key in clearKeys) Regrow(key);
            foreach (var key in strips.Keys) resize.Add(key);
            strips.Clear();
            pickedUntil.Clear();
            seenDay = -1;
            bare.Clear();
            foreach (var state in states)
            {
                if (state.Cleared) ClearKey(state.Key, ClearSeconds);
                else
                {
                    if (state.BerryLeft > 0) PickKey(state.Key, state.BerryLeft);
                    SetStrips(state.Key, state.Strips);
                    // 마지막으로 꺾고 사라지기 직전에 저장된 덤불이 앙상한 채 남지 않게 한다.
                    if (state.Strips > 0) bare[state.Key] = Time.time + BareSeconds;
                }
            }
            nextShow = 0;
        }

        // 여럿이 같은 덤불을 함께 꺾으면 아무도 자기 화면에서 마지막 번째가 아닐 수 있다. 방장이 조금 뒤에도 남아 있는 것을 치운다.
        const float BareSeconds = 4f;
        readonly Dictionary<Vector3Int, float> bare = new Dictionary<Vector3Int, float>();

        /// <summary>방장: 참가자가 한 번 꺾은 것을 세고 지금 횟수를 돌려준다.</summary>
        public int CountStrip(Vector3Int key)
        {
            SetStrips(key, StripsOf(key) + 1);
            int done = StripsOf(key);
            if (done >= MaxStrips(key) && !clearedUntil.ContainsKey(key)) bare[key] = Time.time + BareSeconds;
            return done;
        }

        /// <summary>방장·혼자: 다 꺾였는데 아무도 치우지 않은 덤불을 사라지게 하고 true.</summary>
        public bool TryClearBare(out Vector3Int cleared)
        {
            cleared = default;
            foreach (var pair in bare)
            {
                if (Time.time < pair.Value) continue;
                cleared = pair.Key;
                bare.Remove(cleared);
                if (!ShouldClear(IndexOf(cleared))) return false;
                ClearKey(cleared, ClearSeconds);
                return true;
            }
            return false;
        }

        // 숨길 것은 숨기고, 때가 된 것은 다시 자라게 한다(ShowInterval마다).
        void TickCleared()
        {
            if (clearedUntil.Count == 0 && hidden.Count == 0) return;
            clearKeys.Clear();
            clearKeys.AddRange(clearedUntil.Keys);
            foreach (var key in clearKeys)
            {
                if (!indexOf.TryGetValue(key, out int bush)) continue;
                if (clearedUntil[key] > Time.time)
                {
                    if (hidden.Add(key))
                    {
                        SetVisible(bush, false);
                        if (Touching(bush, true)) touching.Add(key);
                    }
                    continue;
                }
                if (Blocked(key, bush)) clearedUntil[key] = Time.time + RegrowRetry;
                else Regrow(key);
            }
        }

        void Regrow(Vector3Int key)
        {
            clearedUntil.Remove(key);
            // 다시 자라면 열매도 가지도 처음처럼 있다.
            pickedUntil.Remove(key);
            if (strips.Remove(key)) resize.Add(key);
            touching.Remove(key);
            if (hidden.Remove(key) && indexOf.TryGetValue(key, out int bush)) SetVisible(bush, true);
            nextShow = 0;
        }

        // 지형 나무 크기를 0(숨김) 또는 원래대로. 땅 파기가 볼 자리도 같이 적는다.
        void SetVisible(int bush, bool visible)
        {
            var b = list[bush];
            ClearedBushes.Set(b.center.x, b.center.z, !visible);
            var key = Key(bush);
            if (b.obj != null)
            {
                if (!untouched.TryGetValue(key, out var own)) untouched[key] = own = b.obj.transform.localScale;
                b.obj.transform.localScale = own * (b.height / Mathf.Max(1e-4f, b.fullHeight));
                b.obj.SetActive(visible);
                return;
            }
            if (source == null || source.terrainData == null) return;
            // 에디터의 배치된 섬은 TerrainData가 에셋이라 고치기 전에 복사본으로 바꾼다(안 그러면 Play를 끝내도 덤불이 사라진 채 남음).
            TerrainRuntimeCopy.Ensure(source);
            var data = source.terrainData;
            if (b.instance < 0 || b.instance >= data.treeInstanceCount) return;
            var tree = data.GetTreeInstance(b.instance);
            if (!untouched.ContainsKey(key)) untouched[key] = b.fullScale;
            tree.widthScale = visible ? b.scale.x : 0f;
            tree.heightScale = visible ? b.scale.y : 0f;
            data.SetTreeInstance(b.instance, tree);
        }

        // 다시 자랄 자리를 팠거나(Core TerrainDig, 저장본에서 되살린 판 자리도 포함) 건물·사람·짐승 등이 있으면 막힌 것으로 본다.
        // 숨길 때부터 무언가에 닿아 있던 덤불(돌산 위 등)은 판 것만 본다.
        bool Blocked(Vector3Int key, int bush)
        {
            if (TerrainDig.DugNear(list[bush].center, list[bush].radius * .5f)) return true;
            return !touching.Contains(key) && Touching(bush, false);
        }

        // 그 자리에 지형 말고 닿는 것이 있는지. fixedOnly면 움직이는 것(사람·짐승)은 뺀다(숨길 때 덤불 앞에 선 나를 바위로 보지 않게).
        bool Touching(int bush, bool fixedOnly)
        {
            var b = list[bush];
            float r = Mathf.Max(.3f, b.radius * .8f);
            int count = Physics.OverlapSphereNonAlloc(b.center + Vector3.up * (r + .1f), r, blockers, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var c = blockers[i];
                if (c is TerrainCollider) continue;
                if (fixedOnly && (c is CharacterController || c.attachedRigidbody != null)) continue;
                return true;
            }
            return false;
        }

        // 지형이 바뀌었거나(섬을 다시 만듦) 나무 수가 바뀌었을 때만 다시 읽는다.
        void Refresh()
        {
            var terrain = Terrain.activeTerrain;
            if (terrain == null || terrain.terrainData == null)
            {
                if (list.Count > 0) shapesDirty = true;
                list.Clear();
                indexOf.Clear();
                cells.Clear();
                source = null;
                return;
            }
            var data = terrain.terrainData;
            if (terrain == source && data.treeInstanceCount == sourceCount && PropBushes.Version == propVersion) return;
            if (terrain != source) untouched.Clear();
            source = terrain;
            sourceCount = data.treeInstanceCount;
            propVersion = PropBushes.Version;
            Highlight(-1, false);
            list.Clear();
            indexOf.Clear();
            shapesDirty = true;
            // 새 지형은 모든 덤불이 제 크기로 있으니 사라진 덤불을 다시 숨긴다(TickCleared).
            hidden.Clear();
            foreach (var key in strips.Keys) resize.Add(key);
            nextShow = 0;

            var prototypes = data.treePrototypes;
            prototypePrefabs = new GameObject[prototypes.Length];
            var sizes = new Vector2[prototypes.Length];
            for (int p = 0; p < prototypes.Length; p++)
            {
                var prefab = prototypes[p].prefab;
                if (prefab == null || !prefab.name.StartsWith(BushPrefix, System.StringComparison.OrdinalIgnoreCase)) continue;
                prototypePrefabs[p] = prefab;
                sizes[p] = MeasurePrefab(prefab);
            }

            var origin = terrain.GetPosition();
            var size = data.size;
            var trees = data.treeInstances;
            for (int t = 0; t < trees.Length; t++)
            {
                var tree = trees[t];
                int p = tree.prototypeIndex;
                if (p < 0 || p >= prototypePrefabs.Length || prototypePrefabs[p] == null) continue;
                var center = origin + Vector3.Scale(tree.position, size);
                var measured = sizes[p];
                var key = Vector3Int.RoundToInt(center * 4f);
                if (!untouched.TryGetValue(key, out var full)) full = new Vector3(tree.widthScale, tree.heightScale, tree.widthScale);
                float radius = (measured.x > 0 ? measured.x * RadiusShare : FallbackRadius) * full.x;
                float height = (measured.y > 0 ? measured.y : FallbackHeight) * full.y;
                indexOf[key] = list.Count;
                list.Add(new Bush
                {
                    center = center,
                    radius = radius, fullRadius = radius,
                    height = height, fullHeight = height,
                    yaw = tree.rotation * Mathf.Rad2Deg,
                    prototype = p,
                    scale = full, fullScale = full,
                    instance = t,
                });
            }

            // 돌산 위처럼 오브젝트로 놓은 덤불(12-11). 크기는 그 오브젝트 모델에서 재고 배율을 곱한다.
            // 사라져 꺼 둔 것도 잴 수 있게 켜고 잰다(사라진 것은 TickCleared가 다시 끈다).
            foreach (var go in PropBushes.All)
            {
                if (go == null) continue;
                var t = go.transform;
                var center = t.position;
                var key = Vector3Int.RoundToInt(center * 4f);
                if (indexOf.ContainsKey(key)) continue;
                if (!go.activeSelf) go.SetActive(true);
                if (untouched.TryGetValue(key, out var own)) t.localScale = own;
                var measured = MeasurePrefab(go);
                var s = t.lossyScale;
                float radius = (measured.x > 0 ? measured.x * RadiusShare : FallbackRadius) * Mathf.Abs(s.x);
                float height = (measured.y > 0 ? measured.y : FallbackHeight) * Mathf.Abs(s.y);
                indexOf[key] = list.Count;
                list.Add(new Bush
                {
                    center = center,
                    radius = radius, fullRadius = radius,
                    height = height, fullHeight = height,
                    yaw = t.eulerAngles.y,
                    prototype = -1,
                    scale = s, fullScale = s,
                    instance = -1,
                    obj = go,
                });
            }
            IndexCells();
        }

        // 프리팹(크기 1)의 가로 반지름(뿌리에서 가장 먼 곳)과 높이. 가장 가까운 LOD 메시로 잰다. 못 재면 0.
        static Vector2 MeasurePrefab(GameObject prefab)
        {
            var root = prefab.transform;
            var group = prefab.GetComponentInChildren<LODGroup>();
            var lods = group != null ? group.GetLODs() : null;
            var near = new HashSet<Renderer>();
            if (lods != null && lods.Length > 0) foreach (var r in lods[0].renderers) if (r) near.Add(r);
            float radius = 0, height = 0;
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                var renderer = filter.GetComponent<Renderer>();
                if (near.Count > 0 && (renderer == null || !near.Contains(renderer))) continue;
                var toRoot = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var b = mesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                    var at = toRoot.MultiplyPoint3x4(corner);
                    // 상자 모서리까지 재면 대각선만큼 커지므로 x·z 중 큰 쪽만 본다.
                    radius = Mathf.Max(radius, Mathf.Max(Mathf.Abs(at.x), Mathf.Abs(at.z)));
                    height = Mathf.Max(height, at.y);
                }
            }
            return new Vector2(radius, height);
        }
    }
}
