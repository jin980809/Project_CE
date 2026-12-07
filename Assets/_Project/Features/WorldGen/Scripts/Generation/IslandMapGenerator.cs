using System;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 시드 → 섬 데이터(높이, 시작 캠프, 나무·바위 배치, 동물 서식지). Unity 오브젝트를 만들지 않으므로
    /// 호스트·클라이언트가 같은 시드로 각자 불러 같은 결과를 얻습니다.
    /// </summary>
    public static class IslandMapGenerator
    {
        /// <summary>생성 규칙이 바뀌어 같은 시드에서 다른 섬이 나오면 올립니다. 저장된 섬과 맞지 않을 때 경고에 씁니다.</summary>
        public const int GenVersion = 8;

        public static IslandMap Generate(ulong seed, IslandShapeParams p, IslandRules rules)
        {
            var map = new IslandMap { Seed = seed, Params = p, Rules = rules };
            map.Field = IslandShapeBuilder.Build(seed, p);
            ChooseCamp(map);
            IslandLandmarks.Place(map);
            Scatter(map);
            BuildHabitat(map);
            map.Checksum = Checksum(map);
            return map;
        }

        // ---------------- 시작 캠프 ----------------

        /// <summary>큰 섬의 가장 남쪽 해변 근처 평지를 고르고 주변을 평평하게 만듭니다.</summary>
        private static void ChooseCamp(IslandMap map)
        {
            var f = map.Field;
            int n = f.Resolution;
            int step = Math.Max(1, (int)Math.Round(3f / f.Cell));
            float bestScore = float.MaxValue;
            int bx = -1, bz = -1;
            for (int pass = 0; pass < 2 && bx < 0; pass++)
            {
                // 1차: 해변 바로 안쪽 평지. 못 찾으면 2차로 조건을 풉니다.
                float minCoast = pass == 0 ? map.Params.BeachWidth * 0.6f : 3f;
                float maxCoast = pass == 0 ? map.Params.BeachWidth * 2.2f : 80f;
                float maxSlope = pass == 0 ? 9f : 25f;
                for (int z = 0; z < n; z += step)
                    for (int x = 0; x < n; x += step)
                    {
                        int i = f.Index(x, z);
                        if (f.Region[i] != 1) continue;
                        float c = f.Coast[i];
                        if (c < minCoast || c > maxCoast) continue;
                        var w = f.CellToWorld(x, z);
                        if (w.y < 0.4f || w.y > 6f) continue;
                        if (f.SampleSlope(w.x, w.z) > maxSlope) continue;
                        float score = w.z + Math.Abs(w.x) * 0.25f;
                        if (score >= bestScore) continue;
                        bestScore = score;
                        bx = x;
                        bz = z;
                    }
            }
            if (bx < 0)
            {
                // 큰 섬이 아예 없으면 가운데에서 시작합니다(설정이 이상한 경우).
                map.CampPosition = new Vector3(0f, Math.Max(0.5f, f.SampleHeight(0f, 0f)), 0f);
                map.SpawnPosition = map.CampPosition + Vector3.up;
                return;
            }

            var camp = f.CellToWorld(bx, bz);
            // 바다 방향 = 해안 거리가 줄어드는 방향
            float d = 4f;
            var toSea = new Vector2(
                f.SampleCoast(camp.x - d, camp.z) - f.SampleCoast(camp.x + d, camp.z),
                f.SampleCoast(camp.x, camp.z - d) - f.SampleCoast(camp.x, camp.z + d));
            if (toSea.sqrMagnitude < 1e-4f) toSea = new Vector2(0f, -1f);
            toSea.Normalize();

            float campY = Math.Max(camp.y, 0.9f);
            Flatten(f, camp.x, camp.z, campY, 9f, 16f);
            map.CampPosition = new Vector3(camp.x, campY, camp.z);
            map.CampYaw = (float)(Math.Atan2(toSea.x, toSea.y) * (180.0 / Math.PI));
            var spawn = new Vector3(camp.x + toSea.x * 4f, 0f, camp.z + toSea.y * 4f);
            spawn.y = f.SampleHeight(spawn.x, spawn.z);
            map.SpawnPosition = spawn;
        }

        internal static void Flatten(IslandHeightField f, float cx, float cz, float y, float inner, float outer)
        {
            int n = f.Resolution;
            int r = (int)Math.Ceiling(outer / f.Cell) + 1;
            int ix = (int)Math.Round((cx - f.Origin) / f.Cell), iz = (int)Math.Round((cz - f.Origin) / f.Cell);
            for (int z = Math.Max(0, iz - r); z <= Math.Min(n - 1, iz + r); z++)
                for (int x = Math.Max(0, ix - r); x <= Math.Min(n - 1, ix + r); x++)
                {
                    int i = f.Index(x, z);
                    if (f.Coast[i] <= 0f) continue;
                    float dx = f.Origin + x * f.Cell - cx, dz = f.Origin + z * f.Cell - cz;
                    float dist = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (dist >= outer) continue;
                    float w = 1f - IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((dist - inner) / (outer - inner)));
                    // 물가 쪽은 평탄화를 줄여 원래 해변 경사를 남깁니다. 땅 칸만 올리면 물가에 칸 모양 계단 턱이 생깁니다.
                    w *= IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((f.Coast[i] - 3f) / 9f));
                    f.Heights[i] += (y - f.Heights[i]) * w;
                }
        }

        // ---------------- 나무·바위 배치 ----------------

        private sealed class Occupancy
        {
            private const float CellSize = 1f;
            private readonly bool[] _cells;
            private readonly int _n;
            private readonly float _origin;

            public Occupancy(float size)
            {
                _n = (int)Math.Ceiling(size / CellSize) + 1;
                _cells = new bool[_n * _n];
                _origin = -size * 0.5f;
            }

            /// <summary>이미 차 있어도 차지합니다(필수 구조물 자리).</summary>
            public void Claim(float x, float z, float radius)
            {
                int r = Math.Max(0, (int)Math.Ceiling(radius / CellSize));
                int cx = (int)((x - _origin) / CellSize), cz = (int)((z - _origin) / CellSize);
                for (int j = cz - r; j <= cz + r; j++)
                    for (int i = cx - r; i <= cx + r; i++)
                    {
                        if (i < 0 || j < 0 || i >= _n || j >= _n) continue;
                        float dx = i - cx, dz = j - cz;
                        if (dx * dx + dz * dz <= r * r + 0.5f) _cells[j * _n + i] = true;
                    }
            }

            public bool TryClaim(float x, float z, float radius)
            {
                int r = Math.Max(0, (int)Math.Ceiling(radius / CellSize));
                int cx = (int)((x - _origin) / CellSize), cz = (int)((z - _origin) / CellSize);
                for (int pass = 0; pass < 2; pass++)
                    for (int j = cz - r; j <= cz + r; j++)
                        for (int i = cx - r; i <= cx + r; i++)
                        {
                            if (i < 0 || j < 0 || i >= _n || j >= _n) continue;
                            float dx = i - cx, dz = j - cz;
                            if (dx * dx + dz * dz > r * r + 0.5f) continue;
                            int k = j * _n + i;
                            if (pass == 0 && _cells[k]) return false;
                            if (pass == 1) _cells[k] = true;
                        }
                return true;
            }
        }

        private static void Scatter(IslandMap map)
        {
            var f = map.Field;
            var p = map.Params;
            var occupancy = new Occupancy(f.Size);
            float half = f.Size * 0.5f;
            int nextId = 0;
            var rules = map.Rules.Scatter;
            // 필수 구조물 자리에는 나무·바위를 두지 않습니다.
            foreach (var l in map.Landmarks)
            {
                float clear = LandmarkClearRadius(l);
                if (clear > 0f) occupancy.Claim(l.Position.x, l.Position.z, clear);
            }
            // 돌산이 가장 크므로 먼저 자리를 잡습니다.
            IslandRockFormations.Build(map, occupancy.TryClaim, (rule, position, rotation, scale) =>
                map.Objects.Add(new IslandPlacement { Id = nextId++, Rule = rule, Position = position, Rotation = rotation, Scale = scale }));
            for (int k = 0; k < rules.Length; k++)
            {
                var rule = rules[k];
                if (rule.Formation != IslandFormationPart.None || rule.Spacing <= 0f || rule.Chance <= 0f) continue;
                var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("scatter"), (ulong)k));
                ulong clusterSeed = SeedHash.Combine(map.Seed, SeedHash.Id("cluster"), (ulong)k);
                float density = rule.AsTerrainTree || rule.Radius <= 0.6f ? p.ObjectDensity : p.ObjectDensity;
                float spacing = rule.Spacing / (float)Math.Sqrt(Math.Max(0.05f, density));
                int cells = (int)Math.Ceiling(f.Size / spacing);
                for (int gz = 0; gz < cells; gz++)
                    for (int gx = 0; gx < cells; gx++)
                    {
                        // 칸마다 난수를 같은 개수만큼 뽑아, 앞 칸의 성공 여부가 뒤 칸 결과를 바꾸지 않게 합니다.
                        float jx = rng.NextFloat(), jz = rng.NextFloat(), roll = rng.NextFloat();
                        float yaw = rng.NextFloat() * 360f, scaleT = rng.NextFloat();
                        if (roll >= rule.Chance) continue;
                        float x = -half + (gx + jx) * spacing, z = -half + (gz + jz) * spacing;
                        if (!f.Contains(x, z)) continue;
                        float coast = f.SampleCoast(x, z);
                        if (coast < rule.MinCoast || coast > rule.MaxCoast) continue;
                        float y = f.SampleHeight(x, z);
                        if (y < rule.MinHeight || y > rule.MaxHeight) continue;
                        if (rule.MainIslandOnly && f.SampleRegion(x, z) != 1) continue;
                        float slope = f.SampleSlope(x, z);
                        if (slope < rule.MinSlope || slope > rule.MaxSlope) continue;
                        if (rule.ClusterScale > 0f &&
                            ValueNoise.Fbm(clusterSeed, x / rule.ClusterScale, z / rule.ClusterScale, 2) < rule.ClusterThreshold) continue;
                        float scale = rule.MinScale + (rule.MaxScale - rule.MinScale) * scaleT;
                        float radius = rule.Radius * Math.Max(0.5f, scale);
                        float cdx = x - map.CampPosition.x, cdz = z - map.CampPosition.z;
                        float clear = p.CampClearRadius + radius;
                        if (cdx * cdx + cdz * cdz < clear * clear) continue;
                        if (rule.FitRadius > 0f)
                        {
                            y = IslandRockFormations.MinGround(f, x, z, rule.FitRadius * scale, out float relief);
                            // 높낮이 차가 너무 크면 낮은 쪽에 맞춰도 어색하므로 두지 않습니다.
                            if (relief > rule.FitRadius * 0.6f * scale) continue;
                        }
                        if (!occupancy.TryClaim(x, z, radius)) continue;

                        Vector3 up = Vector3.up;
                        if (rule.AlignToNormal > 0f) up = Vector3.Slerp(Vector3.up, f.SampleNormal(x, z), rule.AlignToNormal);
                        var placement = new IslandPlacement
                        {
                            Id = nextId++,
                            Rule = k,
                            Position = new Vector3(x, y - rule.Sink * scale, z),
                            Rotation = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, yaw, 0f),
                            Scale = scale,
                        };
                        (rule.AsTerrainTree ? map.TerrainTrees : map.Objects).Add(placement);
                    }
            }
        }

        private static float LandmarkClearRadius(in IslandLandmark l)
        {
            switch (l.Kind)
            {
                case IslandLandmarkKind.Plateau: return l.Radius + l.Height / 3f + 3f;
                case IslandLandmarkKind.Cave: return l.Radius + 20f;
                case IslandLandmarkKind.Pond: return l.Radius + 4f;
                case IslandLandmarkKind.BaseSite: return 12f;
                case IslandLandmarkKind.WolfDen:
                case IslandLandmarkKind.BoarDen:
                case IslandLandmarkKind.BigTree: return 6f;
                case IslandLandmarkKind.Ladder:
                case IslandLandmarkKind.Cargo:
                case IslandLandmarkKind.Pilot: return 3f;
                case IslandLandmarkKind.Plane: return 0f;
                default: return 1.5f;
            }
        }

        // ---------------- 동물 서식지 ----------------

        private static void BuildHabitat(IslandMap map)
        {
            var f = map.Field;
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("habitat")));
            const float Step = 14f;
            float half = f.Size * 0.5f;
            int cells = (int)(f.Size / Step);
            for (int gz = 0; gz < cells; gz++)
                for (int gx = 0; gx < cells; gx++)
                {
                    float x = -half + (gx + rng.NextFloat()) * Step, z = -half + (gz + rng.NextFloat()) * Step;
                    if (f.SampleCoast(x, z) < 35f || f.SampleSlope(x, z) > 25f) continue;
                    if (InsideCliffOrCave(map, x, z)) continue;
                    map.Habitat.Add(new Vector3(x, f.SampleHeight(x, z), z));
                }
        }

        // 고원 위와 동굴 안에는 동물이 생기지 않게 합니다(사다리·경사로로만 들어가는 곳).
        private static bool InsideCliffOrCave(IslandMap map, float x, float z)
        {
            foreach (var l in map.Landmarks)
            {
                if (l.Kind != IslandLandmarkKind.Plateau && l.Kind != IslandLandmarkKind.Cave) continue;
                float dx = x - l.Position.x, dz = z - l.Position.z, r = l.Radius + 4f;
                if (dx * dx + dz * dz < r * r) return true;
            }
            return false;
        }

        private static uint Checksum(IslandMap map)
        {
            uint h = 2166136261u;
            void Add(uint v) { h ^= v; h *= 16777619u; }
            var heights = map.Field.Heights;
            for (int i = 0; i < heights.Length; i += 97) Add((uint)BitConverter.SingleToInt32Bits(heights[i]));
            Add((uint)map.Objects.Count);
            Add((uint)map.TerrainTrees.Count);
            foreach (var o in map.Objects) Add((uint)BitConverter.SingleToInt32Bits(o.Position.x + o.Position.z));
            Add((uint)map.Landmarks.Count);
            foreach (var l in map.Landmarks) Add((uint)BitConverter.SingleToInt32Bits(l.Position.x + l.Position.y + l.Position.z));
            return h;
        }
    }
}
