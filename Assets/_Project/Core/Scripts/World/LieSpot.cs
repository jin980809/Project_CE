using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 생존자가 E로 들어가 누울 수 있는 곳(텐트·침대). 섬 생성(WorldGen)이 시작 캠프 텐트에 붙이고, 생존자(Hunting)가 찾아서 씁니다.
    /// 두 기능이 서로를 직접 참조하지 않도록 Core에 둡니다. 건설한 텐트에도 이 컴포넌트를 붙이면 같은 방식으로 눕습니다.
    /// 누울 자리와 방향은 같은 오브젝트의 BoxCollider(없으면 렌더러 범위)에서 정합니다: 가운데에 긴 축을 따라 눕습니다.
    /// </summary>
    public sealed class LieSpot : MonoBehaviour
    {
        [Tooltip("이 거리(m) 안(텐트 가장자리에서)에서 E로 들어가 눕는다.")]
        [SerializeField, Min(.3f)] private float _reach = 1.6f;

        /// <summary>이 거리(m) 안(텐트 가장자리에서)에서 E로 들어가 눕는다.</summary>
        public float Reach => _reach;

        /// <summary>안에 누워 있는 사람이 있으면 true(한 텐트에 한 명).</summary>
        public bool Occupied { get; set; }
    }
}
