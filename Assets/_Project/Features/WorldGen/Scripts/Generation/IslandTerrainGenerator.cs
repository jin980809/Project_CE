using System;
using ProjectCE.Shared.Procedural;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 시드 → 섬 높이맵. 서버와 클라이언트가 똑같이 실행하므로 Unity API·물리·전역 난수를 쓰지 않습니다.
    /// 단계마다 하위 시드를 따로 써서, 한 단계를 고쳐도 다른 단계 결과가 밀리지 않게 합니다.
    /// </summary>
    public static class IslandTerrainGenerator
    {
        /// <summary>
        /// 같은 시드에서 다른 결과가 나오게 바꾸면 올립니다. (DB islands.gen_version, 접속 시 비교에 사용)
        /// </summary>
        public const int GenVersion = 5;

        private static readonly ulong StageCoast = SeedHash.Id("coast");
        private static readonly ulong StageHills = SeedHash.Id("hills");
        private static readonly ulong StageShape = SeedHash.Id("shape");

        public static IslandHeightmap Generate(ulong seed, IslandGenSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (settings.CellSize < 1 || settings.SizeX < 64 || settings.SizeZ < 64 ||
                settings.CellSize > Math.Min(settings.SizeX, settings.SizeZ) / 16 ||
                settings.CoastNoiseScale <= 0 || settings.HillNoiseScale <= 0 || settings.CoastFalloff <= 0 ||
                settings.IslandFill <= 0 || settings.TerraceHeight <= 0 || settings.PropSpacing < 5f)
                throw new ArgumentException("섬 크기·격자·노이즈·배치 간격 설정을 확인하세요.", nameof(settings));

            int cell = settings.CellSize;
            int pointsX = settings.SizeX / cell + 1;
            int pointsZ = settings.SizeZ / cell + 1;
            var map = new IslandHeightmap(seed, GenVersion, pointsX, pointsZ, cell);
            var typeRng = new DeterministicRandom(SeedHash.Combine(seed, SeedHash.Id("archetype")));
            map.Archetype = settings.Archetype == IslandArchetype.Automatic
                ? (IslandArchetype)typeRng.Range(1, 7) : settings.Archetype;
            map.Terraced = typeRng.NextFloat() < settings.TerraceChance;

            ulong coastSeed = SeedHash.Combine(seed, StageCoast);
            ulong hillSeed = SeedHash.Combine(seed, StageHills);

            // 섬마다 타원 방향과 비율을 조금씩 다르게 (영역 밖으로 넘치지 않는 범위)
            var shapeRng = new DeterministicRandom(SeedHash.Combine(seed, StageShape));
            float angle = shapeRng.Range(-0.35f, 0.35f);
            float stretch = shapeRng.Range(0.9f, 1.05f);
            // 노이즈는 정수 격자점에서 항상 0이라, 시드마다 샘플 위치를 옮겨 섬 중앙 같은 고정 지점도 매번 다르게 합니다.
            float coastOffsetX = shapeRng.Range(-1000f, 1000f);
            float coastOffsetZ = shapeRng.Range(-1000f, 1000f);
            float hillOffsetX = shapeRng.Range(-1000f, 1000f);
            float hillOffsetZ = shapeRng.Range(-1000f, 1000f);
            float cos = (float)Math.Cos(angle);
            float sin = (float)Math.Sin(angle);

            float halfX = settings.SizeX * 0.5f * settings.IslandFill * stretch;
            float halfZ = settings.SizeZ * 0.5f * settings.IslandFill;
            float coastScale = 1f / settings.CoastNoiseScale;
            float hillScale = 1f / settings.HillNoiseScale;
            float falloff = settings.CoastFalloff;
            float edgeX = settings.SizeX * 0.5f;
            float edgeZ = settings.SizeZ * 0.5f;

            for (int iz = 0; iz < pointsZ; iz++)
            {
                float wz = map.WorldZ(iz);
                for (int ix = 0; ix < pointsX; ix++)
                {
                    float wx = map.WorldX(ix);

                    // 1) 해안선: 회전한 타원까지의 정규화 거리에 저주파 노이즈를 더해 만·곶을 만듭니다.
                    float rx = (wx * cos - wz * sin) / halfX;
                    float rz = (wx * sin + wz * cos) / halfZ;
                    float dist = (float)Math.Sqrt(rx * rx + rz * rz);
                    dist += ValueNoise.Fbm(coastSeed, wx * coastScale + coastOffsetX, wz * coastScale + coastOffsetZ, 4) * settings.CoastNoiseStrength;

                    // dist가 1 근처부터 땅이 올라오기 시작해 falloff만큼 안쪽에서 완전한 내륙(mask 1)이 됩니다.
                    float mask = SmoothStep(1f + falloff * 0.25f, 1f - falloff, dist);
                    // 해안 노이즈가 커도 영역 가장자리는 항상 바다가 되게 합니다. (섬이 잘려 보이지 않도록)
                    float edge = Math.Min(1f - Math.Abs(wx) / edgeX, 1f - Math.Abs(wz) / edgeZ);
                    mask *= SmoothStep(0f, 0.08f, edge);

                    // 2) 언덕: fBm을 0~1로 바꾸고 거듭제곱해서 낮은 평지가 넓게 나오게 합니다.
                    float hill = ValueNoise.Fbm(hillSeed, wx * hillScale + hillOffsetX, wz * hillScale + hillOffsetZ, settings.HillOctaves) * settings.HillContrast * 0.5f + 0.5f;
                    hill = (float)Math.Pow(Clamp01(hill), settings.HillSharpness);
                    switch (map.Archetype)
                    {
                        case IslandArchetype.Highlands:
                            hill = 0.25f + hill * 1.8f;
                            break;
                        case IslandArchetype.TwinPeaks:
                            float warpX = rx + ValueNoise.Sample(hillSeed, rx * 3f + hillOffsetX, rz * 3f + hillOffsetZ) * 0.2f;
                            float warpZ = rz + ValueNoise.Sample(coastSeed, rx * 4f + coastOffsetX, rz * 4f + coastOffsetZ) * 0.18f;
                            float left = (warpX + 0.38f) * (warpX + 0.38f) + warpZ * warpZ * 1.8f;
                            float right = (warpX - 0.38f) * (warpX - 0.38f) + (warpZ + 0.14f) * (warpZ + 0.14f) * 2.3f;
                            hill = hill * 0.25f + (float)Math.Exp(-Math.Min(left, right) * 13f) * 1.9f;
                            break;
                        case IslandArchetype.Plains: hill = 0.06f + hill * 0.22f; break;
                        case IslandArchetype.Woodlands: hill = 0.08f + hill * 0.7f; break;
                        case IslandArchetype.Rugged:
                            hill = 0.12f + hill * 2.2f;
                            break;
                    }

                    // 해안 쪽은 mask²로 언덕을 눌러 완만한 해변을 만듭니다.
                    float landHeight = settings.LandBase + hill * settings.HillHeight * mask * mask;
                    if (map.Terraced)
                    {
                        float level = (landHeight - settings.LandBase) / settings.TerraceHeight;
                        float floor = (float)Math.Floor(level);
                        // 가장 낮은 단도 해수면 위에 남겨 평원·칼데라에서 시작 부지를 확보합니다.
                        float terrace = settings.LandBase + (floor + 0.5f + SmoothStep(0.42f, 1f, level - floor)) * settings.TerraceHeight;
                        landHeight += (terrace - landHeight) * SmoothStep(0.6f, 1f, mask) * 0.9f;
                    }
                    float height = settings.SeaFloor + (landHeight - settings.SeaFloor) * mask;

                    map.SetCm(ix, iz, ToCm(height));
                }
            }

            SmoothTerrainEdges(map);
            KeepMainIsland(map, settings);
            IslandContentGenerator.Populate(map, settings);
            return map;
        }

        // 해안 노이즈가 만든 떨어진 육지를 제거합니다. 상하좌우로 이어진 가장 큰 땅만 남깁니다.
        private static void SmoothTerrainEdges(IslandHeightmap map)
        {
            var buffer = new short[map.PointsX * map.PointsZ];
            // 단차를 여러 격자에 분산시켜 한 정점만 뾰족하게 튀어나오는 모양을 줄입니다.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int z = 1; z < map.PointsZ - 1; z++)
                    for (int x = 1; x < map.PointsX - 1; x++)
                    {
                        int sum = map.GetCm(x, z) * 4;
                        sum += (map.GetCm(x - 1, z) + map.GetCm(x + 1, z) + map.GetCm(x, z - 1) + map.GetCm(x, z + 1)) * 2;
                        sum += map.GetCm(x - 1, z - 1) + map.GetCm(x + 1, z - 1) + map.GetCm(x - 1, z + 1) + map.GetCm(x + 1, z + 1);
                        buffer[z * map.PointsX + x] = (short)Math.Round(sum / 16.0, MidpointRounding.AwayFromZero);
                    }
                for (int z = 1; z < map.PointsZ - 1; z++)
                    for (int x = 1; x < map.PointsX - 1; x++) map.SetCm(x, z, buffer[z * map.PointsX + x]);
            }
        }
        private static void KeepMainIsland(IslandHeightmap map, IslandGenSettings settings)
        {
            int width = map.PointsX, count = width * map.PointsZ;
            var labels = new int[count];
            var queue = new int[count];
            int label = 0, largestLabel = 0, largestCount = 0;
            for (int start = 0; start < count; start++)
            {
                if (labels[start] != 0 || map.GetCm(start % width, start / width) < 0) continue;
                int head = 0, tail = 1; queue[0] = start; labels[start] = ++label;
                while (head < tail)
                {
                    int current = queue[head++], x = current % width, z = current / width;
                    Visit(x - 1, z); Visit(x + 1, z); Visit(x, z - 1); Visit(x, z + 1);
                }
                if (tail > largestCount) { largestCount = tail; largestLabel = label; }
                void Visit(int x, int z)
                {
                    if (x < 0 || z < 0 || x >= width || z >= map.PointsZ) return;
                    int index = z * width + x;
                    if (labels[index] != 0 || map.GetCm(x, z) < 0) return;
                    labels[index] = label; queue[tail++] = index;
                }
            }
            short seabed = ToCm(Math.Min(-1f, settings.SeaFloor));
            for (int i = 0; i < count; i++)
                if (labels[i] != 0 && labels[i] != largestLabel) map.SetCm(i % width, i / width, seabed);
        }
        private static short ToCm(float meters)
        {
            double cm = Math.Round(meters * 100.0, MidpointRounding.AwayFromZero);
            if (cm > short.MaxValue) return short.MaxValue;
            if (cm < short.MinValue) return short.MinValue;
            return (short)cm;
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);

        // edge0 → 0, edge1 → 1. edge0 > edge1이면 거꾸로 (거리가 작을수록 1)
        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}




