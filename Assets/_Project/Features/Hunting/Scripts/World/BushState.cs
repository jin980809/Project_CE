using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>손댄 덤불 하나의 상태(12-21). 저장과 아침 되돌리기가 이것으로 통째로 담고 되살린다. Mirror가 그대로 보낸다.</summary>
    public struct BushState
    {
        /// <summary>덤불 이름(위치를 4배 해 반올림한 값).</summary>
        public Vector3Int Key;
        /// <summary>열매가 다시 열리기까지 남은 시간(초). 0이면 열려 있다.</summary>
        public float BerryLeft;
        /// <summary>가지·풀을 꺾은 횟수. 많이 꺾을수록 작게 보인다.</summary>
        public int Strips;
        /// <summary>다 꺾어서 없어졌다. 다시 자라지 않는다.</summary>
        public bool Cleared;
    }
}
