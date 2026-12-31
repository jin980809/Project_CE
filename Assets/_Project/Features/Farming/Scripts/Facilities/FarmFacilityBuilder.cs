using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEngine;

namespace ProjectCE.Features.Farming
{
    /// <summary>먹이통을 커서로 자리를 골라 놓게 한다(FacilityPlacement).</summary>
    internal sealed class FarmFacilityBuilder : IFacilityBuilder
    {
        private const float PersonGap = .3f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register() => Core.Facilities.Register(FacilityKind.Trough, new FarmFacilityBuilder());

        public string Name => "먹이통";

        public GameObject BuildGhost()
        {
            var root = new GameObject(Name + " Preview");
            FarmModels.Trough(root.transform);
            var renderer = root.GetComponentInChildren<Renderer>();
            var ghost = Workbench.MakeTransparent(renderer.sharedMaterial);
            // 색이 여럿이라 칸마다 같은 반투명 재질을 넣는다.
            var materials = new Material[renderer.sharedMaterials.Length];
            for (int i = 0; i < materials.Length; i++) materials[i] = ghost;
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return root;
        }

        public void SetGhostColor(GameObject ghost, Color color) => Workbench.SetGhostColor(ghost, color);

        public bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason)
        {
            floor = at;
            int mask = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);
            var size = FarmModels.TroughSize;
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
            if (Mathf.Abs(floor.y - person.position.y) > .8f)
            {
                reason = "서 있는 곳과 높이가 비슷한 곳에 놓아야 해요";
                return false;
            }
            if (FarmFacility.EdgeGap(Quaternion.Inverse(rotation) * (person.position - floor), size) < PersonGap)
            {
                reason = "몸과 겹치지 않게 조금 떨어진 곳에 놓아야 해요";
                return false;
            }
            foreach (var c in Physics.OverlapBox(floor + Vector3.up * (size.y * .5f + .12f), size * .5f - Vector3.one * .04f, rotation,
                mask & ~(1 << WorldLayers.Ground), QueryTriggerInteraction.Ignore))
                if (!c.transform.IsChildOf(person) && (c.attachedRigidbody == null || c.attachedRigidbody.isKinematic))
                {
                    reason = "다른 물체와 겹쳐요";
                    return false;
                }
            reason = FarmField.PlacingProblem(floor);
            return reason == null;
        }

        // 놓기 화면이 이미 가방에서 하나를 뺐다.
        public void Build(Vector3 position, Quaternion rotation) => FarmField.Ask(new FarmRequest
        {
            Op = FarmOp.PlaceTrough, Item = ResourceType.TroughKit, Position = position, Yaw = rotation.eulerAngles.y,
        }, FarmHands.Mine, true);
    }
}
