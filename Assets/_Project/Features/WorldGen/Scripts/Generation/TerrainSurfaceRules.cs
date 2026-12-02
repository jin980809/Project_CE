namespace ProjectCE.Features.WorldGen
{
    public static class TerrainSurfaceRules
    {
        public const int Count = 3;

        /// <summary>면의 평균 높이(m)와 법선의 위쪽 성분으로 표면을 고릅니다. 미리보기와 메시가 같은 규칙을 씁니다.</summary>
        public static TerrainSurface Classify(float heightMeters, float normalY, IslandGenSettings settings)
        {
            if (heightMeters < settings.SandMaxHeight) return TerrainSurface.Sand;
            if (heightMeters > settings.RockMinHeight || normalY < settings.RockMaxNormalY) return TerrainSurface.Rock;
            return TerrainSurface.Grass;
        }
    }
}
