using System;
using ProjectCE.Shared.Procedural;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>장소를 먼저 예약하고 연못·자연물을 배치하여 시작 지점과 건축 부지를 보호합니다.</summary>
    public static class IslandContentGenerator
    {
        public static void Populate(IslandHeightmap map, IslandGenSettings settings)
        {
            PlaceLandmarks(map, settings);
            PlacePonds(map, settings);
            PlaceProps(map, settings);
        }

        private static void PlaceLandmarks(IslandHeightmap map, IslandGenSettings settings)
        {
            var rng = Random(map, "landmarks");
            float sizeScale = Math.Min(1f, Math.Min(map.WidthMeters, map.DepthMeters) / 400f);
            int count = Math.Max(1, settings.LandmarkCount);
            for (int index = 0; index < count; index++)
            {
                float radius = (index == 0 ? 13f : 10f) * sizeScale;
                for (int attempt = 0; attempt < 1200; attempt++)
                {
                    float extent = index == 0 ? 0.2f + 0.2f * Math.Min(1f, attempt / 300f) : 0.42f;
                    float x = index == 0 && attempt == 0 ? 0f : rng.Range(-extent, extent) * map.WidthMeters;
                    float z = index == 0 && attempt == 0 ? 0f : rng.Range(-extent, extent) * map.DepthMeters;
                    if (Reserved(map, x, z, radius * 2.4f)) continue;
                    SampleFootprint(map, x, z, radius * 1.6f, radius * 1.6f, out float low, out float high);
                    if (low < 1.1f || high - low > Math.Max(5f, radius * 0.8f)) continue;
                    float height = Quantize((low + high) * 0.5f);
                    var place = new IslandPlacement
                    {
                        Kind = index == 0 ? WorldPropKind.StartCamp : (WorldPropKind)(7 + (index - 1) % 3),
                        X = Quantize(x), Y = height, Z = Quantize(z), Yaw = Quantize(rng.Range(0f, 360f)),
                        Clearance = radius * 1.6f, Scale = sizeScale
                    };
                    map.Landmarks.Add(place);
                    ModifyDisk(map, place.X, place.Z, radius * 1.6f, radius * 1.6f, (r, old) =>
                    {
                        float blend = Smooth((r - 0.62f) / 0.38f);
                        return height + (old - height) * blend;
                    });
                    break;
                }
                if (index == 0 && map.Landmarks.Count == 0)
                    throw new InvalidOperationException("시작 캠프를 놓을 안전한 땅을 찾지 못했습니다. 섬 설정을 확인하세요.");
            }
        }

        private static void PlacePonds(IslandHeightmap map, IslandGenSettings settings)
        {
            var rng = Random(map, "ponds");
            float scale = Math.Min(1f, Math.Min(map.WidthMeters, map.DepthMeters) / 400f);
            for (int i = 0; i < settings.PondCount; i++)
                for (int attempt = 0; attempt < 500; attempt++)
                {
                    float x = Quantize(rng.Range(-0.37f, 0.37f) * map.WidthMeters);
                    float z = Quantize(rng.Range(-0.37f, 0.37f) * map.DepthMeters);
                    float rx = Quantize(rng.Range(11f, 24f) * scale);
                    float rz = Quantize(rx * rng.Range(0.7f, 1.25f));
                    if (Math.Min(rx, rz) < map.CellSize * 3f) continue;
                    float clearance = Math.Max(rx, rz) * 1.45f;
                    if (Reserved(map, x, z, clearance) || PondReserved(map, x, z, clearance)) continue;
                    SampleFootprint(map, x, z, rx * 1.4f, rz * 1.4f, out float low, out float high);
                    if (low < 1.7f || high - low > 6f) continue;
                    var pond = new IslandPond
                    {
                        X = x, Z = z, RadiusX = rx, RadiusZ = rz,
                        WaterHeight = Quantize(low - 0.45f), Depth = Quantize(rng.Range(1.8f, 3.2f) * scale), Phase = rng.Range(0f, 6.283185f), Bend = rng.Range(0f, 6.283185f), Detail = rng.Range(0f, 6.283185f)
                    };
                    map.Ponds.Add(pond);
                    ModifyDisk(map, x, z, rx * 1.4f, rz * 1.4f, (r, old) =>
                    {
                        float normalized = r;
                        float target = normalized <= 1f
                            ? pond.WaterHeight - pond.Depth * (1f - normalized * normalized)
                            : pond.WaterHeight + (old - pond.WaterHeight) * Smooth((normalized - 1f) / 0.4f);
                        return Math.Min(old, target);
                    }, pond);
                    break;
                }
        }

        private static void PlaceProps(IslandHeightmap map, IslandGenSettings settings)
        {
            var rng = Random(map, "props");
            ulong forestSeed = SeedHash.Combine(map.Seed, SeedHash.Id("forest"));
            float step = settings.PropSpacing;
            for (float z = map.OriginZ + step; z < -map.OriginZ - step; z += step)
                for (float x = map.OriginX + step; x < -map.OriginX - step; x += step)
                {
                    if (map.Props.Count >= settings.MaxProps) return;
                    float px = Quantize(x + rng.Range(-0.32f, 0.32f) * step);
                    float pz = Quantize(z + rng.Range(-0.32f, 0.32f) * step);
                    float density = ValueNoise.Fbm(forestSeed, px / 95f + 37.13f, pz / 95f - 19.27f, 3) * 0.5f + 0.5f;
                    float chance = settings.PropDensity * (0.25f + density * 1.2f);
                    if (rng.NextFloat() > chance) continue;
                    float y = map.SampleHeight(px, pz);
                    if (y < settings.SandMaxHeight + 0.35f || Reserved(map, px, pz, 4f) || map.IsPond(px, pz, 4f)) continue;
                    float slope = map.SampleSlope(px, pz);
                    float pick = rng.NextFloat();
                    WorldPropKind kind = pick < 0.52f ? (density > 0.5f ? WorldPropKind.Pine : WorldPropKind.Oak)
                        : pick < 0.73f ? WorldPropKind.Rock : pick < 0.88f ? WorldPropKind.Bush
                        : pick < 0.95f ? WorldPropKind.FallenLog : WorldPropKind.Branch;
                    if (y > settings.RockMinHeight || slope > 0.65f) kind = WorldPropKind.Rock;
                    if (slope > 1.2f || kind != WorldPropKind.Rock && slope > 0.55f) continue;
                    SampleFootprint(map, px, pz, 2f, 2f, out float low, out _);
                    if (low < 0.7f) continue;
                    map.Props.Add(new IslandPlacement
                    {
                        Kind = kind, X = px, Y = Quantize(y), Z = pz,
                        Yaw = Quantize(rng.Range(0f, 360f)), Scale = Quantize(rng.Range(0.8f, 1.45f))
                    });
                }
        }

        public static bool Reserved(IslandHeightmap map, float x, float z, float margin)
        {
            foreach (var point in map.Landmarks)
            {
                float dx = x - point.X, dz = z - point.Z, r = point.Clearance + margin;
                if (dx * dx + dz * dz < r * r) return true;
            }
            return false;
        }

        private static bool PondReserved(IslandHeightmap map, float x, float z, float radius)
        {
            foreach (var p in map.Ponds)
            {
                float dx = x - p.X, dz = z - p.Z;
                float distance = radius + Math.Max(p.RadiusX, p.RadiusZ) * 1.45f;
                if (dx * dx + dz * dz < distance * distance) return true;
            }
            return false;
        }

        private static DeterministicRandom Random(IslandHeightmap map, string stage) =>
            new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id(stage)));
        private static float Quantize(float value) => (float)Math.Round(value * 100.0, MidpointRounding.AwayFromZero) * 0.01f;
        private static float Smooth(float t) { t = Math.Max(0f, Math.Min(1f, t)); return t * t * (3f - 2f * t); }

        private static void SampleFootprint(IslandHeightmap map, float x, float z, float rx, float rz, out float low, out float high)
        {
            low = float.MaxValue; high = float.MinValue;
            int minX = (int)Math.Floor((x - rx - map.OriginX) / map.CellSize);
            int maxX = (int)Math.Ceiling((x + rx - map.OriginX) / map.CellSize);
            int minZ = (int)Math.Floor((z - rz - map.OriginZ) / map.CellSize);
            int maxZ = (int)Math.Ceiling((z + rz - map.OriginZ) / map.CellSize);
            if (minX < 0 || minZ < 0 || maxX >= map.PointsX || maxZ >= map.PointsZ)
            { low = -100f; high = 100f; return; }
            // 계단 사이의 좁은 골을 놓치지 않도록 부지의 모든 격자점을 검사합니다.
            for (int iz = minZ; iz <= maxZ; iz++)
                for (int ix = minX; ix <= maxX; ix++)
                {
                    float h = map.GetMeters(ix, iz);
                    low = Math.Min(low, h); high = Math.Max(high, h);
                }
        }

        private static void ModifyDisk(IslandHeightmap map, float x, float z, float rx, float rz, Func<float, float, float> height, IslandPond pond = null)
        {
            int minX = Math.Max(0, (int)((x - rx - map.OriginX) / map.CellSize));
            int maxX = Math.Min(map.PointsX - 1, (int)Math.Ceiling((x + rx - map.OriginX) / map.CellSize));
            int minZ = Math.Max(0, (int)((z - rz - map.OriginZ) / map.CellSize));
            int maxZ = Math.Min(map.PointsZ - 1, (int)Math.Ceiling((z + rz - map.OriginZ) / map.CellSize));
            for (int iz = minZ; iz <= maxZ; iz++)
                for (int ix = minX; ix <= maxX; ix++)
                {
                    float dx = (map.WorldX(ix) - x) / rx, dz = (map.WorldZ(iz) - z) / rz;
                    float radius = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (radius > 1f) continue;
                    if (pond != null) radius = pond.Distance(map.WorldX(ix), map.WorldZ(iz));
                    if (pond != null && radius > 1.4f) continue;
                    double cm = Math.Round(height(radius, map.GetMeters(ix, iz)) * 100.0, MidpointRounding.AwayFromZero);
                    map.SetCm(ix, iz, (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, cm)));
                }
        }
    }
}

