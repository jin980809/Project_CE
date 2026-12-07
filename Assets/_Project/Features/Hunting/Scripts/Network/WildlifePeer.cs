using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>방장 PC에서 동물이 함께 보는 다른 참가자 한 명(자리 번호, 발 위치, 기절 여부).</summary>
    public struct WildlifePeer
    {
        public int Slot;
        public Vector3 Position;
        public bool Down;
    }
}
