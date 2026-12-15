using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 벽·절벽에 세운 사다리(통합기획서 7-2 제작물 "사다리: 절벽을 오르는 데 쓴다", 8-1 조작 "E로 잡고 W, S로 오르내린다").
    /// - 섬이 정해 둔 자리(FindSpot)나, 사다리를 들고 보는 벽(Core LadderFitter)에 놓는다. 둘 다 꼭대기를 가장자리에 맞추고 벽에 붙인다(12-14 결정).
    /// - 뿌리(이 오브젝트)는 땅 위 발 자리에 수평으로 놓이고 앞(+Z)이 오르는 사람 쪽, 뒤(-Z)가 벽 쪽이다. 기울기는 자식(Pivot)이 맡는다.
    ///   그래서 놓기 화면이 주는 수평 방향을 그대로 쓰고, 미리보기도 같은 모양으로 기운다.
    /// - 사다리 모델로 그리고, 모델이 없으면 나무 기둥 두 개와 가로대로 그린다. 충돌체는 없다: 있으면 손을 놓고 떨어질 때 사다리와 바위 사이에 몸이 낀다(12-14 사용자).
    /// - 앞이나 꼭대기에서 우클릭을 길게 누르면 사다리 그대로 회수해 다시 쓴다(IslandField.Ladder). 무엇을 들고 있어도 된다.
    /// - 로컬 멀티는 LocalBuildSync가 All을 훑어 새 사다리·없어진 사다리를 다른 PC에 알린다.
    /// </summary>
    public sealed class FieldLadder : MonoBehaviour
    {
        /// <summary>사다리 면에서 매달린 사람 발 위치까지(m, 수평 앞쪽).</summary>
        public const float ClimbBack = .28f;
        /// <summary>가로대 간격(m, 사다리를 따라). 오르기 클립이 한 번에 딛는 높이와 같아야 손발이 가로대에 맞는다.</summary>
        public const float RungStep = 1f / 3f;
        const float RailHalfGap = .22f, RailSize = .06f, RungRadius = .025f, RailOverTop = .7f;
        // 놓으려는 곳이 정해진 자리와 이만큼(m) 안이면 그 자리로 본다.
        const float SpotSnap = 1f;

        static readonly List<FieldLadder> all = new List<FieldLadder>();
        public static IReadOnlyList<FieldLadder> All => all;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly Color Wood = new Color(.47f, .33f, .2f);
        static Material woodMaterial, baseMaterial;

        /// <summary>로컬 멀티 번호. 0이면 아직 알리지 않은 새 사다리.</summary>
        public long NetId { get; set; }
        public bool IsLookout { get; private set; }

        /// <summary>사다리 길이(m, 발에서 꼭대기 가장자리까지, 기운 방향으로).</summary>
        public float Length { get; private set; }

        /// <summary>기운 각도(°, 0이면 똑바로 섬).</summary>
        public float Lean { get; private set; }

        /// <summary>꼭대기에서 올라서는 자리(벽 위 면).</summary>
        public Vector3 Landing { get; private set; }

        public Vector3 Foot => transform.position;

        /// <summary>사람 쪽(벽 반대쪽) 수평 방향.</summary>
        public Vector3 Front => transform.forward;

        /// <summary>사다리가 뻗은 방향(발 → 꼭대기).</summary>
        public Vector3 Axis => transform.rotation * Tilt(Lean) * Vector3.up;

        /// <summary>사다리를 따라 s(m) 올라간 곳에 매달린 사람 발 위치.</summary>
        public Vector3 ClimbPoint(float s) => Foot + Axis * s + Front * ClimbBack;

        /// <summary>feet에 매달려 있다면 사다리를 따라 얼마나(m) 올라간 것인지(ClimbPoint의 반대).</summary>
        public float HeightAt(Vector3 feet) => Vector3.Dot(feet - Foot - Front * ClimbBack, Axis);

        /// <summary>feet 자리에 매달린 사람이 잡고 있는 사다리. 다른 사람 아바타는 어느 사다리인지 받지 않으므로 자리로 찾는다.</summary>
        public static FieldLadder HeldAt(Vector3 feet)
        {
            FieldLadder best = null;
            float bestGap = HeldReach * HeldReach;
            foreach (var ladder in all)
            {
                if (ladder == null) continue;
                float s = Mathf.Clamp(ladder.HeightAt(feet), 0f, ladder.Length);
                // 꼭대기 면에서 막 잡으려는 사람은 올라서는 자리에 서 있다.
                float gap = Mathf.Min((ladder.ClimbPoint(s) - feet).sqrMagnitude, (ladder.Landing - feet).sqrMagnitude);
                if (gap >= bestGap) continue;
                bestGap = gap;
                best = ladder;
            }
            return best;
        }

        // 잡거나 올라서는 동안에는 사다리에서 조금 떨어져 있다.
        const float HeldReach = 1.5f;

        /// <summary>
        /// 꼭대기로 올라서기 시작하는(꼭대기에서 잡고 내려오면 매달리는) 높이(m, 사다리를 따라).
        /// 올라서는 클립이 가로대 다섯 칸 아래에서 시작한다: 높은 쪽 손이 가장자리에 닿는 높이.
        /// </summary>
        public float TopHold => Mathf.Max(0f, Length - RungStep * TopRungs);
        const int TopRungs = 5;

        /// <summary>TopHold에 매달린 사람 발 위치.</summary>
        public Vector3 TopFeet => ClimbPoint(TopHold);

        /// <summary>바닥에서 사다리를 잡을 때·내려와 설 때의 자리.</summary>
        public Vector3 BottomStand => Foot + Front * (ClimbBack + .45f);

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        /// <summary>사다리를 세운다(값은 FindSpot이 준 것, 또는 다른 PC가 보낸 것).</summary>
        public static FieldLadder Build(Vector3 foot, Quaternion rotation, float length, float lean, Vector3 landing, bool lookout = false)
        {
            var go = new GameObject(lookout ? "Lookout" : "Ladder");
            go.transform.SetPositionAndRotation(foot, rotation);
            var ladder = go.AddComponent<FieldLadder>();
            ladder.Length = length;
            ladder.Lean = lean;
            ladder.Landing = landing;
            ladder.IsLookout = lookout;
            if (lookout)
            {
                LookoutBuilder.Attach(ladder);
                return ladder;
            }
            if (woodMaterial == null) woodMaterial = PrimitiveMaterial(Wood);
            Shape(go.transform, length, lean, woodMaterial, true);
            return ladder;
        }

        /// <summary>
        /// 이 자리(at)에 정해진 사다리 자리(Core LadderAnchors)를 찾아 놓을 모양을 준다.
        /// foot·facing은 수평, length는 기운 방향 길이, lean은 기운 각도.
        /// </summary>
        public static bool FindSpot(Vector3 at, out Vector3 foot, out Quaternion facing, out float length, out float lean, out Vector3 landing)
        {
            float best = SpotSnap * SpotSnap;
            LadderAnchor? pick = null;
            foreach (var spot in LadderAnchors.All)
            {
                float gap = (at - spot.Foot).sqrMagnitude;
                if (gap > best) continue;
                best = gap;
                pick = spot;
            }
            return ShapeOf(pick ?? default, out foot, out facing, out length, out lean, out landing);
        }

        /// <summary>사다리 자리 하나를 놓을 모양(발·방향·길이·기울기·올라설 곳)으로 바꾼다. 쓸 수 없는 자리면 false.</summary>
        internal static bool ShapeOf(LadderAnchor anchor, out Vector3 foot, out Quaternion facing, out float length, out float lean, out Vector3 landing)
        {
            foot = anchor.Foot;
            facing = Quaternion.identity;
            length = 0f;
            lean = 0f;
            landing = anchor.Landing;
            var front = new Vector3(anchor.Front.x, 0f, anchor.Front.z);
            if (front.sqrMagnitude < 1e-4f) return false;
            var span = anchor.Top - anchor.Foot;
            if (span.y < LadderAnchor.MinRise || span.y > LadderAnchor.MaxRise) return false;
            facing = Quaternion.LookRotation(front.normalized);
            length = span.magnitude;
            lean = Mathf.Atan2(new Vector2(span.x, span.z).magnitude, span.y) * Mathf.Rad2Deg;
            return true;
        }

        /// <summary>이 발 자리에서 spacing(m) 안에 이미 사다리가 서 있는지.</summary>
        public static bool Occupied(Vector3 foot, float spacing = .8f)
        {
            foreach (var ladder in all)
            {
                if (ladder == null) continue;
                var gap = ladder.Foot - foot;
                if (Mathf.Abs(gap.y) < 1.5f && gap.x * gap.x + gap.z * gap.z < spacing * spacing) return true;
            }
            return false;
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
                // 모델(높이 2.7m)은 Blender 축 변환 때문에 X로 -90° 돌아간 채 들어와서, 모델 자체의 Y 배율은 높이가 아니라 두께를 늘린다(12-15).
                // 빈 부모를 위(Y)로 늘리고 모델은 그 아래에 그대로 둔다.
                var railHolder = new GameObject("Rails").transform;
                railHolder.SetParent(pivot, false);
                railHolder.localScale = new Vector3(1, rail / 2.7f, 1);
                WorldPropModels.Create(railAsset, railHolder, solid ? null : material);
                for (float y = LowestRung(length); y <= rail - .05f; y += RungStep)
                    WorldPropModels.Create(rungAsset, pivot, solid ? null : material).localPosition = Vector3.up * y;
                ShapeKey(root, length, lean);
                return;
            }
            for (int side = -1; side <= 1; side += 2)
                Part(pivot, PrimitiveType.Cube, new Vector3(side * RailHalfGap, rail * .5f, 0), new Vector3(RailSize, rail, RailSize), Quaternion.identity, material, solid);
            for (float y = LowestRung(length); y <= rail - .05f; y += RungStep)
                Part(pivot, PrimitiveType.Cylinder, new Vector3(0, y, 0), new Vector3(RungRadius * 2, RailHalfGap, RungRadius * 2), Quaternion.Euler(0, 0, 90), material, solid);
            ShapeKey(root, length, lean);
        }

        // 올라서는 동작이 가장자리에 맞으므로 가로대는 꼭대기에서부터 센다. 손이 가장자리 위를 잡기도 해서 기둥 끝까지 단다.
        static float LowestRung(float length)
        {
            float lowest = Mathf.Repeat(length, RungStep);
            return lowest < .12f ? lowest + RungStep : lowest;
        }

        /// <summary>Shape로 짠 모양이 이 길이·기울기와 같은지(미리보기를 다시 짤지 정할 때).</summary>
        internal static bool ShapeMatches(Transform root, float length, float lean) =>
            root.childCount > 0 && root.GetChild(0).name == KeyName(length, lean);

        static void ShapeKey(Transform root, float length, float lean) => root.GetChild(root.childCount - 1).name = KeyName(length, lean);

        static string KeyName(float length, float lean) => "Pivot " + length.ToString("0.00") + " " + lean.ToString("0.0");

        static void Part(Transform parent, PrimitiveType shape, Vector3 position, Vector3 size, Quaternion rotation, Material material, bool shadows)
        {
            var part = RuntimeMaterials.CreatePrimitive(shape);
            Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localRotation = rotation;
            part.transform.localScale = size;
            var renderer = part.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            if (!shadows) renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>사다리를 없앤다. 사다리를 가방에 돌려주는 것은 회수한 쪽이 한다(다른 PC 소식으로 치울 때는 주지 않음).</summary>
        public void Demolish()
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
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
