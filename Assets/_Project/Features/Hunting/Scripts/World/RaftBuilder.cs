using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    sealed class RaftBuilder : IFacilityBuilder, IFacilitySurface, IFacilityBuildTime, IFacilityReach
    {
        readonly IslandField field;
        public RaftBuilder(IslandField field) => this.field = field;
        public string Name => "뗏목";
        public float BuildSeconds => 4f;
        public float Reach => 7f;
        public GameObject BuildGhost() => WatercraftGhost.Create("island_raft");
        public void SetGhostColor(GameObject ghost, Color color) => WatercraftGhost.ColorGhost(ghost, color);

        public bool FindSurface(Ray pointer, float turn, Transform person, out Pose pose)
        {
            pose = default;
            var sea = new Plane(Vector3.up, Vector3.zero);
            if (!sea.Raycast(pointer, out float distance) || distance > 300f) return false;
            var at = pointer.GetPoint(distance);
            var away = Vector3.ProjectOnPlane(at - person.position, Vector3.up);
            var rotation = (away.sqrMagnitude > .01f ? Quaternion.LookRotation(away) : person.rotation) * Quaternion.Euler(0f, turn, 0f);
            if (!field.CheckRaftWater(at, rotation, null, out _) && field.TryRaftShore(at, out var shore, out var towardWater))
                at = shore + towardWater * 2.4f;
            pose = new Pose(at, rotation);
            return true;
        }

        public bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason)
        {
            bool valid = field.CheckRaftWater(at, rotation, null, out floor);
            reason = valid ? null : "뗏목 전체가 뜰 만큼 넓고 깊은 물을 골라 주세요";
            return valid;
        }

        public void Build(Vector3 position, Quaternion rotation) => FieldRaft.Build(position, rotation);
    }
}
