namespace ProjectCE.Core
{
    /// <summary>
    /// 물을 담는 그릇(빈 그릇, 코코넛 껍데기)과 거기 담긴 물의 짝(12-21).
    /// 껍데기에 담긴 물은 마신 뒤 껍데기로 남아야 해서 그릇에 담긴 물과 다른 아이템이지만, 수분·중독 같은 효과는 같은 물이다.
    /// 12-29 사용자: 껍데기는 그릇이 하는 일을 모두 똑같이 한다(증류·소금물 포함). 둘의 차이는 나중에 내구도로만 준다.
    /// </summary>
    public static class WaterVessels
    {
        /// <summary>효과가 같은 원래 물. 껍데기에 담긴 물이 아니면 그대로.</summary>
        public static ResourceType Water(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.ShellSeaWater: return ResourceType.SeaWater;
                case ResourceType.ShellPondWater: return ResourceType.PondWater;
                case ResourceType.ShellBoiledWater: return ResourceType.BoiledWater;
                case ResourceType.ShellPureWater: return ResourceType.PureWater;
                case ResourceType.ShellMedicalSaline: return ResourceType.MedicalSaline;
                default: return type;
            }
        }

        public static bool InShell(ResourceType type) => Water(type) != type;

        /// <summary>담긴 물을 쓰고 나면 남는 것.</summary>
        public static ResourceType Empty(ResourceType water) => InShell(water) ? ResourceType.CoconutShell : ResourceType.Bowl;

        public static bool IsEmptyVessel(ResourceType type) => type == ResourceType.Bowl || type == ResourceType.CoconutShell;

        /// <summary>vessel에 water(바닷물·연못 물·끓인 물·정제수·소금물)를 담은 아이템.</summary>
        public static ResourceType Fill(ResourceType vessel, ResourceType water)
        {
            if (vessel != ResourceType.CoconutShell) return water;
            switch (water)
            {
                case ResourceType.SeaWater: return ResourceType.ShellSeaWater;
                case ResourceType.PondWater: return ResourceType.ShellPondWater;
                case ResourceType.BoiledWater: return ResourceType.ShellBoiledWater;
                case ResourceType.PureWater: return ResourceType.ShellPureWater;
                case ResourceType.MedicalSaline: return ResourceType.ShellMedicalSaline;
                default: return water;
            }
        }
    }
}
