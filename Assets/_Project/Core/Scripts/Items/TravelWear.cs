namespace ProjectCE.Core
{
    /// <summary>현재 입고 있는 여행복과 운동화의 보정. 가방에만 있는 아이템은 포함하지 않는다.</summary>
    public readonly struct TravelWear
    {
        public const byte Hat = 1, Top = 2, Bottom = 4, Shoes = 8;
        const int SpeedBonus = 5, ColdReductionPerPiece = 5, SunReduction = 15;

        public byte Mask { get; }
        public TravelWear(byte mask) => Mask = mask;

        public bool Has(byte piece) => (Mask & piece) != 0;
        public float GroundSpeedMultiplier => Has(Shoes) ? 1f + SpeedBonus / 100f : 1f;
        public float CoolingMultiplier => 1f - ((Has(Top) ? ColdReductionPerPiece : 0)
            + (Has(Bottom) ? ColdReductionPerPiece : 0)) / 100f;
        public float DirectSunHeatMultiplier => Has(Hat) ? 1f - SunReduction / 100f : 1f;

        public static string EffectText(ResourceType item) => CosmeticItems.Original(item) switch
        {
            ResourceType.Sneakers => $"지상 걷기·달리기 속도 +{SpeedBonus}%",
            ResourceType.HawaiianShirt or ResourceType.CottonShorts => $"추울 때 체온 하락 속도 -{ColdReductionPerPiece}%",
            ResourceType.IslandFedora => $"햇볕 아래에서 쉴 때 햇빛으로 오르는 체온 -{SunReduction}%",
            _ => null,
        };
    }
}
