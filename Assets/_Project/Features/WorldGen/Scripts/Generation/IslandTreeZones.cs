using System;
using ProjectCE.Shared.Procedural;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>나무의 종류. 구역마다 섞는 비율이 다릅니다.</summary>
    public enum IslandTreeSpecies { None, Palm, Pandan, Oak, Banana }

    /// <summary>
    /// 자리마다 어떤 나무가 자라는지(12-16 사용자): 바닷가는 야자가 많고 판다누스가 조금, 산은 참나무만,
    /// 나머지는 야자 없이 참나무와 판다누스가 7대 3. 바나나는 물가에만 따로 심습니다(IslandMapGenerator.Banana). 흩뿌리기·산 숲·돌산 위 식생이 같이 씁니다.
    /// </summary>
    public readonly struct IslandTreeZones
    {
        /// <summary>바닷가로 보는 해안 거리(m)와 경계가 들쭉날쭉한 폭(±m).</summary>
        private const float CoastWidth = 75f, CoastRagged = 20f;
        private const float CoastPalmShare = 0.85f, InlandOakShare = 0.7f;

        private readonly IslandMap _map;
        private readonly ulong _edgeSeed;

        public IslandTreeZones(IslandMap map)
        {
            _map = map;
            _edgeSeed = SeedHash.Combine(map.Seed, SeedHash.Id("tree-zones"));
        }

        public bool OnMountain(float x, float z) => _map.Mountain != null && _map.Mountain.Out(x, z) < 1f;

        /// <summary>산이 바다에 닿는 곳은 산으로 봅니다.</summary>
        public bool OnCoast(float x, float z)
        {
            if (OnMountain(x, z)) return false;
            return _map.Field.SampleCoast(x, z) < CoastWidth + CoastRagged * ValueNoise.Fbm(_edgeSeed, x / 45f, z / 45f, 2);
        }

        /// <summary>roll은 0~1 난수입니다.</summary>
        public IslandTreeSpecies Choose(float x, float z, float roll)
        {
            if (OnMountain(x, z)) return IslandTreeSpecies.Oak;
            if (OnCoast(x, z)) return roll < CoastPalmShare ? IslandTreeSpecies.Palm : IslandTreeSpecies.Pandan;
            return roll < InlandOakShare ? IslandTreeSpecies.Oak : IslandTreeSpecies.Pandan;
        }

        /// <summary>모델 이름으로 종류를 알아냅니다(Pure Nature 야자·판다누스, CE_Oak, CE_BananaTree).</summary>
        public static IslandTreeSpecies SpeciesOf(string prefabName)
        {
            if (string.IsNullOrEmpty(prefabName)) return IslandTreeSpecies.None;
            if (Has("coconut") || Has("palm")) return IslandTreeSpecies.Palm;
            if (Has("banana")) return IslandTreeSpecies.Banana;
            if (Has("pandan")) return IslandTreeSpecies.Pandan;
            return Has("oak") ? IslandTreeSpecies.Oak : IslandTreeSpecies.None;

            bool Has(string word) => prefabName.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
