namespace ProjectCE.Core
{
    /// <summary>현재 입고 있는 옷과 신발의 효과(GDD 5-4 복장 슬롯). 가방에만 있는 아이템은 포함하지 않는다.</summary>
    public readonly struct TravelWear
    {
        public const byte Hat = 1, Top = 2, Bottom = 4, Shoes = 8;
        // 목표 체온에 더하는 값(°C)과 낙하 피해를 줄이는 비율(%).
        const float ClothesWarmth = .3f, HatCooling = .3f;
        const int FallReduction = 10;

        public byte Mask { get; }
        public TravelWear(byte mask) => Mask = mask;

        public bool Has(byte piece) => (Mask & piece) != 0;

        /// <summary>목표 체온에 더하는 값(°C). 상의·하의는 늘 따뜻하게, 모자는 낮에만 시원하게 한다.</summary>
        public float TargetTemperature(bool night) => (Has(Top) ? ClothesWarmth : 0f) + (Has(Bottom) ? ClothesWarmth : 0f) - (Has(Hat) && !night ? HatCooling : 0f);

        /// <summary>떨어져 다칠 때 피해에 곱하는 값.</summary>
        public float FallDamageMultiplier => Has(Shoes) ? 1f - FallReduction / 100f : 1f;

        public static string EffectText(ResourceType item) => CosmeticItems.Original(item) switch
        {
            ResourceType.Sneakers => $"떨어질 때 피해 -{FallReduction}%",
            ResourceType.HawaiianShirt or ResourceType.CottonShorts => $"체온 +{ClothesWarmth:0.0}°C",
            ResourceType.IslandFedora => $"낮에 체온 -{HatCooling:0.0}°C",
            _ => null,
        };
    }
}
