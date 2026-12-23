using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>선착장에서 한 사람이 선 자리와 하는 동작. 선착장은 모든 PC에서 같은 자리에 열리므로 월드 좌표를 그대로 쓴다.</summary>
    public readonly struct DockPose
    {
        public readonly Vector3 Position;
        public readonly float Yaw;

        /// <summary>동작 번호와 공중에 떴는지. 뜻은 선착장(DockAvatar)만 안다.</summary>
        public readonly byte Motion;

        public DockPose(Vector3 position, float yaw, byte motion)
        {
            Position = position;
            Yaw = yaw;
            Motion = motion;
        }
    }
}
