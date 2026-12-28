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
        // 그 사람 화면(카메라 자리·방향, 화면 절반의 가로·세로 탄젠트). 눈앞에서 동물을 만들거나 치우지 않으려고 쓴다(12-28). Span이 0이면 아직 모른다.
        public Vector3 Eye;
        public Quaternion Look;
        public Vector2 Span;

        // 이보다 먼 동물은 그 사람 눈에 띄지 않는 것으로 본다(m). 화면 가장자리는 받은 방향이 조금 늦는 만큼 넉넉히 잡는다.
        const float SightFar = 200f, EdgeRoom = 1.3f;

        /// <summary>point가 이 사람 화면 안쪽인지(나무 등에 가린 것은 따지지 않음, 방장 화면과 같다).</summary>
        public bool Sees(Vector3 point)
        {
            if (Span.x <= 0f || Span.y <= 0f) return false;
            var to = point - Eye;
            if (to.sqrMagnitude > SightFar * SightFar) return false;
            var at = Quaternion.Inverse(Look) * to;
            return at.z > 0f && Mathf.Abs(at.x) < at.z * Span.x * EdgeRoom && Mathf.Abs(at.y) < at.z * Span.y * EdgeRoom;
        }
    }
}
