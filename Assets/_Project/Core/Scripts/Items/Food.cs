namespace ProjectCE.Core
{
    /// <summary>
    /// 먹고 마실 수 있는 것과 그 효과(docs/SURVIVAL_BALANCE.md 1·2장).
    /// 기획 시트 Food 표에 있는 음식은 시트 값(회복량·날것·독)을 먼저 쓰고, 시트 칸이 비었거나(기획 미정) 시트에 없는 것은 아래 임시 값을 씁니다.
    /// 가방(인벤토리)과 생존자(사냥)가 같이 쓰도록 Core에 둡니다.
    /// </summary>
    public static class Food
    {
        /// <summary>먹거나 마실 수 있는지(가방 메뉴·퀵슬롯).</summary>
        public static bool IsFood(ResourceType type) => Hunger(type) > 0 || IsDrink(type);

        /// <summary>그릇이나 코코넛 껍데기에 담긴 물이라 마시면 그 그릇이 남는지(<see cref="WaterVessels.Empty"/>).</summary>
        public static bool IsDrink(ResourceType type) => WaterVessels.Water(type) is
            ResourceType.SeaWater or ResourceType.PondWater or ResourceType.BoiledWater or ResourceType.PureWater;

        /// <summary>먹으면 차는 포만감(최대 100).</summary>
        public static float Hunger(ResourceType type)
        {
            type = RawMeats.Original(Souvenirs.Original(type));
            // 시트 FullnessAdd는 포만감 표(10000 = 100)와 같은 x100 단위로 본다.
            var sheet = SheetFood(type);
            if (sheet?.FullnessAdd != null) return sheet.FullnessAdd.Value / 100f;
            switch (type)
            {
                case ResourceType.RoastMeat: return 35;
                case ResourceType.SmallRoastMeat: return 18;
                case ResourceType.BurntMeat: return 10;
                case ResourceType.Meat: return 15;
                case ResourceType.SmallMeat: return 8;
                // 생선은 작은 고기와 큰 고기 사이(임시 값).
                case ResourceType.RoastFish: return 25;
                case ResourceType.Fish: return 10;
                // 열매는 구하기 어렵고 고기보다 적게 찬다(기획서에 수치가 없어 임시 값).
                case ResourceType.Berry:
                case ResourceType.PoisonBerry: return 6;
                // 바나나는 열매(시트 10)보다 많이 찬다(GDD 5-2). 시트에 아직 없어 임시 값.
                case ResourceType.Banana: return 15;
                // 밭작물(12-29). 시트에 아직 없어 임시 값이고, 오래 걸리는 것일수록 많이 찬다.
                case ResourceType.Carrot: return 12;
                case ResourceType.Tomato: return 12;
                case ResourceType.Potato: return 20;
                case ResourceType.CoconutFlesh: return 5;
                case ResourceType.SpoiledFood: return 5;
                default: return 0;
            }
        }

        /// <summary>먹거나 마시면 바뀌는 수분. 바닷물은 오히려 줄인다.</summary>
        public static float Thirst(ResourceType type)
        {
            type = RawMeats.Original(Souvenirs.Original(WaterVessels.Water(type)));
            var sheet = SheetFood(type);
            if (sheet?.HydrationAdd != null) return sheet.HydrationAdd.Value / 100f;
            switch (type)
            {
                case ResourceType.SeaWater: return -10;
                case ResourceType.PondWater: return 25;
                case ResourceType.BoiledWater: return 25;
                case ResourceType.PureWater: return 50;
                case ResourceType.RoastMeat:
                case ResourceType.Meat: return 5;
                case ResourceType.SmallRoastMeat:
                case ResourceType.SmallMeat: return 3;
                case ResourceType.RoastFish:
                case ResourceType.Fish: return 4;
                case ResourceType.Berry:
                case ResourceType.PoisonBerry: return 4;
                case ResourceType.Banana: return 5;
                case ResourceType.Carrot: return 4;
                case ResourceType.Tomato: return 15;
                case ResourceType.Potato: return 2;
                case ResourceType.CoconutFlesh: return 20;
                default: return 0;
            }
        }

        /// <summary>먹으면 차는 HP(12-18 기획). 12-31부터 바로 차지 않고 서서히 찬다(SurvivorHealth.Mend). 12-21 절반으로 줄임: 날것·열매·바나나·작은 날고기·탄 음식·코코넛 과육 5, 구운 고기·생선 10, 물은 없음.</summary>
        public static float Heal(ResourceType type)
        {
            switch (RawMeats.Original(Souvenirs.Original(type)))
            {
                case ResourceType.RoastMeat:
                case ResourceType.RoastFish:
                case ResourceType.SmallRoastMeat: return 10;
                case ResourceType.Meat:
                case ResourceType.Fish:
                case ResourceType.SmallMeat:
                case ResourceType.BurntMeat:
                case ResourceType.Berry:
                case ResourceType.PoisonBerry:
                case ResourceType.Banana:
                case ResourceType.Carrot:
                case ResourceType.Tomato:
                case ResourceType.Potato:
                case ResourceType.CoconutFlesh: return 5;
                default: return 0;
            }
        }

        /// <summary>
        /// 먹거나 마셨을 때 중독될 확률(12-21: 식중독이 중독으로 합쳐짐). 독 음식은 VenomChance, 날고기·날생선·연못 물은 20%, 상한 음식은 100%.
        /// </summary>
        public static float PoisonChance(ResourceType type) =>
            type == ResourceType.SpoiledFood ? SpoiledChance : UnityEngine.Mathf.Max(VenomChance(type), RawChance(type));

        // 시트 InteractionRule I-01(5009, 지금 100%).
        static float SpoiledChance =>
            Tables.InteractionRule.TryGet(5009, out var rule) && rule.Chance.HasValue ? rule.Chance.Value / 10000f : 1;

        static float RawChance(ResourceType type)
        {
            switch (RawMeats.Original(WaterVessels.Water(type)))
            {
                // 코코넛 과육은 날음식이지만 중독되지 않는다(12-21 사용자).
                case ResourceType.Meat:
                case ResourceType.Fish:
                case ResourceType.SmallMeat:
                case ResourceType.PondWater: return .2f;
                default: return 0;
            }
        }

        /// <summary>먹었을 때 중독될 확률. 시트 Food의 Poisonous 음식은 InteractionRule I-06(5006) 확률(지금 100%).</summary>
        public static float VenomChance(ResourceType type)
        {
            var sheet = SheetFood(type);
            bool poisonous = sheet != null ? sheet.Poisonous : type == ResourceType.PoisonBerry;
            if (!poisonous) return 0;
            return Tables.InteractionRule.TryGet(5006, out var rule) && rule.Chance.HasValue ? rule.Chance.Value / 10000f : 1;
        }

        /// <summary>날것인지. 시트 Food의 Raw 칸, 시트에 없으면(작은 날고기·날생선) 임시 규칙.</summary>
        public static bool IsRaw(ResourceType type)
        {
            var sheet = SheetFood(type);
            return sheet != null ? sheet.Raw : RawMeats.Is(type)
                || type == ResourceType.CoconutFlesh;
        }

        /// <summary>기획 시트 Food 표에서 이 아이템(Item ID)의 줄. 종류별 날고기는 원래 날것의 줄. 시트에 없으면 null.</summary>
        public static FoodRow SheetFood(ResourceType type)
        {
            var item = ResourceTypeNames.Sheet(RawMeats.Original(type));
            if (item == null) return null;
            // Food 표는 몇 줄뿐이라 매번 훑어도 부담이 없다.
            foreach (var food in Tables.Food)
                if (food.ItemID == item.ID) return food;
            return null;
        }

        /// <summary>가방 메뉴에 쓰는 한 줄 설명. 예: "포만감 +15 · 수분 +5 · 중독 20%".</summary>
        public static string Describe(ResourceType type)
        {
            var text = new System.Text.StringBuilder();
            float hunger = Hunger(type), thirst = Thirst(type), raw = RawChance(type);
            if (hunger > 0) text.Append("포만감 +").Append(hunger);
            if (thirst != 0) text.Append(text.Length > 0 ? " · " : "").Append("수분 ").Append(thirst > 0 ? "+" : "").Append(thirst);
            if (type == ResourceType.SpoiledFood) text.Append(" · 먹으면 중독돼요 · 땔감으로 쓸 수 있어요");
            // 섬에서 누가 중독되기 전에는 독이 있는 줄 모른다(BerryLore).
            if (VenomChance(type) > 0)
            {
                if (type != ResourceType.PoisonBerry || BerryLore.Known) text.Append(" · 독이 있어요");
            }
            else if (raw > 0) text.Append(" · 배탈 날 확률 ").Append(UnityEngine.Mathf.RoundToInt(raw * 100)).Append('%');
            return text.ToString();
        }
    }
}
