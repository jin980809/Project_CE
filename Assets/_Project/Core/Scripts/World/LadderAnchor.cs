using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 사다리를 놓을 자리 하나. 섬 생성이 정해 두거나(LadderAnchors), 사람이 보는 벽에서 바로 찾는다(LadderFitter).
    /// 모든 값은 월드 좌표다.
    /// </summary>
    public struct LadderAnchor
    {
        /// <summary>사다리로 오르는 높이(발에서 걸치는 곳까지, m)의 범위.</summary>
        public const float MinRise = 1.2f, MaxRise = 12f;

        /// <summary>사다리 발(땅 위).</summary>
        public Vector3 Foot;
        /// <summary>사다리 윗부분이 걸치는 가장자리(올라설 면 높이).</summary>
        public Vector3 Top;
        /// <summary>꼭대기에서 올라서는 자리.</summary>
        public Vector3 Landing;
        /// <summary>사람 쪽(벽 반대쪽) 수평 방향.</summary>
        public Vector3 Front;
    }
}
