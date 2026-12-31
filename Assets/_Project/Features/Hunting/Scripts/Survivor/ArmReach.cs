using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>클립이 만든 자세 위에서 한 팔을 굽혀 손목을 원하는 곳에 댄다. 매 프레임 애니메이션 뒤에 불러야 한다(다음 프레임에 클립 자세로 돌아간다).</summary>
    static class ArmReach
    {
        /// <summary>elbow는 팔꿈치가 향할 방향. 팔이 닿지 않으면 그쪽으로 뻗기만 한다.</summary>
        public static void Reach(Animator animator, bool left, Vector3 target, Vector3 elbow)
        {
            var upper = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            var lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            var hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (upper == null || lower == null || hand == null) return;

            var shoulder = upper.position;
            float a = Vector3.Distance(shoulder, lower.position), b = Vector3.Distance(lower.position, hand.position);
            var way = target - shoulder;
            if (a < 1e-4f || b < 1e-4f || way.sqrMagnitude < 1e-6f) return;
            float gap = Mathf.Clamp(way.magnitude, Mathf.Abs(a - b) + .01f, (a + b) * .995f);
            way.Normalize();
            // 세 변의 길이로 팔꿈치 자리를 정한다(코사인 법칙).
            float along = (a * a + gap * gap - b * b) / (2 * gap);
            float off = Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            var bend = shoulder + way * along + Vector3.ProjectOnPlane(elbow, way).normalized * off;
            upper.rotation = Quaternion.FromToRotation(lower.position - shoulder, bend - shoulder) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, shoulder + way * gap - lower.position) * lower.rotation;
        }
    }
}
