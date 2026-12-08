using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Editor
{
    /// <summary>
    /// 뼈대를 T자 자세로 편다. 휴머노이드는 아바타를 만들 때의 자세를 T자 자세로 보고 근육 0을 정하므로,
    /// A자 자세(팔 내림) 모델을 그대로 쓰면 다른 모델의 클립을 재생할 때 팔이 45°쯤 어긋난다.
    /// Manny 리그 변환과 Tripo(Mixamo) 모델 임포트 양쪽에서 쓴다.
    /// </summary>
    public static class HumanoidTPose
    {
        /// <summary>
        /// 골반을 수평으로, 척추·목은 위로, 팔은 옆으로, 다리는 아래로 편다. 부모 뼈부터 돌려야 자식 위치가 따라온다.
        /// 위 방향은 월드 +Y로 본다(두 호출부 모두 캐릭터를 +Y로 세운 뒤 부른다). 기준 자세의 기울기·골반 틀어짐이
        /// 남아 있으면 그 자세가 '똑바로 선 자세'가 되어 다른 클립이 모두 반대로 기울어 보인다.
        /// </summary>
        public static void Enforce(IReadOnlyDictionary<HumanBodyBones, Transform> bones)
        {
            Vector3 up = Vector3.up;

            // 골반: 좌우 축을 수평으로 맞춘 뒤 척추가 위를 보게 세운다.
            Transform hips = bones[HumanBodyBones.Hips];
            Vector3 lateral = bones[HumanBodyBones.LeftUpperLeg].position - bones[HumanBodyBones.RightUpperLeg].position;
            Vector3 level = Vector3.ProjectOnPlane(lateral, up);
            if (level.sqrMagnitude > 1e-8f)
            {
                hips.rotation = Quaternion.FromToRotation(lateral, level) * hips.rotation;
            }

            Align(bones, HumanBodyBones.Hips, HumanBodyBones.Spine, up);
            Vector3 left = Vector3.ProjectOnPlane(bones[HumanBodyBones.LeftUpperLeg].position - bones[HumanBodyBones.RightUpperLeg].position, up).normalized;

            // 척추·목: 아바타에 매핑된 다음 뼈를 향하게 세운다(없는 단계는 건너뛴다).
            HumanBodyBones[] chain = { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head };
            for (int i = 0; i < chain.Length - 1; i++)
            {
                for (int j = i + 1; j < chain.Length; j++)
                {
                    if (bones.ContainsKey(chain[j]))
                    {
                        Align(bones, chain[i], chain[j], up);
                        break;
                    }
                }
            }

            Align(bones, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, -up);
            Align(bones, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, -up);
            Align(bones, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, -up);
            Align(bones, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, -up);

            Align(bones, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, left);
            Align(bones, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, left);
            Align(bones, HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal, left);
            Align(bones, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, -left);
            Align(bones, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, -left);
            Align(bones, HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal, -left);
        }

        private static void Align(IReadOnlyDictionary<HumanBodyBones, Transform> bones, HumanBodyBones bone, HumanBodyBones child, Vector3 direction)
        {
            if (!bones.TryGetValue(bone, out Transform b) || !bones.TryGetValue(child, out Transform c))
            {
                return;
            }

            Vector3 current = c.position - b.position;
            if (current.sqrMagnitude < 1e-8f)
            {
                return;
            }

            b.rotation = Quaternion.FromToRotation(current, direction) * b.rotation;
        }
    }
}
