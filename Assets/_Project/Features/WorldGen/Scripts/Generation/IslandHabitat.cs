using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 시드마다 동물이 나타날 수 있는 자리(서식지)를 고릅니다. 좌표는 섬 루트 기준입니다.
    /// 섬 전체를 일정한 간격의 격자로 훑어 고르게 퍼뜨리고, 나무가 많은 숲 안쪽일수록 자리가 남을 확률을 높입니다.
    /// 해안에서 가까운 곳(바다가 HabitatCoastNear 안에 보이는 곳)은 빼서 섬 외곽에는 거의 나오지 않게 합니다.
    /// 지형·배치 결과(체크섬)는 바꾸지 않습니다. 같은 시드면 항상 같은 자리가 나옵니다.
    /// </summary>
    public static class IslandHabitat
    {
        // 자리 사이 기본 간격(m). 동물은 이 자리 근처에서만 나오므로, 넓게 잡아 한곳에 몰리지 않게 합니다.
        private const float Spacing = 26f;
        // 숲 판정: 이 반경 안의 나무 수가 ForestFull 그루면 숲 점수 1.
        private const float ForestRadius = 15f;
        private const float ForestFull = 6f;
        // 이 거리 안에 바다(높이 CoastHeight 아래)가 있으면 해안. Near 안이면 제외, Far 안이면 확률을 낮춤.
        private const float CoastNear = 22f, CoastFar = 45f, CoastHeight = 0.4f;
        // 시작 캠프 같은 장소에서 이만큼은 떨어뜨립니다(장소 자체 반경에 더함).
        private const float LandmarkMargin = 12f;

        public static List<IslandPlacement> Compute(IslandHeightmap map, IslandGenSettings settings)
        {
            var result = new List<IslandPlacement>();
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("wildlife")));
            var trees = new TreeGrid(map.Props, ForestRadius);

            for (float z = map.OriginZ + Spacing; z < -map.OriginZ - Spacing; z += Spacing)
                for (float x = map.OriginX + Spacing; x < -map.OriginX - Spacing; x += Spacing)
                {
                    // 격자에 맞춰 줄 서지 않도록 칸 안에서 흔듭니다. 흔들기와 판정 난수는 칸마다 같은 순서로 뽑아 시드별로 고정합니다.
                    float px = x + rng.Range(-0.38f, 0.38f) * Spacing;
                    float pz = z + rng.Range(-0.38f, 0.38f) * Spacing;
                    float roll = rng.NextFloat();

                    float y = map.SampleHeight(px, pz);
                    if (y < settings.SandMaxHeight + 0.5f || y > settings.RockMinHeight) continue;
                    if (map.SampleSlope(px, pz) > 0.5f || map.IsPond(px, pz, 6f)) continue;
                    if (IslandContentGenerator.Reserved(map, px, pz, LandmarkMargin)) continue;

                    float coast = CoastFactor(map, px, pz);
                    if (coast <= 0f) continue;

                    float forest = Math.Min(1f, trees.Count(px, pz) / ForestFull);
                    // 숲이 아닌 풀밭에도 아주 가끔은 나오게 둡니다(숲 가장자리 산책).
                    float chance = forest < 0.25f ? 0.08f : 0.3f + 0.7f * forest;
                    if (roll > chance * coast) continue;

                    result.Add(new IslandPlacement { X = px, Y = y, Z = pz, Scale = forest });
                }
            return result;
        }

        // 1: 내륙, 0.35: 해안에서 조금 떨어진 곳, 0: 해안.
        private static float CoastFactor(IslandHeightmap map, float x, float z)
        {
            const int spokes = 12;
            float factor = 1f;
            for (int i = 0; i < spokes; i++)
            {
                double angle = i * Math.PI * 2 / spokes;
                float dx = (float)Math.Cos(angle), dz = (float)Math.Sin(angle);
                if (map.SampleHeight(x + dx * CoastNear, z + dz * CoastNear) < CoastHeight) return 0f;
                if (map.SampleHeight(x + dx * CoastFar, z + dz * CoastFar) < CoastHeight) factor = 0.35f;
            }
            return factor;
        }

        // 나무(Oak, Pine) 위치를 칸으로 나눠 두고 반경 안의 수를 빠르게 셉니다.
        private sealed class TreeGrid
        {
            private readonly Dictionary<long, List<(float x, float z)>> _cells = new Dictionary<long, List<(float, float)>>();
            private readonly float _cell;

            public TreeGrid(List<IslandPlacement> props, float cell)
            {
                _cell = cell;
                foreach (var p in props)
                {
                    if (p.Kind != WorldPropKind.Oak && p.Kind != WorldPropKind.Pine) continue;
                    long key = Key((int)Math.Floor(p.X / cell), (int)Math.Floor(p.Z / cell));
                    if (!_cells.TryGetValue(key, out var list)) _cells[key] = list = new List<(float, float)>();
                    list.Add((p.X, p.Z));
                }
            }

            public int Count(float x, float z)
            {
                int cx = (int)Math.Floor(x / _cell), cz = (int)Math.Floor(z / _cell), count = 0;
                float r2 = _cell * _cell;
                for (int iz = cz - 1; iz <= cz + 1; iz++)
                    for (int ix = cx - 1; ix <= cx + 1; ix++)
                    {
                        if (!_cells.TryGetValue(Key(ix, iz), out var list)) continue;
                        foreach (var (tx, tz) in list)
                            if ((tx - x) * (tx - x) + (tz - z) * (tz - z) < r2) count++;
                    }
                return count;
            }

            private static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
        }
    }
}
