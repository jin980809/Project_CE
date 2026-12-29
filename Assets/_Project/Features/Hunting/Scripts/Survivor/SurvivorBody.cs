using System;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 생존자 모델(Resources/Player/Survivor_Male)을 만들고, 그 뼈를 찾는다.
    /// 내 생존자(IslandField)와 다른 사람 아바타(NetworkSurvivor)가 같은 모델·재질을 쓰도록 한곳에 모았다.
    ///
    /// 뼈 찾기: 활·다리·허리띠 코드는 "LeftUpperArm"처럼 휴머노이드 이름으로 뼈를 찾는다.
    /// 새 모델은 Mixamo 이름(mixamorig:LeftArm)이라 이름이 다르므로, 휴머노이드 아바타가 있으면 Animator에서 먼저 찾고
    /// 없을 때만 오브젝트 이름으로 찾는다. 그래서 모델을 바꿔도 휴머노이드 설정만 맞으면 그대로 동작한다.
    /// </summary>
    public static class SurvivorBody
    {
        /// <summary>parent 밑에 생존자 모델을 만들고 재질을 입힌다. 모델이 없으면 null.</summary>
        public static GameObject Create(Transform parent)
        {
            var prefab = Resources.Load<GameObject>(SurvivorMotion.ModelResource);
            if (prefab == null)
            {
                Debug.LogWarning("SurvivorBody: Resources/" + SurvivorMotion.ModelResource + " 모델을 찾지 못했습니다.");
                return null;
            }
            var model = UnityEngine.Object.Instantiate(prefab, parent, false);
            model.name = prefab.name;
            Dress(model);
            return model;
        }

        /// <summary>모델의 모든 렌더러에 생존자 재질을 입힌다(FBX는 재질 없이 가져오므로).</summary>
        public static void Dress(GameObject model)
        {
            var material = Resources.Load<Material>(SurvivorMotion.ModelResource);
            if (material != null)
            {
                var outfit = model.transform.Find(SurvivorOutfit.ObjectName);
                var pack = model.transform.Find(SurvivorPack.ObjectName);
                foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    if (outfit != null && renderer.transform.IsChildOf(outfit)) continue;
                    if (pack != null && renderer.transform.IsChildOf(pack)) continue;
                    var shared = renderer.sharedMaterials;
                    for (int i = 0; i < shared.Length; i++) shared[i] = material;
                    renderer.sharedMaterials = shared.Length > 0 ? shared : new[] { material };
                }
            }
            SurvivorOutfit.Wear(model);
            SurvivorPack.Wear(model);
        }

        /// <summary>
        /// root 밑에서 휴머노이드 이름(HumanBodyBones 이름, 예: "LeftUpperArm")의 뼈를 찾는다. 없으면 null.
        /// </summary>
        public static Transform Bone(Transform root, string name)
        {
            var animator = root.GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman && Enum.TryParse(name, out HumanBodyBones human) && human != HumanBodyBones.LastBone)
            {
                var bone = animator.GetBoneTransform(human);
                if (bone != null) return bone;
            }
            foreach (var t in root.GetComponentsInChildren<Transform>())
                if (t.name == name) return t;
            return null;
        }

        /// <summary>Bone과 같지만, 없으면 어떤 뼈가 없는지 알려 주며 멈춘다.</summary>
        public static Transform RequiredBone(Transform root, string name)
        {
            var bone = Bone(root, name);
            if (bone == null) throw new InvalidOperationException("Missing survivor bone: " + name);
            return bone;
        }
    }
}
