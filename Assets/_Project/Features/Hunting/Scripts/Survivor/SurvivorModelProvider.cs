using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>대기실처럼 겉모습만 필요한 곳에서 생존자 모델을 쓸 수 있게 Core에 등록한다(CharacterModels).</summary>
    internal static class SurvivorModelProvider
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register() => CharacterModels.RegisterBody(Create);

        private static GameObject Create(Transform parent, TravelWear wear)
        {
            var model = SurvivorBody.Create(parent);
            if (model == null) return null;
            var outfit = model.GetComponentInChildren<SurvivorOutfit>();
            if (outfit != null) outfit.Show(wear);
            return model;
        }
    }
}
