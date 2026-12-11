using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>멧돼지·늑대 서식지 하나. 가운데(월드 좌표, 지면)와 반지름(m).</summary>
    public struct WildlifeZone
    {
        public WildlifeZoneKind Kind;
        public Vector3 Center;
        public float Radius;
    }
}
