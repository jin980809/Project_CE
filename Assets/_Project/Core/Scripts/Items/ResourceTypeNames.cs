using System.Collections.Generic;
using System.Text;

namespace ProjectCE.Core
{
    /// <summary>재료 이름과 "나무 2, 돌 4" 같은 표시 문자열을 만듭니다.</summary>
    public static class ResourceTypeNames
    {
        public static string Korean(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.Wood: return "나무";
                case ResourceType.Stone: return "돌";
                case ResourceType.Cloth: return "천";
                case ResourceType.Herb: return "풀잎";
                case ResourceType.StoneAxe: return "돌도끼";
                case ResourceType.StonePickaxe: return "돌곡괭이";
                case ResourceType.StoneHammer: return "돌망치";
                case ResourceType.Bandage: return "붕대";
                case ResourceType.Torch: return "횃불";
                case ResourceType.Arrow: return "화살";
                case ResourceType.Bow: return "활";
                case ResourceType.Meat: return "날고기";
                case ResourceType.SmallMeat: return "작은 날고기";
                case ResourceType.Hide: return "가죽";
                case ResourceType.Feather: return "깃털";
                case ResourceType.RoastMeat: return "구운 고기";
                case ResourceType.SmallRoastMeat: return "구운 작은 고기";
                case ResourceType.BurntMeat: return "탄 고기";
                case ResourceType.CampfireKit: return "모닥불 세트";
                case ResourceType.Sword: return "돌칼";
                case ResourceType.Shield: return "나무 방패";
                case ResourceType.Bowl: return "빈 그릇";
                case ResourceType.SeaWater: return "바닷물";
                case ResourceType.PondWater: return "연못 물";
                case ResourceType.BoiledWater: return "끓인 물";
                case ResourceType.PureWater: return "정제수";
                case ResourceType.Salt: return "소금";
                case ResourceType.DistillKit: return "증류 장치";
                case ResourceType.Berry: return "열매";
                case ResourceType.PoisonBerry: return "독 열매";
                case ResourceType.Mushroom: return "버섯";
                case ResourceType.PoisonMushroom: return "독버섯";
                case ResourceType.WorkbenchKit: return "작업대 세트";
                case ResourceType.StorageChestKit: return "보관 상자 세트";
                case ResourceType.TentKit: return "텐트 세트";
                case ResourceType.FencePostKit: return "목책 세트";
                case ResourceType.FencePanelKit: return "울타리 판자 세트";
                default: return type.ToString();
            }
        }

        /// <summary>채집으로 얻는 기본 재료인지(나무·돌·천·풀잎). 왼쪽 위 재료 표시에 씁니다.</summary>
        public static bool IsMaterial(ResourceType type) => type <= ResourceType.Herb;

        /// <summary>한 칸에 하나만 들어가는 도구·장비인지(횃불은 여러 개 쌓임).</summary>
        public static bool IsTool(ResourceType type) =>
            type == ResourceType.StoneAxe || type == ResourceType.StonePickaxe || type == ResourceType.StoneHammer || type == ResourceType.Bow
            || type == ResourceType.Sword || type == ResourceType.Shield || type == ResourceType.DistillKit;

        /// <summary>한 칸에 몇 개까지 쌓이는지. 도구는 1, 횃불·모닥불 세트는 5, 음식은 10, 나머지는 가방 기본값.</summary>
        public static int StackLimit(ResourceType type, int normal)
        {
            if (IsTool(type)) return 1;
            if (type == ResourceType.Torch || Facilities.KindFor(type) != FacilityKind.None) return 5;
            if (Food.IsFood(type)) return 10;
            return normal;
        }

        /// <summary>퀵슬롯(1~5)에 넣어 손에 드는 것. 횃불은 F로 따로 꺼내므로 넣지 않습니다.
        /// 방패는 칸에 넣지 않고, 칼을 들 때 가방에 있으면 왼손에 같이 듭니다(칼+방패 한 칸).</summary>
        public static bool IsHoldable(ResourceType type) =>
            type == ResourceType.StoneAxe || type == ResourceType.StonePickaxe || type == ResourceType.StoneHammer || type == ResourceType.Bow
            || type == ResourceType.Sword;

        public static string Format(IReadOnlyList<ResourceCost> costs)
        {
            if (costs == null || costs.Count == 0) return "재료 없음";
            var builder = new StringBuilder();
            foreach (var cost in costs)
            {
                if (cost.Amount <= 0) continue;
                if (builder.Length > 0) builder.Append(", ");
                builder.Append(Korean(cost.Type)).Append(' ').Append(cost.Amount);
            }
            return builder.Length > 0 ? builder.ToString() : "재료 없음";
        }
    }
}
