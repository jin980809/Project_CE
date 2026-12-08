using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ProjectCE.Editor
{
    /// <summary>
    /// UE5 Manny 뼈대(root/pelvis/spine_01…)로 휴머노이드 아바타를 만든다.
    /// 원본 팩에는 Generic 아바타만 있어서 근육 값으로 바꿀 수 없기 때문이다.
    /// </summary>
    public static class MannyHumanoidAvatar
    {
        private static readonly Dictionary<HumanBodyBones, string> BoneMap = CreateBoneMap();

        /// <summary>
        /// rig의 뼈를 T자 자세로 맞추고 휴머노이드 아바타를 만든다. 실패하면 null.
        /// rig는 씬에 꺼내 둔 복사본이어야 한다(자세를 바꾸므로 프리팹 원본을 넘기지 않는다).
        /// </summary>
        public static Avatar Build(GameObject rig)
        {
            var bones = new Dictionary<HumanBodyBones, Transform>();
            Transform[] all = rig.GetComponentsInChildren<Transform>(true);
            foreach (KeyValuePair<HumanBodyBones, string> pair in BoneMap)
            {
                Transform t = all.FirstOrDefault(x => x.name == pair.Value);
                if (t != null)
                {
                    bones[pair.Key] = t;
                }
                else if (IsRequired(pair.Key))
                {
                    Debug.LogError($"[휴머노이드 변환] 필수 뼈 '{pair.Value}'를 리그에서 찾지 못했습니다. UE5 Manny 리그 프리팹이 맞는지 확인하세요.");
                    return null;
                }
            }

            // Manny 기본 자세는 팔을 내린 A자 자세라 T자로 편 뒤 아바타를 만든다.
            HumanoidTPose.Enforce(bones);

            var human = bones.Select(pair => new HumanBone
            {
                boneName = pair.Value.name,
                humanName = HumanTrait.BoneName[(int)pair.Key],
                limit = new HumanLimit { useDefaultValues = true },
            }).ToArray();

            var skeleton = all.Select(t => new SkeletonBone
            {
                name = t.name,
                position = t.localPosition,
                rotation = t.localRotation,
                scale = t.localScale,
            }).ToArray();

            var description = new HumanDescription
            {
                human = human,
                skeleton = skeleton,
                upperArmTwist = 0.5f,
                lowerArmTwist = 0.5f,
                upperLegTwist = 0.5f,
                lowerLegTwist = 0.5f,
                armStretch = 0.05f,
                legStretch = 0.05f,
                feetSpacing = 0f,
                hasTranslationDoF = false,
            };

            Avatar avatar = AvatarBuilder.BuildHumanAvatar(rig, description);
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
            {
                Debug.LogError("[휴머노이드 변환] 휴머노이드 아바타를 만들지 못했습니다. Console의 Avatar 오류를 확인하세요.");
                return null;
            }

            avatar.name = "Manny_Humanoid";
            return avatar;
        }

        private static bool IsRequired(HumanBodyBones bone)
        {
            switch (bone)
            {
                case HumanBodyBones.Hips:
                case HumanBodyBones.Spine:
                case HumanBodyBones.Head:
                case HumanBodyBones.LeftUpperLeg:
                case HumanBodyBones.LeftLowerLeg:
                case HumanBodyBones.LeftFoot:
                case HumanBodyBones.RightUpperLeg:
                case HumanBodyBones.RightLowerLeg:
                case HumanBodyBones.RightFoot:
                case HumanBodyBones.LeftUpperArm:
                case HumanBodyBones.LeftLowerArm:
                case HumanBodyBones.LeftHand:
                case HumanBodyBones.RightUpperArm:
                case HumanBodyBones.RightLowerArm:
                case HumanBodyBones.RightHand:
                    return true;
                default:
                    return false;
            }
        }

        private static Dictionary<HumanBodyBones, string> CreateBoneMap()
        {
            var map = new Dictionary<HumanBodyBones, string>
            {
                { HumanBodyBones.Hips, "pelvis" },
                { HumanBodyBones.Spine, "spine_01" },
                { HumanBodyBones.Chest, "spine_03" },
                { HumanBodyBones.UpperChest, "spine_05" },
                { HumanBodyBones.Neck, "neck_01" },
                { HumanBodyBones.Head, "head" },
            };

            AddSide(map, "Left", "_l");
            AddSide(map, "Right", "_r");
            return map;
        }

        private static void AddSide(Dictionary<HumanBodyBones, string> map, string side, string suffix)
        {
            void Add(string humanBone, string mannyBone)
            {
                map.Add((HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), side + humanBone), mannyBone + suffix);
            }

            Add("Shoulder", "clavicle");
            Add("UpperArm", "upperarm");
            Add("LowerArm", "lowerarm");
            Add("Hand", "hand");
            Add("UpperLeg", "thigh");
            Add("LowerLeg", "calf");
            Add("Foot", "foot");
            Add("Toes", "ball");

            // Unity는 엄지 첫 마디를 Proximal로 보지만 Manny는 엄지에 metacarpal이 없어 thumb_01부터 쓴다.
            string[] unityFingers = { "Thumb", "Index", "Middle", "Ring", "Little" };
            string[] mannyFingers = { "thumb", "index", "middle", "ring", "pinky" };
            string[] segments = { "Proximal", "Intermediate", "Distal" };
            for (int f = 0; f < unityFingers.Length; f++)
            {
                for (int s = 0; s < segments.Length; s++)
                {
                    Add(unityFingers[f] + segments[s], $"{mannyFingers[f]}_0{s + 1}");
                }
            }
        }
    }
}
