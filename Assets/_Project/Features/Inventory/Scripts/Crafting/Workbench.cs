using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 작업대(기획서 5-7 시설). 맨손 제작으로 만들고, 가까이 있으면 작업대 제작법을 쓸 수 있습니다.
    /// - 놓을 자리는 FacilityPlacement에서 커서로 고릅니다(미리보기 초록/빨강).
    /// - 건설 모드(B)의 철거(X)로 치울 수 있고, 재료 절반을 돌려받습니다(IDemolishable).
    /// 모델이 없어서 기본 도형으로 만들고, 상자 충돌체 하나로 길을 막습니다(점프해서 올라설 수도 있음).
    /// 아직 모닥불 시설 칸·단계는 없습니다.
    /// </summary>
    public class Workbench : MonoBehaviour, IDemolishable
    {
        private static readonly List<Workbench> Benches = new List<Workbench>();
        public static readonly Vector3 Size = new Vector3(1.4f, .8f, .8f);
        private const float TopThickness = .1f;
        // 작업대 제작이 되는 거리(작업대 가장자리에서).
        public const float UseRange = 1.5f;
        // 사람과 작업대 사이에 남겨야 하는 틈(사람 몸 위에 놓지 않게).
        private const float PersonGap = .3f;
        private static readonly Color Wood = new Color(.5f, .34f, .2f);
        // 철거하면 돌려받는 재료(제작 재료 나무 8·돌 4의 절반).
        // 회수하면 만들 때 든 재료 전부(12-18).
        private static readonly ResourceCost[] Refund = { new ResourceCost(ResourceType.WorkbenchKit, 1) };
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => Benches.Clear();

        // 놓기 화면(FacilityPlacement)이 종류만 보고 찾도록 등록한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterBuilder() => Facilities.Register(FacilityKind.Workbench, new Builder());

        private sealed class Builder : IFacilityBuilder
        {
            public string Name => "작업대";
            public GameObject BuildGhost() => Workbench.BuildGhost();
            public void SetGhostColor(GameObject ghost, Color color) => Workbench.SetGhostColor(ghost, color);
            public bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason) =>
                Workbench.CheckSpot(at, rotation, person, out floor, out reason);
            public void Build(Vector3 position, Quaternion rotation) => Workbench.Build(position, rotation);
        }

        /// <summary>지금 섬에 있는 작업대(멀티 동기화가 새로 생긴 것·없어진 것을 찾을 때 씀).</summary>
        public static IReadOnlyList<Workbench> All => Benches;

        /// <summary>멀티에서 PC끼리 같은 작업대를 가리키는 번호. 0이면 아직 다른 PC에 알리지 않은 것.</summary>
        public long NetId { get; set; }

        private void OnEnable() => Benches.Add(this);
        private void OnDisable() => Benches.Remove(this);

        public string DisplayName => "작업대";
        public Vector3 Position => transform.position;

        /// <summary>position에서 가장 가까운 작업대가 UseRange 안에 있으면 true.</summary>
        public static bool Near(Vector3 position)
        {
            foreach (var bench in Benches)
                if (bench.DistanceTo(position) <= UseRange) return true;
            return false;
        }

        /// <summary>작업대 가장자리에서 position까지의 수평 거리. 높이가 2.5m 넘게 다르면 아주 멀다고 본다.</summary>
        public float DistanceTo(Vector3 position)
        {
            var local = transform.InverseTransformPoint(position);
            if (Mathf.Abs(local.y) >= 2.5f) return float.MaxValue;
            return EdgeGap(local);
        }

        private static float EdgeGap(Vector3 local) =>
            new Vector2(Mathf.Max(0, Mathf.Abs(local.x) - Size.x * .5f), Mathf.Max(0, Mathf.Abs(local.z) - Size.z * .5f)).magnitude;

        /// <summary>
        /// at 근처 바닥에 작업대를 놓을 수 있는지. 바닥에 붙인 자리를 floor로 돌려주고, 안 되면 그 까닭을 reason에.
        /// 경사가 심하거나, 다른 물체·사람과 겹치거나, 사람 발 높이와 많이 다르면 안 됩니다.
        /// </summary>
        public static bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason)
        {
            floor = at;
            reason = null;
            int mask = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);
            // 1.5m 위에서 쏜다: 집 안에서 놓을 때 3m 위 지붕에 먼저 걸리지 않게(12-10).
            if (!Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var hit, 4.5f, mask, QueryTriggerInteraction.Ignore))
            {
                reason = "놓을 바닥이 없어요";
                return false;
            }
            floor = hit.point;
            if (hit.normal.y < .85f)
            {
                reason = "평평한 곳에 놓아야 해요";
                return false;
            }
            if (Mathf.Abs(floor.y - person.position.y) > .6f)
            {
                reason = "서 있는 곳과 높이가 비슷한 곳에 놓아야 해요";
                return false;
            }
            var local = Quaternion.Inverse(rotation) * (person.position - floor);
            if (EdgeGap(local) < PersonGap)
            {
                reason = "몸과 겹치지 않게 조금 떨어진 곳에 놓아야 해요";
                return false;
            }
            // 바닥(지면)을 뺀 다른 물체와 겹치는지. 바닥에서 조금 띄워 검사한다.
            var center = floor + Vector3.up * (Size.y * .5f + .08f);
            var half = Size * .5f - new Vector3(.02f, .06f, .02f);
            foreach (var c in Physics.OverlapBox(center, half, rotation, mask & ~(1 << WorldLayers.Ground), QueryTriggerInteraction.Ignore))
                if (!c.transform.IsChildOf(person) && (c.attachedRigidbody == null || c.attachedRigidbody.isKinematic))
                {
                    reason = "다른 물체와 겹쳐요";
                    return false;
                }
            return true;
        }

        public static Workbench Build(Vector3 position, Quaternion rotation)
        {
            var root = new GameObject("Workbench");
            root.transform.SetPositionAndRotation(position, rotation);
            var box = root.AddComponent<BoxCollider>();
            box.size = Size;
            box.center = Vector3.up * Size.y * .5f;
            BuildVisual(root.transform);
            var bench = root.AddComponent<Workbench>();
            bench._renderers = root.GetComponentsInChildren<Renderer>();
            return bench;
        }

        /// <summary>충돌체 없는 반투명 미리보기. 색은 SetGhostColor로 바꿉니다.</summary>
        public static GameObject BuildGhost()
        {
            var root = new GameObject("WorkbenchPreview");
            BuildVisual(root.transform);
            Material ghost = null;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            {
                if (ghost == null) ghost = MakeTransparent(renderer.sharedMaterial);
                WorldPropModels.SetPreviewMaterial(renderer, ghost);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return root;
        }

        public static void SetGhostColor(GameObject ghost, Color color)
        {
            var renderer = ghost.GetComponentInChildren<Renderer>();
            if (renderer == null) return;
            var material = renderer.sharedMaterial;
            if (material.HasProperty(BaseColorId)) material.SetColor(BaseColorId, color);
            if (material.HasProperty(ColorId)) material.SetColor(ColorId, color);
        }

        // 기본 도형의 URP Lit 재질을 복사해 반투명으로 바꾼다(셰이더를 이름으로 찾지 않아 빌드에서도 같은 셰이더를 쓴다).
        internal static Material MakeTransparent(Material source)
        {
            var material = new Material(source);
            material.SetFloat("_Surface", 1);
            material.SetFloat("_Blend", 0);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return material;
        }

        private static void BuildVisual(Transform root)
        {
            if (WorldPropModels.Create("workbench", root) != null) return;
            Part(root, new Vector3(0, Size.y - TopThickness * .5f, 0), new Vector3(Size.x, TopThickness, Size.z), Wood);
            float legX = Size.x * .5f - .08f, legZ = Size.z * .5f - .08f, legH = Size.y - TopThickness;
            foreach (var sx in new[] { -1, 1 })
                foreach (var sz in new[] { -1, 1 })
                    Part(root, new Vector3(sx * legX, legH * .5f, sz * legZ), new Vector3(.1f, legH, .1f), Wood * .8f);
            // 작업대 위 돌망치·나무토막(작업대임을 알아보게)
            Part(root, new Vector3(-.35f, Size.y + .04f, .1f), new Vector3(.3f, .08f, .12f), new Color(.55f, .55f, .53f));
            Part(root, new Vector3(.3f, Size.y + .06f, -.1f), new Vector3(.4f, .12f, .12f), new Color(.6f, .42f, .25f));
        }

        // 철거 모드에서 커서가 올라가면 붉게 보인다.
        public void SetHighlight(bool highlighted)
        {
            if (_renderers == null) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            foreach (var renderer in _renderers)
            {
                if (!highlighted)
                {
                    renderer.SetPropertyBlock(null);
                    continue;
                }
                var color = Color.Lerp(renderer.sharedMaterial.color, new Color(1, .25f, .2f), .6f);
                _block.SetColor(BaseColorId, color);
                _block.SetColor(ColorId, color);
                renderer.SetPropertyBlock(_block);
            }
        }

        public IReadOnlyList<ResourceCost> Demolish()
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
            return Salvage.Breakdown(Refund);
        }

        internal static void Part(Transform parent, Vector3 localPosition, Vector3 size, Color color)
        {
            var part = RuntimeMaterials.CreatePrimitive(PrimitiveType.Cube);
            Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = size;
            color.a = 1;
            part.GetComponent<Renderer>().material.color = color;
        }
    }
}
