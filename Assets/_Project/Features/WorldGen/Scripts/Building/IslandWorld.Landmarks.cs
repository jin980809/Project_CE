using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 레벨 요청서 L01: 필수 구조물을 임시 도형으로 그리고, 검증된 시드 목록에서 시드를 고릅니다.
    /// 비행기·화물·연료통·사다리·동굴 모델이 Pure Nature에 없어 아트가 나올 때까지 색 도형으로 둡니다.
    /// 절벽·동굴 벽만 충돌체가 있습니다(지금 이동은 Terrain 경사와 상관없이 올라가므로 벽으로 막음).
    /// </summary>
    public sealed partial class IslandWorld
    {
        [Tooltip("검증된 시드 목록(메뉴 ProjectCE > WorldGen > 시드 검증으로 만듦). 있으면 새 섬은 이 목록에서 고릅니다.")]
        [SerializeField] private TextAsset _validatedSeeds;

        [Serializable]
        private sealed class SeedList
        {
            public int genVersion;
            public string settings;
            public long[] seeds;
        }

        /// <summary>새 게임용 시드. 검증된 목록이 맞으면 거기서, 아니면 무작위로 고릅니다(L01-01).</summary>
        public ulong NewSeed()
        {
            if (_validatedSeeds != null)
            {
                var list = JsonUtility.FromJson<SeedList>(_validatedSeeds.text);
                string fingerprint = _settings != null ? _settings.Fingerprint() : "";
                if (list == null || list.seeds == null || list.seeds.Length == 0)
                    Debug.LogWarning("[IslandWorld] 검증된 시드 목록이 비어 있습니다. 무작위 시드를 씁니다.", this);
                else if (list.genVersion != IslandMapGenerator.GenVersion || list.settings != fingerprint)
                    Debug.LogWarning($"[IslandWorld] 검증된 시드 목록이 지금 생성 규칙(v{IslandMapGenerator.GenVersion})·설정과 맞지 않습니다. 시드 검증을 다시 돌리세요. 무작위 시드를 씁니다.", this);
                else
                    return (ulong)list.seeds[(int)(IslandSeeds.NewRandom() % (ulong)list.seeds.Length)];
            }
            return IslandSeeds.NewRandom();
        }

        private void ReportValidation()
        {
            var problems = IslandValidator.Check(Map);
            if (problems.Count == 0) Debug.Log($"[IslandWorld] 시드 {Map.Seed} 필수 구조물 검증 통과 (구조물 {Map.Landmarks.Count}개)", this);
            else Debug.LogWarning($"[IslandWorld] 시드 {Map.Seed} 필수 구조물 검증 실패 {problems.Count}건: " + string.Join(" / ", problems), this);
        }

        // ---------------- 임시 도형 ----------------

        private static readonly Color PlaneColor = new Color(0.92f, 0.92f, 0.88f), PlaneStripe = new Color(0.75f, 0.2f, 0.18f);
        private static readonly Color PilotColor = new Color(0.95f, 0.55f, 0.15f), CargoColor = new Color(0.55f, 0.38f, 0.2f);
        private static readonly Color FuelColor = new Color(0.85f, 0.12f, 0.1f), SmallFuelColor = new Color(0.95f, 0.75f, 0.1f);
        private static readonly Color PondColor = new Color(0.25f, 0.55f, 0.75f), CliffColor = new Color(0.45f, 0.43f, 0.4f);
        private static readonly Color CaveColor = new Color(0.12f, 0.11f, 0.1f), LadderColor = new Color(0.6f, 0.45f, 0.25f);
        private static readonly Color WolfColor = new Color(0.35f, 0.35f, 0.42f), BoarColor = new Color(0.45f, 0.3f, 0.22f);
        private static readonly Color TrunkColor = new Color(0.4f, 0.28f, 0.16f), LeafColor = new Color(0.2f, 0.42f, 0.18f);
        private static readonly Color BaseColor = new Color(0.9f, 0.9f, 0.3f);

        private readonly Dictionary<Color, Material> _landmarkMaterials = new Dictionary<Color, Material>();

        private void BuildLandmarks()
        {
            _landmarkMaterials.Clear();
            var root = new GameObject("Landmarks").transform;
            root.SetParent(_generated, false);
            foreach (var l in Map.Landmarks)
            {
                var go = new GameObject(l.Kind + (l.Kind == IslandLandmarkKind.FuelCan ? "_" + l.Site : ""));
                go.transform.SetParent(root, false);
                go.transform.SetPositionAndRotation(l.Position, Quaternion.Euler(0f, l.Yaw, 0f));
                BuildLandmark(go.transform, l);
            }
            foreach (var w in IslandLandmarks.Walls(Map)) BuildWall(root, w);
        }

        private void BuildLandmark(Transform t, in IslandLandmark l)
        {
            switch (l.Kind)
            {
                case IslandLandmarkKind.Plane:
                    // 물에 뜬 수상비행기: 동체·날개·꼬리·플로트 2개.
                    Box(t, new Vector3(0f, 1.6f, 0f), new Vector3(1.8f, 1.6f, 9f), PlaneColor);
                    Box(t, new Vector3(0f, 2.5f, 0.8f), new Vector3(12f, 0.25f, 1.8f), PlaneColor);
                    Box(t, new Vector3(0f, 2.8f, -4.2f), new Vector3(0.2f, 1.6f, 1.2f), PlaneStripe);
                    Box(t, new Vector3(-1.6f, 0.3f, 0.3f), new Vector3(0.6f, 0.5f, 7f), PlaneStripe);
                    Box(t, new Vector3(1.6f, 0.3f, 0.3f), new Vector3(0.6f, 0.5f, 7f), PlaneStripe);
                    break;
                case IslandLandmarkKind.Pilot:
                    // 다쳐 누워 있는 기장.
                    Shape(t, PrimitiveType.Capsule, new Vector3(0f, 0.3f, 0f), new Vector3(0.6f, 0.9f, 0.6f), PilotColor, Quaternion.Euler(90f, 0f, 0f));
                    break;
                case IslandLandmarkKind.BaseSite:
                    // 거점 터 16m x 16m 테두리.
                    for (int i = 0; i < 4; i++)
                    {
                        var rot = Quaternion.Euler(0f, i * 90f, 0f);
                        Box(t, rot * new Vector3(0f, 0.05f, 8f), rot * new Vector3(16f, 0.1f, 0.25f), BaseColor, abs: true);
                    }
                    break;
                case IslandLandmarkKind.Cargo:
                    Box(t, new Vector3(0f, 0.5f, 0f), new Vector3(1.4f, 1f, 1f), CargoColor, Quaternion.Euler(0f, 12f, 4f));
                    Box(t, new Vector3(1.3f, 0.35f, 0.6f), new Vector3(0.9f, 0.7f, 0.9f), CargoColor, Quaternion.Euler(8f, -20f, 0f));
                    Box(t, new Vector3(-0.8f, 0.3f, 1f), new Vector3(1.6f, 0.15f, 0.6f), CargoColor, Quaternion.Euler(0f, 40f, 10f));
                    break;
                case IslandLandmarkKind.ClueCargo:
                    // 단서 잔해: 연료통 쪽(앞)을 향해 쓰러진 상자 하나와 조각.
                    Box(t, new Vector3(0f, 0.35f, 0f), new Vector3(0.9f, 0.7f, 0.7f), CargoColor, Quaternion.Euler(0f, 0f, 15f));
                    Box(t, new Vector3(0f, 0.08f, 1.1f), new Vector3(0.3f, 0.12f, 1.2f), CargoColor);
                    break;
                case IslandLandmarkKind.FuelCan:
                    Shape(t, PrimitiveType.Cylinder, new Vector3(0f, 0.45f, 0f), new Vector3(0.6f, 0.45f, 0.6f), l.Small ? SmallFuelColor : FuelColor);
                    break;
                case IslandLandmarkKind.Pond:
                    // 수면. 물 판정은 IWaterMap(WaterNear)이 연못 목록으로 합니다.
                    Shape(t, PrimitiveType.Cylinder, Vector3.zero, new Vector3(l.Radius * 2f + 1f, 0.01f, l.Radius * 2f + 1f), PondColor);
                    break;
                case IslandLandmarkKind.Ladder:
                {
                    // 절벽 아래에서 윗면 가장자리까지 기댄 사다리. 오르기 조작은 아직 없으므로 사다리 자리는 벽이 비어 있습니다.
                    float run = l.Height / 3f + 1f;
                    float length = Mathf.Sqrt(run * run + l.Height * l.Height);
                    float tilt = Mathf.Atan2(run, l.Height) * Mathf.Rad2Deg;
                    var mid = new Vector3(0f, l.Height * 0.5f, run * 0.5f);
                    var lean = Quaternion.Euler(tilt, 0f, 0f);
                    Box(t, mid + new Vector3(-0.35f, 0f, 0f), new Vector3(0.1f, length, 0.1f), LadderColor, lean);
                    Box(t, mid + new Vector3(0.35f, 0f, 0f), new Vector3(0.1f, length, 0.1f), LadderColor, lean);
                    for (float s = 0.5f; s < length; s += 0.5f)
                        Box(t, lean * new Vector3(0f, s - length * 0.5f, 0f) + mid, new Vector3(0.7f, 0.06f, 0.06f), LadderColor, lean);
                    break;
                }
                case IslandLandmarkKind.Cave:
                    // 어두운 바닥(위가 뚫린 동굴). 실제 어둠 연출은 조명 작업 때.
                    Shape(t, PrimitiveType.Cylinder, new Vector3(0f, 0.05f, 0f), new Vector3(l.Radius * 2f, 0.02f, l.Radius * 2f), CaveColor);
                    break;
                case IslandLandmarkKind.WolfDen:
                case IslandLandmarkKind.BoarDen:
                {
                    var color = l.Kind == IslandLandmarkKind.WolfDen ? WolfColor : BoarColor;
                    Box(t, new Vector3(0f, 0.6f, 0f), new Vector3(2.5f, 1.2f, 2f), color);
                    for (int i = 0; i < 12; i++)
                    {
                        float a = i * 30f * Mathf.Deg2Rad;
                        var p = new Vector3(Mathf.Cos(a) * l.Radius, 0f, Mathf.Sin(a) * l.Radius);
                        p.y = Map.Field.SampleHeight(t.position.x + p.x, t.position.z + p.z) - t.position.y + 0.6f;
                        Box(t, p, new Vector3(0.25f, 1.2f, 0.25f), color, abs: true);
                    }
                    break;
                }
                case IslandLandmarkKind.BigTree:
                    Shape(t, PrimitiveType.Cylinder, new Vector3(0f, l.Height * 0.5f, 0f), new Vector3(2.4f, l.Height * 0.5f, 2.4f), TrunkColor);
                    Shape(t, PrimitiveType.Sphere, new Vector3(0f, l.Height - 3.5f, 0f), new Vector3(9f, 6f, 9f), LeafColor);
                    break;
            }
        }

        private void BuildWall(Transform root, in IslandLandmarks.Wall w)
        {
            var go = new GameObject("Wall");
            go.transform.SetParent(root, false);
            go.transform.position = new Vector3(w.Center.x, 0f, w.Center.y);
            const float Segment = 2.5f;
            int count = Mathf.CeilToInt(2f * Mathf.PI * w.Radius / Segment);
            var gapDir = new Vector2(Mathf.Cos(w.GapAngle), Mathf.Sin(w.GapAngle));
            var color = w.GapHalfWidth > 2f ? CaveColor : CliffColor;
            for (int i = 0; i < count; i++)
            {
                float a = (i + 0.5f) * 2f * Mathf.PI / count;
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                var p = w.Center + dir * w.Radius;
                // 입구 자리는 비웁니다.
                var v = p - w.Center;
                float along = Vector2.Dot(v, gapDir), lateral = Mathf.Abs(v.x * gapDir.y - v.y * gapDir.x);
                if (along > 0f && lateral < w.GapHalfWidth + Segment * 0.5f) continue;
                float ground = Map.Field.SampleHeight(p.x, p.y);
                float bottom = Mathf.Min(w.Bottom, ground - 0.5f), top = w.Top;
                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = "Segment";
                seg.transform.SetParent(go.transform, false);
                seg.transform.SetPositionAndRotation(new Vector3(p.x, (bottom + top) * 0.5f, p.y), Quaternion.LookRotation(new Vector3(-dir.y, 0f, dir.x)));
                seg.transform.localScale = new Vector3(0.8f, top - bottom, Segment + 0.15f);
                seg.GetComponent<Renderer>().sharedMaterial = LandmarkMaterial(color);
            }
        }

        private GameObject Box(Transform parent, Vector3 local, Vector3 size, Color color, Quaternion? rotation = null, bool abs = false)
        {
            if (abs)
            {
                // size가 회전된 벡터로 들어오면 축 크기만 씁니다.
                size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            }
            return Shape(parent, PrimitiveType.Cube, local, size, color, rotation);
        }

        private GameObject Shape(Transform parent, PrimitiveType type, Vector3 local, Vector3 scale, Color color, Quaternion? rotation = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rotation ?? Quaternion.identity;
            go.transform.localScale = scale;
            // 임시 도형은 길을 막지 않게 충돌체를 뺍니다(벽만 충돌).
            Remove(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = LandmarkMaterial(color);
            return go;
        }

        private Material LandmarkMaterial(Color color)
        {
            if (_landmarkMaterials.TryGetValue(color, out var m) && m != null) return m;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            m = new Material(shader) { name = "Landmark_" + ColorUtility.ToHtmlStringRGB(color), color = color };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            _landmarkMaterials[color] = m;
            return m;
        }

        // ---------------- 민물 ----------------

        /// <summary>연못 수면 근처면 민물. IWaterMap.WaterNear가 바다보다 먼저 봅니다.</summary>
        private bool FreshWaterNear(Vector3 position, float reach)
        {
            foreach (var l in Map.Landmarks)
            {
                if (l.Kind != IslandLandmarkKind.Pond) continue;
                float dx = position.x - l.Position.x, dz = position.z - l.Position.z, r = l.Radius + reach;
                if (dx * dx + dz * dz <= r * r && position.y < l.Position.y + 2f) return true;
            }
            return false;
        }
    }
}
