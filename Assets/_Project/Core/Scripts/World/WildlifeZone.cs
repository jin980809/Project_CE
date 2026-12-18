using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>멧돼지·늑대 서식지나 사냥감 풀밭 하나. 가운데(월드 좌표, 지면)와 반지름(m).</summary>
    public struct WildlifeZone
    {
        public WildlifeZoneKind Kind;
        public Vector3 Center;
        public float Radius;
        /// <summary>무리가 나와 머무는 자리. 늑대는 굴 입구 앞, 멧돼지는 진흙탕.</summary>
        public Vector3 Gather;
    }
}
