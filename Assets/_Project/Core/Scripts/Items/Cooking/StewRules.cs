using System;
using System.Collections.Generic;

namespace ProjectCE.Core
{
    /// <summary>
    /// 모닥불 냄비·프라이팬 요리의 규칙(GDD 5-2 냄비 요리). 넣은 재료로 이름과 회복량을 셈한다.
    /// 한 그릇 = (재료를 구웠을 때의 값 + 물의 수분) × (1 + 보너스) ÷ 그릇 수. 대표 요리(SignatureDishes)는 보너스와 HP가 더 크다(12-29 사용자).
    /// </summary>
    public static class StewRules
    {
        /// <summary>냄비를 건 모닥불을 회수할 때 돌려받는 돌(만들 때는 5, recipes.json).</summary>
        public const int StoneRefund = 2;
        // 냄비가 끓는 시간과 프라이팬이 굽는 시간(초). 프라이팬은 물을 데우지 않아 빠르다.
        private const float PotSeconds = 60f, PanSeconds = 40f;
        // 한 그릇에 차는 HP. 대표 요리는 두 배.
        private const float PlainHeal = 10f, DishHeal = 20f;
        private const float TwoKindsBonus = .1f, ThreeKindsBonus = .2f, SaltBonus = .1f, DishBonus = .3f;

        // 이름을 정할 때 같은 것으로 보는 묶음.
        private enum Group { None, Meat, Fish, Fruit }

        // 바나나 아이템은 다른 브랜치(feature/gdd-sync)에서 들어온다. 이름으로 찾아 두면 합쳐진 뒤 바로 재료가 된다.
        private static readonly ResourceType? Banana = Enum.TryParse("Banana", out ResourceType banana) ? banana : (ResourceType?)null;

        public static bool IsWater(ResourceType type)
        {
            var water = WaterVessels.Water(type);
            return water == ResourceType.PondWater || water == ResourceType.BoiledWater || water == ResourceType.PureWater;
        }

        public static bool IsIngredient(ResourceType type) => GroupOf(type) != Group.None;

        private static Group GroupOf(ResourceType type)
        {
            switch (RawMeats.Original(type))
            {
                case ResourceType.Meat:
                case ResourceType.SmallMeat: return Group.Meat;
                case ResourceType.Fish: return Group.Fish;
                case ResourceType.Berry:
                case ResourceType.PoisonBerry:
                case ResourceType.CoconutFlesh: return Group.Fruit;
                default: return Banana.HasValue && type == Banana.Value ? Group.Fruit : Group.None;
            }
        }

        // 끓이면 구운 것과 같은 값이 된다. 날것 값으로 하면 냄비가 굽기보다 손해다.
        private static ResourceType Cooked(ResourceType type)
        {
            switch (RawMeats.Original(type))
            {
                case ResourceType.Meat: return ResourceType.RoastMeat;
                case ResourceType.SmallMeat: return ResourceType.SmallRoastMeat;
                case ResourceType.Fish: return ResourceType.RoastFish;
                default: return type;
            }
        }

        /// <summary>그릇 수. 냄비는 물이 있어 한 그릇 더 나오고, 프라이팬은 재료 수만큼이다.</summary>
        public static int Bowls(int ingredients, SignatureDishes.Tool tool) => tool == SignatureDishes.Tool.Pan ? ingredients : ingredients + 1;

        public static float CookSeconds(SignatureDishes.Tool tool) => tool == SignatureDishes.Tool.Pan ? PanSeconds : PotSeconds;

        /// <summary>한 그릇에 차는 HP. dish는 대표 요리가 아니면 null.</summary>
        public static float Heal(SignatureDishes.Dish dish) => dish != null ? DishHeal : PlainHeal;

        /// <summary>요리 이름. 대표 요리(dish)면 그 이름, 아니면 가장 많은 재료로 정한다.</summary>
        public static string Name(IReadOnlyList<ResourceType> ingredients, SignatureDishes.Dish dish)
        {
            if (dish != null) return dish.Name;
            int meat = 0, fish = 0, fruit = 0;
            foreach (var type in ingredients)
                switch (GroupOf(type))
                {
                    case Group.Meat: meat++; break;
                    case Group.Fish: fish++; break;
                    case Group.Fruit: fruit++; break;
                }
            int most = Math.Max(meat, Math.Max(fish, fruit));
            int tied = (meat == most ? 1 : 0) + (fish == most ? 1 : 0) + (fruit == most ? 1 : 0);
            return tied > 1 ? "모둠 스튜" : meat == most ? "고기 스튜" : fish == most ? "생선 수프" : "과일탕";
        }

        public static float Bonus(IReadOnlyList<ResourceType> ingredients, bool salt)
        {
            int kinds = 0;
            for (int i = 0; i < ingredients.Count; i++)
            {
                bool seen = false;
                for (int k = 0; k < i; k++) seen |= Kind(ingredients[k]) == Kind(ingredients[i]);
                if (!seen) kinds++;
            }
            return (kinds >= 3 ? ThreeKindsBonus : kinds == 2 ? TwoKindsBonus : 0f) + (salt ? SaltBonus : 0f);
        }

        // 종류별 날고기는 원래 날것과 같은 종류로 센다. 따로 세면 고기만 여러 가지 넣어도 보너스가 붙는다.
        // 독 열매를 다른 종류로 세면 회복량으로 독을 알아챌 수 있어 열매와 같은 종류로 본다.
        private static ResourceType Kind(ResourceType type) => type == ResourceType.PoisonBerry ? ResourceType.Berry : RawMeats.Original(type);

        /// <summary>한 그릇의 포만감·수분. 프라이팬은 물이 없다(water가 null).</summary>
        public static void PerBowl(IReadOnlyList<ResourceType> ingredients, ResourceType? water, bool salt, SignatureDishes.Tool tool, SignatureDishes.Dish dish,
            out float hunger, out float thirst)
        {
            hunger = thirst = 0f;
            int bowls = Bowls(ingredients.Count, tool);
            if (bowls <= 0) return;
            // 연못 물도 끓으므로 끓인 물 값으로 셈한다.
            if (water is ResourceType poured) thirst = Food.Thirst(WaterVessels.Water(poured) == ResourceType.PondWater ? ResourceType.BoiledWater : poured);
            foreach (var type in ingredients)
            {
                hunger += Food.Hunger(Cooked(type));
                thirst += Food.Thirst(Cooked(type));
            }
            float share = (1f + Bonus(ingredients, salt) + (dish != null ? DishBonus : 0f)) / bowls;
            hunger *= share;
            thirst *= share;
        }
    }
}
