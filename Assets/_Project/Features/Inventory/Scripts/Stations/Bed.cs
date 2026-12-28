using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 풀 침대(시설, 12-23 사용자 요청). 통나무 틀에 풀을 두툼하게 깔았다. 침대 세트를 들고 쉼터 안(땅이나 통나무 바닥 위)에 놓으면 세워진다.
    /// 가까이서 E로 누우면 피로가 빠르게 풀리고, 밤에 (멀티면 모두) 누우면 아침이 된다(LieSpot, IslandField.Bed, NightSleep).
    /// 머리맡은 -z라서 벽에 붙여 놓으면 머리가 벽 쪽이다. 철거하면 만들 때 든 재료를 돌려받는다.
    /// 모델: Tools/Blender/grass_bed.py.
    /// </summary>
    public sealed class Bed : MonoBehaviour, IDemolishable
    {
        public static readonly Vector3 Size = new Vector3(1.1f, .9f, 2.1f);
        // 몸이 놓이는 높이. 풀 윗면(.42m)보다 조금 낮아 몸이 풀에 살짝 묻힌다.
        private const float LieHeight = .37f;
        private const float PersonGap = .3f;
        // 네 귀퉁이 바닥 높이가 이만큼 넘게 다르면 다리가 뜨거나 묻힌다.
        private const float MaxTilt = .22f;
        private static readonly ResourceCost[] Refund = { new ResourceCost(ResourceType.BedKit, 1) };
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly List<Bed> Placed = new List<Bed>();

        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;

        /// <summary>섬에 놓인 침대 전부(동기화·저장).</summary>
        public static IReadOnlyList<Bed> All => Placed;

        /// <summary>동기화 번호(모든 PC에서 같음). 0 = 아직 없음.</summary>
        public long NetId { get; set; }

        public LieSpot Spot { get; private set; }

        public string DisplayName => "풀 침대";
        public Vector3 Position => transform.position;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => Placed.Clear();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterBuilder() => Facilities.Register(FacilityKind.Bed, new Builder());

        private void OnEnable() => Placed.Add(this);
        private void OnDisable() => Placed.Remove(this);

        /// <summary>다른 PC가 철거했거나 저장본으로 맞출 때: 아무것도 돌려주지 않고 없앤다.</summary>
        public void RemoveSilently()
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private sealed class Builder : IFacilityBuilder
        {
            public string Name => "풀 침대";
            public GameObject BuildGhost() => Bed.BuildGhost();
            public void SetGhostColor(GameObject ghost, Color color) => Workbench.SetGhostColor(ghost, color);
            public bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason) =>
                Bed.CheckSpot(at, rotation, person, out floor, out reason);
            public void Build(Vector3 position, Quaternion rotation) => Bed.Build(position, rotation);
        }

        public float DistanceTo(Vector3 position)
        {
            var local = transform.InverseTransformPoint(position);
            return Mathf.Abs(local.y) >= 2.5f ? float.MaxValue : EdgeGap(local);
        }

        private static float EdgeGap(Vector3 local) =>
            new Vector2(Mathf.Max(0, Mathf.Abs(local.x) - Size.x * .5f), Mathf.Max(0, Mathf.Abs(local.z) - Size.z * .5f)).magnitude;

        /// <summary>at 근처 바닥에 놓을 수 있는지(증류기와 같은 규칙에, 길이가 2m라 네 귀퉁이 높이도 본다).</summary>
        public static bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason)
        {
            floor = at;
            reason = null;
            int mask = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);
            // 1.5m 위에서 쏜다: 집 안에서 놓을 때 지붕에 먼저 걸리지 않게(작업대와 같음).
            if (!Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var hit, 4.5f, mask, QueryTriggerInteraction.Ignore))
            {
                reason = "놓을 바닥이 없어요";
                return false;
            }
            floor = hit.point;
            if (hit.normal.y < .85f || !Level(floor, rotation, mask))
            {
                reason = "평평한 곳에 놓아야 해요";
                return false;
            }
            if (Mathf.Abs(floor.y - person.position.y) > .6f)
            {
                reason = "서 있는 곳과 높이가 비슷한 곳에 놓아야 해요";
                return false;
            }
            if (EdgeGap(Quaternion.Inverse(rotation) * (person.position - floor)) < PersonGap)
            {
                reason = "몸과 겹치지 않게 조금 떨어진 곳에 놓아야 해요";
                return false;
            }
            if (!Shelter.Inside(floor))
            {
                reason = "쉼터 안에 놓아야 해요 (지붕과 벽 3면)";
                return false;
            }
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

        private static bool Level(Vector3 floor, Quaternion rotation, int mask)
        {
            for (int i = 0; i < 4; i++)
            {
                var corner = floor + rotation * new Vector3(((i & 1) * 2 - 1) * (Size.x * .5f - .08f), 0f, ((i & 2) - 1) * (Size.z * .5f - .08f));
                if (!Physics.Raycast(corner + Vector3.up * .8f, Vector3.down, out var hit, .8f + MaxTilt, mask, QueryTriggerInteraction.Ignore)) return false;
                // 벽·가구 위에 걸친 것은 "겹쳐요"로 알려 주도록 땅보다 낮은 쪽과 완만히 솟은 땅만 여기서 거른다.
                if (hit.collider.gameObject.layer == WorldLayers.Ground && hit.point.y - floor.y > MaxTilt) return false;
            }
            return true;
        }

        public static Bed Build(Vector3 position, Quaternion rotation)
        {
            var root = new GameObject("Bed");
            root.transform.SetPositionAndRotation(position, rotation);
            var mattress = root.AddComponent<BoxCollider>();
            mattress.size = new Vector3(1.06f, LieHeight, 2.04f);
            mattress.center = Vector3.up * (LieHeight * .5f);
            var headboard = root.AddComponent<BoxCollider>();
            headboard.size = new Vector3(1.06f, .88f, .14f);
            headboard.center = new Vector3(0f, .44f, -.955f);
            BuildVisual(root.transform);
            var bed = root.AddComponent<Bed>();
            bed._renderers = root.GetComponentsInChildren<Renderer>();
            bed.Spot = root.AddComponent<LieSpot>();
            // 눕는 동작은 몸 왼쪽으로 머리가 간다. 몸이 침대 왼쪽(-x)을 보면 머리가 머리맡(-z), 발이 발치(+z)로 간다.
            bed.Spot.Setup(new Vector3(.05f, LieHeight, .07f), Vector3.left);
            return bed;
        }

        public static GameObject BuildGhost()
        {
            var root = new GameObject("BedPreview");
            BuildVisual(root.transform);
            Material ghost = null;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            {
                if (ghost == null) ghost = Workbench.MakeTransparent(renderer.sharedMaterial);
                WorldPropModels.SetPreviewMaterial(renderer, ghost);
            }
            return root;
        }

        private static void BuildVisual(Transform root)
        {
            if (WorldPropModels.Create("grass_bed", root) != null) return;
            // 모델을 못 읽었을 때의 임시 모양.
            Workbench.Part(root, new Vector3(0f, .15f, 0f), new Vector3(1.06f, .2f, 2.04f), new Color(.36f, .2f, .1f));
            Workbench.Part(root, new Vector3(0f, .32f, 0f), new Vector3(.96f, .16f, 1.9f), new Color(.45f, .5f, .2f));
            Workbench.Part(root, new Vector3(0f, .44f, -.955f), new Vector3(1.06f, .88f, .1f), new Color(.36f, .2f, .1f));
        }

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

        /// <summary>철거: 침대를 만들 때 든 재료를 돌려준다. 누워 있던 사람은 침대가 없어진 것을 보고 일어난다.</summary>
        public IReadOnlyList<ResourceCost> Demolish()
        {
            RemoveSilently();
            return Salvage.Breakdown(Refund);
        }
    }
}
