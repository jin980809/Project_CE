using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 화물 잔해 뒤지기: 잔해마다 한 번, 줄 1~2개가 나오고 낮은 확률로 붕대나 옷이 하나 더 나온다.
    /// 저장·멀티는 줍는 채집물과 같은 <see cref="ResourceNode"/>를 그대로 쓰고, 뒤진 뒤에도 잔해는 그 자리에 남는다.
    /// 나오는 것은 잔해마다 정해져 있어 저장을 다시 불러와 뒤져도 바뀌지 않는다.
    /// </summary>
    internal static class WreckageSearching
    {
        /// <summary>줄 말고 하나 더 나올 확률(%).</summary>
        private const int BandagePercent = 12, ClothesPercent = 8;

        private static readonly ResourceType[] Clothes = { ResourceType.IslandFedora, ResourceType.HawaiianShirt, ResourceType.CottonShorts };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register() => SearchableWreckage.Prepare = Prepare;

        private static bool Prepare(GameObject wreckage, ulong loot)
        {
            if (wreckage.GetComponent<ResourceNode>() != null) return false;
            int rope = 1 + (int)(loot % 2), roll = (int)(loot / 2 % 100);
            ResourceType? extra = null;
            if (roll < BandagePercent) extra = ResourceType.Bandage;
            else if (roll < BandagePercent + ClothesPercent) extra = Clothes[(int)(loot / 200 % (ulong)Clothes.Length)];
            ResourceNode.AddSearchable(wreckage, ResourceType.Rope, rope, extra);
            return true;
        }
    }
}
