using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 벽·절벽에 세운 사다리(통합기획서 7-2 제작물 "사다리: 절벽을 오르는 데 쓴다", 8-1 조작 "E로 잡고 W, S로 오르내린다").
    /// - 놓을 때 기대는 벽을 위로 재서 꼭대기(올라설 면)를 찾는다. 사다리는 그 가장자리에 윗부분을 걸치고, 발은 벽에서 떨어뜨려 기울여 세운다(Measure).
    ///   올라설 면이 없거나(나무 기둥처럼 좁은 것 포함) 발 놓을 땅이 없으면 놓지 않는다.
    /// - 뿌리(이 오브젝트)는 땅 위 발 자리에 수평으로 놓이고 앞(+Z)이 오르는 사람 쪽, 뒤(-Z)가 벽 쪽이다. 기울기는 자식(Pivot)이 맡는다.
    ///   그래서 놓기 화면이 주는 수평 방향을 그대로 쓰고, 미리보기도 같은 모양으로 기운다.
    /// - 모델이 없어 나무 기둥 두 개와 가로대로 그린다. 기둥에만 충돌체가 있다(철거 모드에서 고르기 위해). 오르는 사람과는 부딪히지 않게 한다.
    /// - 건설 모드(B)의 철거(X)로 치우면 재료 절반을 돌려받는다(IDemolishable).
    /// - 로컬 멀티는 LocalBuildSync가 All을 훑어 새 사다리·없어진 사다리를 다른 PC에 알린다.
    /// </summary>
    public sealed class FieldLadder : MonoBehaviour, IDemolishable
    {
        public const float MaxHeight = 12f, MinHeight = 1.2f;
        /// <summary>사다리 윗부분과 벽 사이 틈(m).</summary>
        public const float WallGap = .15f;
        /// <summary>기울기: 높이 1m마다 발을 벽에서 이만큼 뗀다(약 15°).</summary>
        public const float LeanPerMeter = .27f;
        /// <summary>사다리 면에서 매달린 사람 발 위치까지(m, 수평 앞쪽).</summary>
        public const float ClimbBack = .28f;
        const float RailHalfGap = .22f, RailSize = .06f, RungStep = .3f, RungRadius = .025f, RailOverTop = .7f;
        // 발 놓을 땅이 이 정도 기울어도 된다(법선 y, 약 53°까지). 섬 비탈 발치에도 세울 수 있게 0.7에서 낮췄다.
        const float FootFlat = .6f;
        // 쉽게 놓기: 섬이 정해 둔 사다리 자리에 붙는 거리, 커서 근처 벽을 찾는 거리, 벽 후보를 재 보는 최대 횟수.
        const float AnchorSnap = 5f, NearbyWall = 3.5f;
        const int NearbyTries = 8, NearbyRays = 16;
        // 발 놓을 땅을 찾을 때 벽에서 사람 쪽으로 볼 최대 거리.
        const float WallSearch = MaxHeight * LeanPerMeter + 1.8f;

        static readonly List<FieldLadder> all = new List<FieldLadder>();
        public static IReadOnlyList<FieldLadder> All => all;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly Color Wood = new Color(.47f, .33f, .2f);
        static Material woodMaterial, baseMaterial;
        // 철거 때 돌려받는 재료(제작 재료 나무 6·풀잎 3의 절반, 작업대·상자와 같은 규칙).
        static readonly ResourceCost[] Refund = { new ResourceCost(ResourceType.Wood, 3), new ResourceCost(ResourceType.Herb, 1) };

        Renderer[] renderers;
        MaterialPropertyBlock block;

        /// <summary>로컬 멀티 번호. 0이면 아직 알리지 않은 새 사다리.</summary>
        public long NetId { get; set; }

        /// <summary>사다리 길이(m, 발에서 꼭대기 가장자리까지, 기운 방향으로).</summary>
        public float Length { get; private set; }

        /// <summary>기운 각도(°, 0이면 똑바로 섬).</summary>
        public float Lean { get; private set; }

        /// <summary>꼭대기에서 올라서는 자리(벽 위 면).</summary>
        public Vector3 Landing { get; private set; }

        /// <summary>기둥들(오르는 동안 몸과 부딪히지 않게 끈다).</summary>
        public Collider[] Colliders { get; private set; }

        public Vector3 Foot => transform.position;

        /// <summary>사람 쪽(벽 반대쪽) 수평 방향.</summary>
        public Vector3 Front => transform.forward;

        /// <summary>사다리가 뻗은 방향(발 → 꼭대기).</summary>
        public Vector3 Axis => transform.rotation * Tilt(Lean) * Vector3.up;

        /// <summary>사다리를 따라 s(m) 올라간 곳에 매달린 사람 발 위치.</summary>
        public Vector3 ClimbPoint(float s) => Foot + Axis * s + Front * ClimbBack;

        /// <summary>바닥에서 사다리를 잡을 때·내려와 설 때의 자리.</summary>
        public Vector3 BottomStand => Foot + Front * (ClimbBack + .45f);

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        /// <summary>사다리를 세운다(값은 Measure로 잰 것, 또는 다른 PC가 보낸 것).</summary>
        public static FieldLadder Build(Vector3 foot, Quaternion rotation, float length, float lean, Vector3 landing)
        {
            var go = new GameObject("Ladder");
            go.transform.SetPositionAndRotation(foot, rotation);
            var ladder = go.AddComponent<FieldLadder>();
            ladder.Length = length;
            ladder.Lean = lean;
            ladder.Landing = landing;
            if (woodMaterial == null) woodMaterial = PrimitiveMaterial(Wood);
            Shape(go.transform, length, lean, woodMaterial, true);
            ladder.renderers = go.GetComponentsInChildren<Renderer>();
            ladder.Colliders = go.GetComponentsInChildren<Collider>();
            return ladder;
        }

        /// <summary>
        /// at(커서가 가리킨 곳) 근처, rotation 뒤쪽(-Z)의 벽에 사다리를 세울 수 있는지 잰다.
        /// 1) 벽을 찾고 벽을 따라 올라가 벽이 끝나는 높이와 그 위 올라설 면(넓어야 함)을 찾는다.
        /// 2) 꼭대기 가장자리에서 높이에 비례해 벽에서 떨어진 땅에 발을 놓는다.
        /// foot·rotation은 수평, length는 기운 방향 길이, lean은 기운 각도.
        /// </summary>
        public static bool Measure(Vector3 at, Quaternion rotation, out Vector3 foot, out float length, out float lean, out Vector3 landing, out string reason)
        {
            int mask = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);
            var front = rotation * Vector3.forward;
            front.y = 0;
            front = front.sqrMagnitude > 1e-4f ? front.normalized : Vector3.forward;
            var toWall = -front;
            var right = Vector3.Cross(Vector3.up, front);
            foot = at;
            length = 0;
            lean = 0;
            landing = at;
            // 벽 면을 가리켜도 되게 사람 쪽으로 조금 물러나 바닥을 찾는다.
            if (!Physics.Raycast(at + front * .35f + Vector3.up * 1.5f, Vector3.down, out var floorHit, 6f, mask, QueryTriggerInteraction.Ignore)
                || floorHit.normal.y < FootFlat)
            {
                reason = "평평한 땅에 놓아 주세요";
                return false;
            }
            var origin = floorHit.point + Vector3.up * .7f;
            if (!Physics.Raycast(origin, toWall, out var wallHit, WallSearch, mask, QueryTriggerInteraction.Ignore)
                || Mathf.Abs(wallHit.normal.y) > .6f)
            {
                reason = "기댈 벽·바위가 없어요 (벽 앞 땅을 가리켜 주세요)";
                return false;
            }
            // 나무 기둥처럼 좁은 것에는 기대지 않는다: 사다리 양쪽 기둥 자리 모두 벽이 있어야 한다.
            for (int side = -1; side <= 1; side += 2)
                if (!Physics.Raycast(origin + right * (side * RailHalfGap), toWall, wallHit.distance + .5f, mask, QueryTriggerInteraction.Ignore))
                {
                    reason = "벽이 좁아요 (나무 말고 바위·절벽에 세워 주세요)";
                    return false;
                }
            // 벽 바로 앞(틈만큼 떨어진) 기준선. 여기서 벽을 따라 위로 올라가 벽이 끝나는 높이를 찾는다.
            var line = floorHit.point + toWall * Mathf.Max(0f, wallHit.distance - WallGap);
            float edge = -1;
            for (float h = .9f; h <= MaxHeight + .01f; h += .2f)
            {
                if (Physics.Raycast(line + Vector3.up * h, toWall, WallGap + .5f, mask, QueryTriggerInteraction.Ignore)) continue;
                edge = h;
                break;
            }
            if (edge < 0)
            {
                reason = "벽이 너무 높아요 (사다리는 " + MaxHeight.ToString("0") + "m까지)";
                return false;
            }
            // 벽 위 올라설 면: 벽 끝 높이 근처를 벽 안쪽에서 내려다본다. 사람이 설 만큼 넓어야 한다(가운데 + 둘레 네 곳).
            var probe = line + toWall * (WallGap + .7f) + Vector3.up * (edge + 1.2f);
            if (!Physics.Raycast(probe, Vector3.down, out var topHit, 2.4f, mask, QueryTriggerInteraction.Ignore) || topHit.normal.y < .7f
                || !Wide(topHit.point, front, right, mask))
            {
                reason = "꼭대기에 올라설 곳이 없어요";
                return false;
            }
            if (Physics.CheckCapsule(topHit.point + Vector3.up * .45f, topHit.point + Vector3.up * 1.6f, .28f, mask, QueryTriggerInteraction.Ignore))
            {
                reason = "꼭대기가 좁아요";
                return false;
            }
            landing = topHit.point;
            // 사다리 윗부분이 걸치는 곳: 기준선 위, 꼭대기 면 높이.
            var top = new Vector3(line.x, landing.y, line.z);
            // 발: 높이에 비례해 벽에서 떨어진 땅. 땅 높이가 달라지면 한 번 더 맞춘다.
            float rise = top.y - line.y;
            for (int i = 0; i < 2; i++)
            {
                var guess = line + front * Mathf.Max(.3f, rise * LeanPerMeter);
                if (!Physics.Raycast(new Vector3(guess.x, top.y + .5f, guess.z), Vector3.down, out var footHit, rise + 3f, mask, QueryTriggerInteraction.Ignore)
                    || footHit.normal.y < FootFlat || footHit.point.y > top.y - MinHeight)
                {
                    reason = "사다리 발을 놓을 땅이 없어요";
                    return false;
                }
                foot = footHit.point;
                rise = top.y - foot.y;
            }
            if (rise < MinHeight)
            {
                reason = "벽이 낮아요 (사다리 없이 오를 수 있어요)";
                return false;
            }
            if (rise > MaxHeight)
            {
                reason = "벽이 너무 높아요 (사다리는 " + MaxHeight.ToString("0") + "m까지)";
                return false;
            }
            var span = top - foot;
            var flat = new Vector3(span.x, 0, span.z);
            length = span.magnitude;
            lean = Mathf.Atan2(flat.magnitude, span.y) * Mathf.Rad2Deg;
            // 사다리 몸이 지나는 자리가 막혔으면(사이에 바위 턱 등) 놓지 않는다.
            if (Physics.Raycast(foot + Vector3.up * .4f + front * .05f, (top - foot - Vector3.up * .4f).normalized, Mathf.Max(0, length - 1f), mask, QueryTriggerInteraction.Ignore))
            {
                reason = "사다리를 기댈 길이 막혀 있어요";
                return false;
            }
            reason = null;
            return true;
        }

        /// <summary>
        /// 놓기 화면용 쉬운 자리 찾기. 방향은 이쪽이 정한다(facing, R로 돌릴 필요 없음).
        /// 1) 섬 생성이 정해 둔 사다리 자리(큰 나무 발판, 절벽 고원) 발·꼭대기에서 커서가 AnchorSnap 안이면 그 자리에 붙인다.
        ///    큰 나무는 기둥이 좁아 Measure가 거르므로 이 길로만 세울 수 있다.
        /// 2) 커서 앞 벽에 그대로 재 본다(rotation은 놓기 화면이 준 방향).
        /// 3) 커서 둘레 NearbyWall 안의 벽을 찾아 가까운 순서로, 벽 면이 보는 쪽을 앞으로 해서 재 본다.
        ///    벽·바위 자체를 가리켜도, 벽 앞 땅을 대충 가리켜도 붙는다.
        /// </summary>
        public static bool FindSpot(Vector3 at, Quaternion rotation, out Vector3 foot, out Quaternion facing, out float length, out float lean, out Vector3 landing, out string reason)
        {
            if (SnapToAnchor(at, out foot, out facing, out length, out lean, out landing))
            {
                reason = null;
                return true;
            }
            facing = rotation;
            if (Measure(at, rotation, out foot, out length, out lean, out landing, out reason)) return true;
            string firstReason = reason;

            int mask = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);
            var origin = at + Vector3.up * .9f;
            var hits = new List<RaycastHit>(NearbyRays);
            for (int i = 0; i < NearbyRays; i++)
            {
                float a = i * (360f / NearbyRays) * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                // 커서가 벽 면 위에 있으면 원점이 면에 붙어 맞지 않으므로 조금 뒤에서 쏜다.
                if (Physics.Raycast(origin - dir * .3f, dir, out var hit, NearbyWall + .3f, mask, QueryTriggerInteraction.Ignore)
                    && Mathf.Abs(hit.normal.y) <= .6f)
                    hits.Add(hit);
            }
            hits.Sort((x, y) => x.distance.CompareTo(y.distance));
            var tried = new List<Vector3>(NearbyTries);
            int tries = 0;
            foreach (var hit in hits)
            {
                if (tries >= NearbyTries) break;
                var normal = new Vector3(hit.normal.x, 0f, hit.normal.z);
                if (normal.sqrMagnitude < 1e-4f) continue;
                normal.Normalize();
                // 거의 같은 벽 자리는 한 번만 잰다.
                bool same = false;
                foreach (var t in tried)
                    if ((t - hit.point).sqrMagnitude < 1f) { same = true; break; }
                if (same) continue;
                tried.Add(hit.point);
                tries++;
                // 벽 앞 땅을 찾는다(커서가 벽 높은 곳이어도 땅까지 내려간다).
                var front = hit.point + normal * .6f;
                if (!Physics.Raycast(front + Vector3.up * .5f, Vector3.down, out var ground, MaxHeight + 4f, mask, QueryTriggerInteraction.Ignore)) continue;
                var turn = Quaternion.LookRotation(normal);
                if (!Measure(ground.point, turn, out foot, out length, out lean, out landing, out reason)) continue;
                facing = turn;
                return true;
            }
            reason = firstReason;
            return false;
        }

        // 가장 가까운 섬 사다리 자리(발이나 꼭대기 기준, 수평 거리).
        static bool SnapToAnchor(Vector3 at, out Vector3 foot, out Quaternion facing, out float length, out float lean, out Vector3 landing)
        {
            foot = at;
            facing = Quaternion.identity;
            length = 0f;
            lean = 0f;
            landing = at;
            float best = AnchorSnap * AnchorSnap;
            int pick = -1;
            var anchors = LadderAnchors.All;
            for (int i = 0; i < anchors.Count; i++)
            {
                float d = Mathf.Min(FlatSqr(at - anchors[i].Foot), FlatSqr(at - anchors[i].Top));
                if (d > best) continue;
                best = d;
                pick = i;
            }
            if (pick < 0) return false;
            var anchor = anchors[pick];
            var front = new Vector3(anchor.Front.x, 0f, anchor.Front.z);
            if (front.sqrMagnitude < 1e-4f) return false;
            var span = anchor.Top - anchor.Foot;
            if (span.y < MinHeight || span.y > MaxHeight) return false;
            foot = anchor.Foot;
            facing = Quaternion.LookRotation(front.normalized);
            length = span.magnitude;
            lean = Mathf.Atan2(new Vector2(span.x, span.z).magnitude, span.y) * Mathf.Rad2Deg;
            landing = anchor.Landing;
            return true;
        }

        static float FlatSqr(Vector3 v) => v.x * v.x + v.z * v.z;

        // 꼭대기 면이 사람이 설 만큼 넓은지: 둘레 네 곳도 비슷한 높이의 평평한 면이어야 한다(나무 꼭대기·좁은 바위 끝 거르기).
        static bool Wide(Vector3 center, Vector3 front, Vector3 right, int mask)
        {
            const float radius = .45f;
            var offsets = new[] { front * radius, -front * radius, right * radius, -right * radius };
            foreach (var offset in offsets)
            {
                var from = center + offset + Vector3.up * 1f;
                if (!Physics.Raycast(from, Vector3.down, out var hit, 2f, mask, QueryTriggerInteraction.Ignore)
                    || hit.normal.y < .6f || Mathf.Abs(hit.point.y - center.y) > .5f)
                    return false;
            }
            return true;
        }

        /// <summary>벽 쪽(-Z)으로 lean° 기울이는 회전(뿌리 기준).</summary>
        static Quaternion Tilt(float lean)
        {
            float a = lean * Mathf.Deg2Rad;
            return Quaternion.FromToRotation(Vector3.up, new Vector3(0, Mathf.Cos(a), -Mathf.Sin(a)));
        }

        /// <summary>기둥 두 개 + 가로대를 기운 자식(Pivot) 아래에 짠다. 미리보기도 같은 모양을 쓴다.</summary>
        internal static void Shape(Transform root, float length, float lean, Material material, bool solid)
        {
            // Destroy는 프레임 끝에 지우므로 먼저 떼어 내야 새로 짠 것과 섞여 칠해지지 않는다.
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                var old = root.GetChild(i);
                old.SetParent(null, false);
                Destroy(old.gameObject);
            }
            var pivot = new GameObject("Pivot").transform;
            pivot.SetParent(root, false);
            pivot.localRotation = Tilt(lean);
            float rail = length + RailOverTop;
            var railAsset = WorldPropModels.Load("ladder_rails");
            var rungAsset = WorldPropModels.Load("ladder_rung");
            if (railAsset != null && rungAsset != null)
            {
                var rails = WorldPropModels.Create(railAsset, pivot, solid ? null : material);
                rails.localScale = new Vector3(1, rail / 2.7f, 1);
                for (float y = RungStep; y <= length + .01f; y += RungStep)
                    WorldPropModels.Create(rungAsset, pivot, solid ? null : material).localPosition = Vector3.up * y;
                if (solid)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var box = pivot.gameObject.AddComponent<BoxCollider>();
                        box.center = new Vector3(side * RailHalfGap, rail * .5f, 0);
                        box.size = new Vector3(RailSize, rail, RailSize);
                    }
                ShapeKey(root, length, lean);
                return;
            }
            for (int side = -1; side <= 1; side += 2)
                Part(pivot, PrimitiveType.Cube, new Vector3(side * RailHalfGap, rail * .5f, 0), new Vector3(RailSize, rail, RailSize), Quaternion.identity, material, solid, solid);
            for (float y = RungStep; y <= length + .01f; y += RungStep)
                Part(pivot, PrimitiveType.Cylinder, new Vector3(0, y, 0), new Vector3(RungRadius * 2, RailHalfGap, RungRadius * 2), Quaternion.Euler(0, 0, 90), material, solid, false);
            ShapeKey(root, length, lean);
        }

        /// <summary>Shape로 짠 모양이 이 길이·기울기와 같은지(미리보기를 다시 짤지 정할 때).</summary>
        internal static bool ShapeMatches(Transform root, float length, float lean) =>
            root.childCount > 0 && root.GetChild(0).name == KeyName(length, lean);

        static void ShapeKey(Transform root, float length, float lean) => root.GetChild(root.childCount - 1).name = KeyName(length, lean);

        static string KeyName(float length, float lean) => "Pivot " + length.ToString("0.00") + " " + lean.ToString("0.0");

        static void Part(Transform parent, PrimitiveType shape, Vector3 position, Vector3 size, Quaternion rotation, Material material, bool shadows, bool collider)
        {
            var part = RuntimeMaterials.CreatePrimitive(shape);
            if (!collider) Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localRotation = rotation;
            part.transform.localScale = size;
            var renderer = part.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            if (!shadows) renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ---- 철거(건설 모드 X)

        public string DisplayName => "사다리";

        public Vector3 Position => Foot;

        /// <summary>사다리 몸(발 → 꼭대기 선분)에서 position까지의 수평 거리.</summary>
        public float DistanceTo(Vector3 position)
        {
            var axis = Axis;
            float s = Mathf.Clamp(Vector3.Dot(position - Foot, axis), 0f, Length);
            var near = Foot + axis * s;
            if (Mathf.Abs(position.y - near.y) > 2.5f) return float.MaxValue;
            return Vector2.Distance(new Vector2(near.x, near.z), new Vector2(position.x, position.z));
        }

        public void SetHighlight(bool highlighted)
        {
            if (renderers == null) return;
            if (block == null) block = new MaterialPropertyBlock();
            var color = Color.Lerp(Wood, new Color(1, .25f, .2f), .6f);
            foreach (var renderer in renderers)
            {
                if (renderer == null) continue;
                if (!highlighted)
                {
                    renderer.SetPropertyBlock(null);
                    continue;
                }
                block.SetColor(BaseColorId, color);
                block.SetColor(ColorId, color);
                renderer.SetPropertyBlock(block);
            }
        }

        public IReadOnlyList<ResourceCost> Demolish()
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
            return Refund;
        }

        // ---- 재질

        // 기본 도형의 URP Lit 재질을 복사해 색만 바꾼다(셰이더를 이름으로 찾지 않아 빌드에서도 같은 셰이더).
        internal static Material PrimitiveMaterial(Color color)
        {
            var material = new Material(BaseMaterial());
            if (material.HasProperty(BaseColorId)) material.SetColor(BaseColorId, color);
            if (material.HasProperty(ColorId)) material.SetColor(ColorId, color);
            return material;
        }

        /// <summary>기본 도형의 재질(공유). 고치지 말고 복사해서 쓴다.</summary>
        internal static Material BaseMaterial()
        {
            if (baseMaterial != null) return baseMaterial;
            var probe = RuntimeMaterials.CreatePrimitive(PrimitiveType.Cube);
            baseMaterial = probe.GetComponent<Renderer>().sharedMaterial;
            Destroy(probe);
            return baseMaterial;
        }
    }
}
