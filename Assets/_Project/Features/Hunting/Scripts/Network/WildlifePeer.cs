using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>방장 PC에서 동물이 함께 보는 다른 참가자 한 명(자리 번호, 발 위치, 기절 여부, 머리·엉덩이 뼈 위치).</summary>
    public struct WildlifePeer
    {
        public int Slot;
        public Vector3 Position;
        public bool Down;
        // 늑대가 깔았을 때 누운 몸 방향(엉덩이 → 머리)을 알려고 쓴다. 모델이 아직 없으면 0.
        public Vector3 Head, Hips;
        // 헤엄치는 중, 뗏목을 모는 중. 상어가 바다에 있는 사람을 쫓을 때 쓴다(12-17).
        public bool Swimming, Rafting;
    }
}
