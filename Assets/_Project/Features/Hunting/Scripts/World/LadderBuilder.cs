using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 사다리를 놓는 방법(Core의 Facilities에 등록). 가방 창에서 사다리를 고르면 놓기 화면(FacilityPlacement)이 이것을 찾아 쓴다.
    // 자리 검사(FieldLadder.FindSpot)가 섬 사다리 자리에 붙이거나 커서 근처 벽을 찾아 높이를 재므로, 미리보기도 마지막으로 잰 길이·기울기로 늘었다 줄었다 기운다.
    // 방향도 찾은 벽에 맞춰 이쪽이 정한다(IFacilitySpotRotation). 놓기 화면은 그 방향으로 미리보기·설치한다.
    // 다른 PC의 설치 중 윤곽은 그 PC가 잰 값을 모르므로 마지막 값(처음엔 기본값)으로 보인다. 다 지은 사다리는 정확한 모양으로 온다.
    sealed class LadderBuilder : IFacilityBuilder, IFacilityBuildTime, IFacilitySpotRotation
    {
        const float DefaultLength = 4f, DefaultLean = 15f;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        float length = DefaultLength, lean = DefaultLean;
        Quaternion facing = Quaternion.identity;

        public Quaternion SpotRotation => facing;

        public string Name => "사다리";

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
            // 자리 검사가 길이·기울기를 새로 쟀으면 같은 재질로 다시 짠다.
            if (!FieldLadder.ShapeMatches(ghost.transform, length, lean))
                FieldLadder.Shape(ghost.transform, length, lean, material, false);
            if (material.HasProperty(BaseColorId)) material.SetColor(BaseColorId, color);
            if (material.HasProperty(ColorId)) material.SetColor(ColorId, color);
        }

        public bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason)
        {
            if (!FieldLadder.FindSpot(at, rotation, out floor, out var found, out float measuredLength, out float measuredLean, out _, out reason)) return false;
            facing = found;
            length = measuredLength;
            lean = measuredLean;
            foreach (var ladder in FieldLadder.All)
            {
                if (ladder == null) continue;
                var gap = ladder.Foot - floor;
                gap.y = 0;
                if (gap.sqrMagnitude < .8f * .8f && Mathf.Abs(ladder.Foot.y - floor.y) < 1.5f)
                {
                    reason = "이미 사다리가 있어요";
                    return false;
                }
            }
            return true;
        }

        public void Build(Vector3 position, Quaternion rotation)
        {
            // 놓기 화면이 방금 CheckSpot으로 확인한 자리(발)·방향이라 다시 재면 같은 값이 나온다.
            if (FieldLadder.FindSpot(position, rotation, out var foot, out var found, out float measuredLength, out float measuredLean, out var landing, out _))
                FieldLadder.Build(foot, found, measuredLength, measuredLean, landing);
            else
                FieldLadder.Build(position, rotation, length, lean, position + rotation * Tilt() * Vector3.up * length - rotation * Vector3.forward * .7f);
        }

        Quaternion Tilt() => Quaternion.AngleAxis(-lean, Vector3.right);
    }
}
