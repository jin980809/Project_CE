namespace ProjectCE.Core
{
    /// <summary>
    /// 먹고 마실 수 있는 것과 그 효과(docs/SURVIVAL_BALANCE.md 1·2장, 수치는 임시).
    /// 가방(인벤토리)과 생존자(사냥)가 같이 쓰도록 Core에 둡니다.
    /// </summary>
    public static class Food
    {
        /// <summary>먹거나 마실 수 있는지(가방 메뉴·퀵슬롯).</summary>
        public static bool IsFood(ResourceType type) => Hunger(type) > 0 || IsDrink(type);

        /// <summary>그릇에 담긴 물이라 마시면 빈 그릇이 남는지.</summary>
        public static bool IsDrink(ResourceType type) =>
            type == ResourceType.SeaWater || type == ResourceType.PondWater || type == ResourceType.BoiledWater || type == ResourceType.PureWater;

        /// <summary>먹으면 차는 포만감(최대 100).</summary>
        public static float Hunger(ResourceType type)
        {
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
                // 열매·버섯은 구하기 어렵고 고기보다 적게 찬다(기획서에 수치가 없어 임시 값).
                case ResourceType.Berry:
                case ResourceType.PoisonBerry: return 6;
                case ResourceType.Mushroom:
                case ResourceType.PoisonMushroom: return 10;
                default: return 0;
            }
        }

        /// <summary>먹거나 마시면 바뀌는 수분. 바닷물은 오히려 줄인다.</summary>
        public static float Thirst(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.SeaWater: return -10;
                case ResourceType.PondWater: return 25;
                case ResourceType.BoiledWater: return 25;
                case ResourceType.PureWater: return 30;
                case ResourceType.RoastMeat:
                case ResourceType.Meat: return 5;
                case ResourceType.SmallRoastMeat:
                case ResourceType.SmallMeat: return 3;
                case ResourceType.RoastFish:
                case ResourceType.Fish: return 4;
                case ResourceType.Berry:
                case ResourceType.PoisonBerry: return 4;
                default: return 0;
            }
        }

        /// <summary>먹거나 마셨을 때 식중독에 걸릴 확률(신선도는 아직 반영하지 않음).</summary>
        public static float SickChance(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.Meat:
                case ResourceType.Fish: return .2f;
                case ResourceType.SmallMeat: return .25f;
                // 연못 물은 기획의 "강물"과 같은 값으로 둔다(섬에 강이 아직 없음).
                case ResourceType.PondWater: return .1f;
                default: return 0;
            }
        }

        /// <summary>먹었을 때 중독될 확률. 독 있는 열매·버섯은 100%(통합기획서 6-4, I-06).</summary>
        public static float VenomChance(ResourceType type) =>
            type == ResourceType.PoisonBerry || type == ResourceType.PoisonMushroom ? 1 : 0;

        public static bool IsRaw(ResourceType type) => type == ResourceType.Meat || type == ResourceType.SmallMeat || type == ResourceType.Fish;

        /// <summary>가방 메뉴에 쓰는 한 줄 설명. 예: "포만감 +15 · 수분 +5 · 식중독 25%".</summary>
        public static string Describe(ResourceType type)
        {
            var text = new System.Text.StringBuilder();
            float hunger = Hunger(type), thirst = Thirst(type), sick = SickChance(type);
            if (hunger > 0) text.Append("포만감 +").Append(hunger);
            if (thirst != 0) text.Append(text.Length > 0 ? " · " : "").Append("수분 ").Append(thirst > 0 ? "+" : "").Append(thirst);
            if (sick > 0) text.Append(" · 식중독 ").Append(UnityEngine.Mathf.RoundToInt(sick * 100)).Append('%');
            // 독 있는 종류를 겉보기로 구분하는 규칙(R-06)이 정해지기 전이라 지금은 그대로 보여 준다.
            if (VenomChance(type) > 0) text.Append(" · 중독");
            if (type == ResourceType.SeaWater) text.Append(" · 자주 마시면 구토");
            return text.ToString();
        }
    }
}
