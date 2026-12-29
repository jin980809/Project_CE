namespace ProjectCE.Core
{
    /// <summary>
    /// 선착장 기념품점(12-29 사용자)에서 파는 물건과 섬에 원래 있는 물건의 짝. 이름과 모양만 다르고 하는 일·수치는 모두 원래 것을 따른다.
    /// 물통은 물을 담는 그릇이라 <see cref="WaterVessels"/>에, 모자는 색 옷이라 <see cref="CosmeticItems"/>에 적는다.
    /// </summary>
    public static class Souvenirs
    {
        /// <summary>기념품이면 같은 일을 하는 원래 물건, 아니면 그대로.</summary>
        public static ResourceType Original(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.SwissKnife: return ResourceType.StoneKnife;
                case ResourceType.TinPot: return ResourceType.StonePot;
                case ResourceType.ChocoBar: return ResourceType.RoastMeat;
                default: return type;
            }
        }

        /// <summary>기념품점에서만 파는 모자라 대기실 옷장에는 보이지 않는 옷인지.</summary>
        public static bool ShopOnly(CosmeticPart part, string id) => part == CosmeticPart.Hat && id == "Souvenir";
    }
}
