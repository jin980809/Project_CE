namespace ProjectCE.Core
{
    /// <summary>
    /// 먹을 수 있는 것과 먹으면 얼마나 배가 차는지(기획서 5-1 허기, 수치는 임시).
    /// 날고기는 배를 조금 채우지만 절반 확률로 배탈이 난다(12/3 결정).
    /// 가방(인벤토리)과 생존자(사냥)가 같이 쓰도록 Core에 둡니다.
    /// </summary>
    public static class Food
    {
        /// <summary>날고기를 먹었을 때 배탈이 날 확률.</summary>
        public const float RawSickChance = .5f;

        public static bool IsFood(ResourceType type) => Hunger(type) > 0;

        /// <summary>먹으면 차는 허기(최대 100). 음식이 아니면 0.</summary>
        public static float Hunger(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.RoastMeat: return 40;
                case ResourceType.SmallRoastMeat: return 20;
                case ResourceType.BurntMeat: return 10;
                case ResourceType.Meat: return 10;
                case ResourceType.SmallMeat: return 5;
                default: return 0;
            }
        }

        public static bool IsRaw(ResourceType type) => type == ResourceType.Meat || type == ResourceType.SmallMeat;
    }
}
