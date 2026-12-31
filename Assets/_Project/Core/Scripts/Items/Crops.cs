namespace ProjectCE.Core
{
    /// <summary>밭작물(당근·토마토·감자)의 씨앗, 자라는 날수, 가축이 먹는 것(12-29).</summary>
    public static class Crops
    {
        public static readonly ResourceType[] All = { ResourceType.Carrot, ResourceType.Tomato, ResourceType.Potato };

        /// <summary>정제수를 준 동안 자라는 빠르기. 걸리는 시간이 30% 줄어든다.</summary>
        public const float PureWaterRate = 1f / .7f;

        public static bool IsCrop(ResourceType type) => type is ResourceType.Carrot or ResourceType.Tomato or ResourceType.Potato;

        public static bool IsSeed(ResourceType type) => type is ResourceType.CarrotSeed or ResourceType.TomatoSeed or ResourceType.PotatoSeed;

        public static ResourceType SeedOf(ResourceType crop) => crop switch
        {
            ResourceType.Tomato => ResourceType.TomatoSeed,
            ResourceType.Potato => ResourceType.PotatoSeed,
            _ => ResourceType.CarrotSeed,
        };

        public static ResourceType CropOf(ResourceType seed) => seed switch
        {
            ResourceType.TomatoSeed => ResourceType.Tomato,
            ResourceType.PotatoSeed => ResourceType.Potato,
            _ => ResourceType.Carrot,
        };

        /// <summary>연못 물을 주며 다 자랄 때까지 걸리는 게임 속 날수.</summary>
        public static float GrowDays(ResourceType crop) => crop switch
        {
            ResourceType.Potato => 3f,
            ResourceType.Tomato => 2f,
            _ => 1f,
        };

        /// <summary>밭에 줄 수 있는 물인지. 소금기가 있는 물(바닷물·소금물)은 안 된다.</summary>
        public static bool WatersCrops(ResourceType type) =>
            WaterVessels.Water(type) is ResourceType.PondWater or ResourceType.BoiledWater or ResourceType.PureWater;

        /// <summary>초식동물이 먹는 것(먹이통의 먹이).</summary>
        public static bool IsFeed(ResourceType type) => IsCrop(type) || type is ResourceType.Berry or ResourceType.Banana;

        /// <summary>올가미로 잡아 들고 다니는, 살아 있는 동물인지.</summary>
        public static bool IsCaughtAnimal(ResourceType type) =>
            type is ResourceType.CaughtRabbit or ResourceType.CaughtChicken or ResourceType.CaughtDeer;
    }
}
