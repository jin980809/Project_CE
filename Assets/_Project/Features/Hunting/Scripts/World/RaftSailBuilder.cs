using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    sealed class RaftSailBuilder : IFacilityBuilder, IFacilitySurface, IFacilityBuildTime, IFacilityReach
    {
        public string Name => "뗏목 돛";
        public float BuildSeconds => 3f;
        public float Reach => 5f;
        public GameObject BuildGhost() => WatercraftGhost.Create(FieldRaft.SailModel);
        public void SetGhostColor(GameObject ghost, Color color) => WatercraftGhost.ColorGhost(ghost, color);

        public bool FindSurface(Ray pointer, float turn, Transform person, out Pose pose)
        {
            pose = default;
            if (!Physics.Raycast(pointer, out var hit, 300f, 1 << WorldLayers.Obstacle, QueryTriggerInteraction.Ignore))
                return false;
            var raft = hit.collider.GetComponentInParent<FieldRaft>();
            if (raft == null) return false;
            pose = new Pose(raft.MastPosition, raft.SailRotation);
            return true;
        }

        public bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason)
        {
            floor = at;
            var raft = AtMast(at);
            if (raft == null) reason = "뗏목 중앙을 골라 주세요";
            else if (raft.HasSail || raft.SailPending) reason = "이 뗏목에는 이미 돛이 있거나 설치 중이에요";
            else if (raft.Occupied) reason = "뗏목을 멈추고 조종석에서 내려 주세요";
            else if (WorldPropModels.Load(FieldRaft.SailModel) == null) reason = "돛 모델을 찾을 수 없어요";
            else
            {
                floor = raft.MastPosition;
                reason = null;
                return true;
            }
            return false;
        }

        public void Build(Vector3 position, Quaternion rotation) => AtMast(position)?.InstallSail();

        static FieldRaft AtMast(Vector3 position)
        {
            foreach (var raft in FieldRaft.All)
                if ((raft.MastPosition - position).sqrMagnitude < .04f) return raft;
            return null;
        }
    }
}
