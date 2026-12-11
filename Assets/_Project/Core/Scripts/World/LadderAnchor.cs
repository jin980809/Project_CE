using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 섬 생성이 정해 둔 사다리 자리 하나(큰 나무 발판, 절벽 고원). 사다리를 놓을 때 커서가 근처면 이 자리에 붙는다.
    /// 모든 값은 월드 좌표다.
    /// </summary>
    public struct LadderAnchor
    {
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
