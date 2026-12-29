namespace ProjectCE.Core
{
    /// <summary>
    /// 물을 담는 그릇(빈 그릇, 코코넛 껍데기, 물통)과 거기 담긴 물의 짝(12-21).
    /// 껍데기·물통에 담긴 물은 마신 뒤 껍데기·물통으로 남아야 해서 그릇에 담긴 물과 다른 아이템이지만, 수분·중독 같은 효과는 같은 물이다.
    /// 12-29 사용자: 껍데기와 물통은 그릇이 하는 일을 모두 똑같이 한다(증류·소금물 포함). 껍데기와 그릇의 차이는 나중에 내구도로만 준다.
    /// </summary>
    public static class WaterVessels
    {
        // 줄마다 빈 그릇, 바닷물, 연못 물, 끓인 물, 정제수, 소금물. 첫 줄(그릇)이 원래 물이다.
        private static readonly ResourceType[][] Table =
        {
            new[] { ResourceType.Bowl, ResourceType.SeaWater, ResourceType.PondWater, ResourceType.BoiledWater, ResourceType.PureWater, ResourceType.MedicalSaline },
            new[] { ResourceType.CoconutShell, ResourceType.ShellSeaWater, ResourceType.ShellPondWater, ResourceType.ShellBoiledWater, ResourceType.ShellPureWater, ResourceType.ShellMedicalSaline },
            new[] { ResourceType.Bottle, ResourceType.BottleSeaWater, ResourceType.BottlePondWater, ResourceType.BottleBoiledWater, ResourceType.BottlePureWater, ResourceType.BottleMedicalSaline },
        };

        /// <summary>빈 그릇들. 여러 개를 가졌으면 이 순서로 쓴다.</summary>
        public static readonly ResourceType[] Vessels = { ResourceType.Bowl, ResourceType.CoconutShell, ResourceType.Bottle };

        /// <summary>효과가 같은 원래 물. 껍데기·물통에 담긴 물이 아니면 그대로.</summary>
        public static ResourceType Water(ResourceType type) => TryFind(type, out _, out int water) && water > 0 ? Table[0][water] : type;

        /// <summary>담긴 물을 쓰고 나면 남는 것.</summary>
        public static ResourceType Empty(ResourceType water) => TryFind(water, out int vessel, out _) ? Table[vessel][0] : ResourceType.Bowl;

        public static bool IsEmptyVessel(ResourceType type) => TryFind(type, out _, out int water) && water == 0;

        /// <summary>vessel에 water(바닷물·연못 물·끓인 물·정제수·소금물)를 담은 아이템.</summary>
        public static ResourceType Fill(ResourceType vessel, ResourceType water) =>
            TryFind(vessel, out int row, out _) && TryFind(water, out _, out int column) && column > 0 ? Table[row][column] : water;

        private static bool TryFind(ResourceType type, out int vessel, out int water)
        {
            for (vessel = 0; vessel < Table.Length; vessel++)
                for (water = 0; water < Table[vessel].Length; water++)
                    if (Table[vessel][water] == type) return true;
            vessel = water = 0;
            return false;
        }
    }
}
