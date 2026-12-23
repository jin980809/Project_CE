using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 손에 쥔 물건의 자리(주먹 안)와 방향을 Humanoid 손가락 뼈로 매 프레임 구한다(12-08).
    /// 손 뼈의 축은 모델마다 달라서 손 뼈 회전을 그대로 쓰지 않고, 손목·검지·새끼·엄지 뿌리 위치로 틀을 만든다.
    /// 그래서 모델이나 애니메이션이 바뀌어도(채집·건설·횃불·휘두르기) 쥔 물건이 손을 따라간다. 애니메이션은 건드리지 않는다.
    /// 돌려주는 방향: x = 손가락 끝 쪽(도끼날이 향하는 쪽), y = 새끼에서 검지 쪽(손잡이에서 머리 쪽), z = 둘에 수직.
    /// </summary>
    public static class HandGrip
    {
        public static bool TryGet(Animator animator, bool right, out Vector3 grip, out Quaternion rotation)
        {
            grip = default;
            rotation = Quaternion.identity;
            if (animator == null || !animator.isHuman) return false;
            var hand = animator.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            var index = animator.GetBoneTransform(right ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
            var little = animator.GetBoneTransform(right ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
            if (little == null) little = animator.GetBoneTransform(right ? HumanBodyBones.RightRingProximal : HumanBodyBones.LeftRingProximal);
            var thumb = animator.GetBoneTransform(right ? HumanBodyBones.RightThumbProximal : HumanBodyBones.LeftThumbProximal);
            if (hand == null || index == null || little == null) return false;

            var wrist = hand.position;
            var knuckles = (index.position + little.position) * .5f;
            var fingers = knuckles - wrist;
            var across = index.position - little.position;
            if (fingers.sqrMagnitude < 1e-8f || across.sqrMagnitude < 1e-8f) return false;
            float palmLength = fingers.magnitude;
            fingers /= palmLength;
            across = Vector3.ProjectOnPlane(across, fingers);
            if (across.sqrMagnitude < 1e-8f) return false;
            across.Normalize();
            // 손바닥 쪽: 엄지 뿌리가 있는 쪽.
            var palm = Vector3.Cross(fingers, across);
            if (thumb != null && Vector3.Dot(palm, thumb.position - wrist) < 0) palm = -palm;

            grip = knuckles + fingers * (palmLength * .20f) + palm * (palmLength * .29f);
            // right(x) = 손가락 끝, up(y) = 검지 쪽.
            rotation = Quaternion.LookRotation(Vector3.Cross(fingers, across), across);
            return true;
        }

        /// <summary>
        /// 손잡이 원점을 주먹에 맞추고, 손잡이 축을 손가락 마디 방향으로 정렬한다. 날은 평소에는 아래,
        /// 휘두르는 중(swinging)에는 손가락 끝 쪽(휘두르는 쪽)을 본다.
        /// </summary>
        public static bool TryGetHandle(Animator animator, bool right, Vector3 bodyForward, out Vector3 origin, out Quaternion rotation, bool stabilize = false, bool swinging = false)
        {
            if (!TryGet(animator, right, out origin, out rotation)) return false;
            Vector3 handleAxis = rotation * Vector3.up;
            if (stabilize)
            {
                Vector3 forward = Vector3.ProjectOnPlane(bodyForward, Vector3.up).normalized;
                if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
                Vector3 side = Vector3.Cross(Vector3.up, forward);
                var elbow = animator.GetBoneTransform(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
                var wrist = animator.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                float swing = 0f;
                if (elbow != null && wrist != null)
                {
                    Vector3 arm = Vector3.ProjectOnPlane(wrist.position - elbow.position, side);
                    if (arm.sqrMagnitude > 1e-6f)
                        swing = Mathf.Clamp(Vector3.SignedAngle(Vector3.down, arm, -side) * .32f, -18f, 18f);
                }
                handleAxis = Quaternion.AngleAxis(-(35f + swing), side) * forward;
            }
            Vector3 blade = Vector3.ProjectOnPlane(swinging ? rotation * Vector3.right : Vector3.down, handleAxis);
            if (blade.sqrMagnitude < .04f)
                blade = Vector3.ProjectOnPlane(bodyForward, handleAxis);
            if (blade.sqrMagnitude < 1e-6f) blade = rotation * Vector3.right;
            rotation = Quaternion.LookRotation(Vector3.Cross(blade.normalized, handleAxis), handleAxis);
            return true;
        }
    }
}
