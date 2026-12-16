using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 사다리를 놓는 방법(Core의 Facilities에 등록). 사다리를 들고 벽 앞에서 좌클릭하면(IslandField.LadderSpot) 놓기 화면(FacilityPlacement)이 이것으로 설치한다.
    // 커서로 자리를 고르지 않는다(IFacilityFixedSpot). 윤곽은 자리 검사가 마지막으로 준 길이·기울기로 만든다.
    // 다른 PC의 설치 중 윤곽은 그 PC가 잰 값을 모르므로 마지막 값(처음엔 기본값)으로 보인다. 다 지은 사다리는 정확한 모양으로 온다.
    sealed class LadderBuilder : IFacilityBuilder, IFacilityBuildTime, IFacilitySpotRotation, IFacilityFixedSpot
    {
        const float DefaultLength = 4f, DefaultLean = 15f;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        float length = DefaultLength, lean = DefaultLean;
        Quaternion facing = Quaternion.identity;
        // 사람이 보고 있는 벽에서 방금 찾은 자리. 섬이 정해 둔 목록(LadderAnchors)에는 없으므로 여기 적어 두고 검사·설치 때 쓴다.
        LadderAnchor? offered;

        public void Offer(LadderAnchor spot) => offered = spot;

        bool Find(Vector3 at, out Vector3 foot, out Quaternion rotation, out float spotLength, out float spotLean, out Vector3 landing) =>
            offered.HasValue && (offered.Value.Foot - at).sqrMagnitude < .01f
                ? FieldLadder.ShapeOf(offered.Value, out foot, out rotation, out spotLength, out spotLean, out landing)
                : FieldLadder.FindSpot(at, out foot, out rotation, out spotLength, out spotLean, out landing);

        public Quaternion SpotRotation => facing;

        public string Name => "사다리";

        public string Guide => "바위·절벽 벽을 바라보거나 절벽 위에서 아래를 보고 [좌클릭]으로 사다리를 놓아요";

        public float BuildSeconds => 4f;

        public GameObject BuildGhost()
        {
            var root = new GameObject("LadderPreview");
            FieldLadder.Shape(root.transform, length, lean, CampfireBuilder.MakeTransparent(FieldLadder.BaseMaterial()), false);
            return root;
        }

        public void SetGhostColor(GameObject ghost, Color color)
        {
            var first = ghost.GetComponentInChildren<Renderer>();
            if (first == null) return;
            var material = first.sharedMaterial;
            // 자리가 바뀌어 길이·기울기가 달라졌으면 같은 재질로 다시 짠다.
            if (!FieldLadder.ShapeMatches(ghost.transform, length, lean))
                FieldLadder.Shape(ghost.transform, length, lean, material, false);
            if (material.HasProperty(BaseColorId)) material.SetColor(BaseColorId, color);
            if (material.HasProperty(ColorId)) material.SetColor(ColorId, color);
        }

        public bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason)
        {
            if (!Find(at, out floor, out var found, out float spotLength, out float spotLean, out _))
            {
                reason = "사다리를 놓을 수 있는 자리가 아니에요";
                return false;
            }
            facing = found;
            length = spotLength;
            lean = spotLean;
            reason = FieldLadder.Occupied(floor) ? "이미 사다리가 있어요" : null;
            return reason == null;
        }

        public void Build(Vector3 position, Quaternion rotation)
        {
            // 놓기 화면이 방금 CheckSpot으로 확인한 자리라 같은 값이 나온다.
            if (Find(position, out var foot, out var found, out float spotLength, out float spotLean, out var landing))
                FieldLadder.Build(foot, found, spotLength, spotLean, landing);
        }
    }
}
