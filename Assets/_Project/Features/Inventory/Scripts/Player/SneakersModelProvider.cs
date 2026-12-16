using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>대기실처럼 겉모습만 필요한 곳의 모델에도 운동화를 신길 수 있게 Core에 등록한다(CharacterModels).</summary>
    internal static class SneakersModelProvider
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register() => CharacterModels.RegisterShoes(Wear);

        private static GameObject Wear(GameObject model)
        {
            var animator = model.GetComponentInChildren<Animator>();
            return animator != null ? PlayerEquipment.CreateSneakers(animator) : null;
        }
    }
}
