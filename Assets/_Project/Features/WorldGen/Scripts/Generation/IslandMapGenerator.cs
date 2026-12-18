using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 시드 → 섬 데이터(높이, 시작 캠프, 나무·바위 배치, 동물 서식지). Unity 오브젝트를 만들지 않으므로
    /// 호스트·클라이언트가 같은 시드로 각자 불러 같은 결과를 얻습니다.
    /// </summary>
    public static partial class IslandMapGenerator
    {
        /// <summary>생성 규칙이 바뀌어 같은 시드에서 다른 섬이 나오면 올립니다. 저장된 섬과 맞지 않을 때 경고에 씁니다.</summary>
        public const int GenVersion = 29;

        public static IslandMap Generate(ulong seed, IslandShapeParams p, IslandRules rules)
        {
            var map = new IslandMap { Seed = seed, Params = p, Rules = rules };
            map.Field = IslandShapeBuilder.Build(seed, p);
            ChooseCamp(map);
            IslandLandmarks.PlaceBeforeScatter(map);
            Scatter(map);
            IslandLandmarks.PlaceAfterScatter(map);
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
                        // 텐트 자리만 평평하고 주변이 언덕이면 텐트가 언덕 위에 올라앉은 것처럼 보입니다.
                        // 주변이 낮고 고른 곳을 고르도록 둘레 기복을 점수에 넣고, 1차에서는 너무 높은 둔덕은 뺍니다.
                        float rise = RiseAround(f, w.x, w.z, w.y, StartZoneProbe);
                        if (pass == 0 && rise > 4f) continue;
                        float score = w.z + Math.Abs(w.x) * 0.25f + rise * 12f + w.y * 6f;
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
            LevelStartZone(map, camp.x, camp.z, campY, toSea);
            Flatten(f, camp.x, camp.z, campY, 9f, 16f);
            map.CampPosition = new Vector3(camp.x, campY, camp.z);
            map.CampYaw = (float)(Math.Atan2(toSea.x, toSea.y) * (180.0 / Math.PI));
            var spawn = new Vector3(camp.x + toSea.x * 4f, 0f, camp.z + toSea.y * 4f);
            spawn.y = f.SampleHeight(spawn.x, spawn.z);
            map.SpawnPosition = spawn;
        }

        /// <summary>시작 구역 둘레 기복을 볼 반지름, m. 캠프 자리 고를 때 씁니다.</summary>
        private const float StartZoneProbe = 24f;
        /// <summary>언덕을 깎는 시작 구역 반지름, m(노이즈로 흔들림). 거점 터(캠프 안쪽 18m, 반지름 20m)까지 덮습니다.</summary>
        private const float StartZoneLevelRadius = 34f;
        /// <summary>깎은 구역이 원래 지면으로 돌아가는 폭, m. 넓을수록 산자락처럼 완만하게 이어집니다.</summary>
        private const float StartZoneLevelEdge = 26f;
        /// <summary>시작 구역 안에서 허용하는 오르막, m/m(약 2.3도). 완전히 평면이 되지 않고 섬 안쪽으로 아주 조금씩 높아집니다.</summary>
        private const float StartZoneRiseRate = 0.04f;

        /// <summary>둘레(반지름 radius, 그 절반) 중 가장 높은 곳이 y보다 얼마나 높은지.</summary>
        private static float RiseAround(IslandHeightField f, float x, float z, float y, float radius)
        {
            float high = y;
            for (int k = 0; k < 12; k++)
            {
                float a = k * 0.5236f, c = (float)Math.Cos(a), s = (float)Math.Sin(a);
                high = Math.Max(high, f.SampleHeight(x + c * radius, z + s * radius));
                high = Math.Max(high, f.SampleHeight(x + c * radius * 0.5f, z + s * radius * 0.5f));
            }
            return high - y;
        }

        /// <summary>
        /// 시작 구역(텐트·스폰·거점 터 주변)의 언덕을 깎아 낮고 완만하게 만듭니다. 메우지는 않고 깎기만 해서 해변·물가는 그대로 둡니다.
        /// 깎는 범위는 노이즈로 흔든 타원이고, 가장자리는 넓게 S자로 섞어 원래 언덕이 산자락처럼 이어지게 합니다.
        /// 안쪽도 칼로 자른 평면이 되지 않게 섬 안쪽으로 아주 약하게 오르고 작은 기복을 남깁니다.
        /// </summary>
        private static void LevelStartZone(IslandMap map, float campX, float campZ, float campY, Vector2 toSea)
        {
            var f = map.Field;
            ulong shapeSeed = SeedHash.Combine(map.Seed, SeedHash.Id("start-level"));
            ulong bumpSeed = SeedHash.Combine(map.Seed, SeedHash.Id("start-level-bump"));
            // 가운데를 섬 안쪽으로 조금 옮겨 거점 터까지 덮고, 바다 쪽은 해변이라 깎을 것이 거의 없습니다.
            float cx = campX - toSea.x * 8f, cz = campZ - toSea.y * 8f;
            float turn = (float)Math.Atan2(toSea.y, toSea.x);
            const float reach = 115f;
            int n = f.Resolution;
            int r = (int)Math.Ceiling(reach / f.Cell) + 1;
            int ix = (int)Math.Round((cx - f.Origin) / f.Cell), iz = (int)Math.Round((cz - f.Origin) / f.Cell);
            for (int z = Math.Max(0, iz - r); z <= Math.Min(n - 1, iz + r); z++)
                for (int x = Math.Max(0, ix - r); x <= Math.Min(n - 1, ix + r); x++)
                {
                    int i = f.Index(x, z);
                    if (f.Coast[i] <= 0f) continue;
                    float wx = f.Origin + x * f.Cell, wz = f.Origin + z * f.Cell;
                    float dx = wx - cx, dz = wz - cz;
                    float d = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (d >= reach) continue;
                    // 방향마다 반지름을 흔들고 해안과 나란한 쪽으로 조금 늘여 둥근 원이 보이지 않게 합니다.
                    float radius = StartZoneLevelRadius;
                    if (d > 1e-3f)
                    {
                        float u = dx / d, v = dz / d;
                        float along = Math.Abs(u * (float)Math.Cos(turn) + v * (float)Math.Sin(turn));
                        float wobble = ValueNoise.Fbm(shapeSeed, u * 1.7f + 10f, v * 1.7f + 10f, 3);
                        radius *= (1.15f - 0.25f * along) * (1f + 0.25f * wobble);
                    }
                    float m = 1f - IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((d - radius) / StartZoneLevelEdge));
                    // 시작 연못에 필요한 고도는 해변부터 완만하게 확보한다. 물가 둘레에는 흙을 쌓지 않는다.
                    float inland = IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((f.Coast[i] - 12f) / 30f));
                    float fade = 1f - IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((d - 70f) / (reach - 70f)));
                    // 캠프에서 멀어질수록 아주 조금 높아지는 완만한 바닥 + 작은 기복(±0.4m).
                    float cd = (float)Math.Sqrt((wx - campX) * (wx - campX) + (wz - campZ) * (wz - campZ));
                    float floor = campY + Math.Max(0f, cd - 10f) * StartZoneRiseRate
                                  + 0.4f * ValueNoise.Fbm(bumpSeed, wx / 25f, wz / 25f, 2);
                    float h = f.Heights[i];
                    float leveled = h + Math.Min(0f, floor - h) * m;
                    float grade = 1.65f + 2.45f * inland;
                    f.Heights[i] = leveled + Math.Max(0f, grade - leveled) * fade * Math.Min(1f, inland * 4f);
                }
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

            /// <summary>차지하지 않고 비었는지만 봅니다.</summary>
            public bool Taken(float x, float z, float radius)
            {
                int r = Math.Max(0, (int)Math.Ceiling(radius / CellSize));
                int cx = (int)((x - _origin) / CellSize), cz = (int)((z - _origin) / CellSize);
                for (int j = Math.Max(0, cz - r); j <= Math.Min(_n - 1, cz + r); j++)
                    for (int i = Math.Max(0, cx - r); i <= Math.Min(_n - 1, cx + r); i++)
                        if (_cells[j * _n + i]) return true;
                return false;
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
            var zones = new IslandClearZones(map);
            // 필수 구조물 자리에는 나무·바위를 두지 않습니다.
            foreach (var l in map.Landmarks)
            {
                float clear = LandmarkClearRadius(l);
                if (clear > 0f) occupancy.Claim(l.Position.x, l.Position.z, clear);
            }
            foreach (var o in map.Props) occupancy.Claim(o.Position.x, o.Position.z, o.Kind == IslandPropKind.FallenTree ? 5f * o.Scale : 1f);
            if (map.River != null)
                foreach (var r in map.River.Points) occupancy.Claim(r.At.x, r.At.y, r.HalfWidth + 1.4f);
            PlantBushRing(map, occupancy, ref nextId);
            PlaceRiverStones(map, occupancy, ref nextId);
            PlaceSpringStones(map, ref nextId);
            PlantBananas(map, zones, occupancy, ref nextId);
            PlantForest(map, occupancy, ref nextId);
            // 돌산이 가장 크므로 먼저 자리를 잡습니다.
            IslandRockFormations.Build(map, (x, z, radius) => zones.AllowFormation(x, z, radius) && occupancy.TryClaim(x, z, radius), (rule, position, rotation, scale) =>
                map.Objects.Add(new IslandPlacement { Id = nextId++, Rule = rule, Position = position, Rotation = rotation, Scale = scale }));
            bool treesPlanted = false;
            for (int k = 0; k < rules.Length; k++)
            {
                var rule = rules[k];
                // 나무는 종류마다 따로 뿌리지 않고, 첫 나무 규칙 차례에 구역 비율대로 한꺼번에 심습니다.
                if (k < map.Rules.Species.Length && map.Rules.Species[k] != IslandTreeSpecies.None)
                {
                    if (!treesPlanted) PlantTrees(map, zones, occupancy, ref nextId);
                    treesPlanted = true;
                    continue;
                }
                if (rule.Formation != IslandFormationPart.None || rule.Spacing <= 0f || rule.Chance <= 0f) continue;
                var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("scatter"), (ulong)k));
                ulong clusterSeed = SeedHash.Combine(map.Seed, SeedHash.Id("cluster"), (ulong)k);
                float density = p.ObjectDensity;
                var kind = k < map.Rules.Kinds.Length ? map.Rules.Kinds[k] : IslandScatterKind.Other;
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
                        if (!zones.Allow(kind, x, z, radius)) continue;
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

        /// <summary>나무를 심는 격자 간격(m)과, 칸마다 심을 확률·무리 문턱(바닷가 / 나머지).</summary>
        private const float TreeStep = 9f, CoastTreeChance = 0.8f, CoastTreeThreshold = -0.25f, InlandTreeChance = 0.45f, InlandTreeThreshold = -0.05f;

        /// <summary>
        /// 산 숲을 뺀 섬 전체의 나무. 자리를 먼저 정하고 구역 비율(IslandTreeZones)로 종류를 골라야 종류마다 간격이 달라도 비율이 지켜집니다.
        /// 높이·경사·크기는 고른 종류의 프로필 규칙을 따릅니다.
        /// </summary>
        private static void PlantTrees(IslandMap map, IslandClearZones clear, Occupancy occupancy, ref int nextId)
        {
            var f = map.Field;
            var zones = new IslandTreeZones(map);
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("trees")));
            ulong clusterSeed = SeedHash.Combine(map.Seed, SeedHash.Id("tree-cluster"));
            float half = f.Size * 0.5f, step = TreeStep / (float)Math.Sqrt(Math.Max(0.05f, map.Params.ObjectDensity));
            int cells = (int)Math.Ceiling(f.Size / step);
            for (int gz = 0; gz < cells; gz++)
                for (int gx = 0; gx < cells; gx++)
                {
                    // 칸마다 난수를 같은 개수만큼 뽑습니다(흩뿌리기와 같은 이유).
                    float jx = rng.NextFloat(), jz = rng.NextFloat(), roll = rng.NextFloat(), pick = rng.NextFloat();
                    float yaw = rng.NextFloat() * 360f, scaleT = rng.NextFloat();
                    float x = -half + (gx + jx) * step, z = -half + (gz + jz) * step;
                    if (!f.Contains(x, z) || f.SampleCoast(x, z) <= 0f) continue;
                    bool coast = zones.OnCoast(x, z);
                    if (roll >= (coast ? CoastTreeChance : InlandTreeChance)) continue;
                    if (ValueNoise.Fbm(clusterSeed, x / 90f, z / 90f, 2) < (coast ? CoastTreeThreshold : InlandTreeThreshold)) continue;
                    int k = Array.IndexOf(map.Rules.Species, zones.Choose(x, z, pick));
                    if (k < 0) continue;
                    var rule = map.Rules.Scatter[k];
                    float shore = f.SampleCoast(x, z), y = f.SampleHeight(x, z), slope = f.SampleSlope(x, z);
                    if (shore < rule.MinCoast || shore > rule.MaxCoast || y < rule.MinHeight || y > rule.MaxHeight || slope < rule.MinSlope || slope > rule.MaxSlope) continue;
                    float scale = rule.MinScale + (rule.MaxScale - rule.MinScale) * scaleT, radius = rule.Radius * Math.Max(0.5f, scale);
                    float cdx = x - map.CampPosition.x, cdz = z - map.CampPosition.z, camp = map.Params.CampClearRadius + radius;
                    if (cdx * cdx + cdz * cdz < camp * camp) continue;
                    if (!clear.Allow(IslandScatterKind.Tree, x, z, radius) || !occupancy.TryClaim(x, z, radius)) continue;
                    map.Objects.Add(new IslandPlacement
                    {
                        Id = nextId++, Rule = k, Position = new Vector3(x, y - rule.Sink * scale, z), Rotation = Quaternion.Euler(0f, yaw, 0f), Scale = scale,
                    });
                }
        }

        /// <summary>
        /// 멧돼지 서식지의 열매 덤불 고리(L01 5-1). 섬에 나는 덤불 종류를 섞어 촘촘히 심고, 짐승 길은 비웁니다.
        /// </summary>
        private static void PlantBushRing(IslandMap map, Occupancy occupancy, ref int nextId)
        {
            var bushes = new List<int>();
            for (int k = 0; k < map.Rules.Kinds.Length; k++)
                if (map.Rules.Kinds[k] == IslandScatterKind.Bush) bushes.Add(k);
            if (bushes.Count == 0) return;
            var f = map.Field;
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("bush-ring")));
            const float Step = 3.4f, Inner = IslandClearZones.BushRingInner, Outer = IslandClearZones.BushRingOuter;
            foreach (var l in map.Landmarks)
            {
                if (l.Kind != IslandLandmarkKind.BoarHabitat) continue;
                for (float dz = -Outer; dz <= Outer; dz += Step)
                    for (float dx = -Outer; dx <= Outer; dx += Step)
                    {
                        float px = dx + rng.Range(-1.2f, 1.2f), pz = dz + rng.Range(-1.2f, 1.2f);
                        int k = bushes[rng.Range(0, bushes.Count)];
                        float scaleT = rng.NextFloat(), yaw = rng.Range(0f, 360f), roll = rng.NextFloat();
                        float d = (float)Math.Sqrt(px * px + pz * pz), x = l.Position.x + px, z = l.Position.z + pz;
                        if (d < Inner || d > Outer || roll > 0.85f || OnTrail(map, x, z)) continue;
                        var rule = map.Rules.Scatter[k];
                        float scale = rule.MinScale + (rule.MaxScale - rule.MinScale) * scaleT;
                        if (!occupancy.TryClaim(x, z, Math.Min(1.4f, rule.Radius * scale))) continue;
                        map.TerrainTrees.Add(new IslandPlacement
                        {
                            Id = nextId++,
                            Rule = k,
                            Position = new Vector3(x, f.SampleHeight(x, z) - rule.Sink * scale, z),
                            Rotation = Quaternion.Euler(0f, yaw, 0f),
                            Scale = scale,
                        });
                    }
            }
        }

        // 샘 웅덩이 뒤쪽을 두른 바위: (맨 뒤에서 돌아간 각도, 웅덩이 가에서 떨어진 거리 m, 크기). 앞쪽은 물가 바위가 이어 준다.
        private static readonly (float Turn, float Away, float Scale)[] SpringRocks =
        {
            (6f, 2.8f, 1.7f), (-30f, 2.7f, 1.8f), (40f, 2.6f, 1.4f), (-62f, 2.4f, 1.2f), (74f, 2.5f, 1.3f),
            (-4f, 0.7f, 1.3f), (-21f, 0.8f, 1.7f), (17f, 0.6f, 1f), (34f, 0.8f, 1.6f), (-43f, 0.6f, 1.1f), (54f, 0.6f, 1.2f), (-64f, 0.7f, 1.4f), (73f, 0.5f, 0.8f), (-84f, 0.5f, 0.9f),
        };

        // 물가와 물속의 바위. 물살이 급한 산 쪽에 더 많고, 샘은 큰 바위로 둘러싼다. 손바닥만 한 자갈은 그리기 쪽(IslandWorld.River)이 깐다.
        private static void PlaceRiverStones(IslandMap map, Occupancy occupancy, ref int nextId)
        {
            int rule = Array.FindIndex(map.Rules.Scatter, r => r.Formation == IslandFormationPart.Boulder);
            if (map.River == null || rule < 0) return;
            var points = map.River.Points;
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("river-stones")));
            int id = nextId;

            // 샘: 웅덩이 뒤쪽에 큰 바위를 겹쳐 두르고 앞(흐르는 쪽)만 튼다.
            var down = (points[2].At - points[0].At).normalized;
            float pool = points[0].Surface;
            foreach (var (turn, away, scale) in SpringRocks)
            {
                float a = (turn + rng.Range(-6f, 6f)) * Mathf.Deg2Rad, cos = (float)Math.Cos(a), sin = (float)Math.Sin(a), size = scale * rng.Range(0.88f, 1.12f);
                var at = points[0].At + new Vector2(-down.x * cos + down.y * sin, -down.x * sin - down.y * cos) * (points[0].HalfWidth + away + rng.Range(-0.15f, 0.15f));
                // 가파른 벽에 파묻히지 않게 그 자리 땅 위에 얹는다.
                float ground = map.Field.SampleHeight(at.x, at.y);
                PutAt(at, Math.Max(ground, pool - 0.1f) - 0.2f * size, size);
            }
            for (int i = 1; i < points.Count - 6; i++)
            {
                var flow = (points[i + 1].At - points[i - 1].At).normalized;
                var across = new Vector2(-flow.y, flow.x);
                float steep = Math.Min(1f, (points[i - 1].Surface - points[i + 1].Surface) / 2.5f);
                for (int side = -1; side <= 1; side += 2)
                {
                    float chance = 0.34f + 0.4f * steep + 0.2f * Math.Max(0f, side * points[i].Bend);
                    while (rng.NextFloat() < chance)
                    {
                        chance *= 0.6f;
                        float size = rng.NextFloat();
                        Put(points[i].At + flow * rng.Range(-1f, 1f) + across * (side * (points[i].HalfWidth + rng.Range(-0.5f, 2.2f))), 0.25f + 1.25f * size * size * size + 0.3f * steep);
                    }
                }
                // 큰 폭포의 턱과 발치에만 바위를 흩어 물이 바위 사이로 갈라져 떨어지게 한다.
                if (points[i].Drop > 0.35f)
                    for (int row = 0; row < 2; row++)
                        for (float s = -points[i].HalfWidth - 1.6f; s <= points[i].HalfWidth + 1.6f; s += rng.Range(0.8f, 1.5f))
                        {
                            bool middle = Math.Abs(s) < points[i].HalfWidth * 0.7f;
                            if (rng.NextFloat() < (middle ? 0.75f : 0.4f)) continue;
                            Put(points[i].At + flow * (row == 0 ? rng.Range(-1.2f, 1.2f) : rng.Range(1.4f, 3.6f)) + across * s, (middle ? 0.6f : 0.95f) * rng.Range(0.7f, 1.35f));
                        }
                // 강바닥에 잠기거나 반쯤 드러난 돌. 폭이 넓을수록 여러 개가 흩어진다.
                for (float left = points[i].HalfWidth * 0.2f; left > 0f; left -= 1f)
                {
                    if (rng.NextFloat() > left) continue;
                    float size = rng.NextFloat();
                    Put(points[i].At + flow * rng.Range(-1f, 1f) + across * (points[i].HalfWidth * rng.Range(-0.9f, 0.9f)), 0.22f + 0.5f * size * size);
                }
                // 물 위로 드러난 바위. 물길을 막지 않게 가운데는 비운다.
                if (rng.NextFloat() < 0.1f + 0.8f * steep)
                    Put(points[i].At + across * (points[i].HalfWidth * rng.Range(0.35f, 0.85f) * (rng.NextFloat() < 0.5f ? -1f : 1f)), rng.Range(0.45f, 1.1f));
            }
            nextId = id;

            // 비탈에서는 아래쪽이 뜨지 않게 낮은 쪽 땅에 맞춘다.
            void Put(Vector2 at, float scale) =>
                PutAt(at, Mathf.Lerp(map.Field.SampleHeight(at.x, at.y), IslandRockFormations.MinGround(map.Field, at.x, at.y, 0.8f * scale, out _), 0.6f) - 0.15f * scale, scale);

            void PutAt(Vector2 at, float y, float scale)
            {
                occupancy.Claim(at.x, at.y, 1.2f * scale);
                map.Objects.Add(new IslandPlacement
                {
                    Id = id++, Rule = rule,
                    Position = new Vector3(at.x, y, at.y),
                    Rotation = Quaternion.Euler(rng.Range(-18f, 18f), rng.Range(0f, 360f), 0f), Scale = scale,
                });
            }
        }

        /// <summary>바위틈 샘 둘레의 바위. 길 쪽(시작 위치 방향) 한쪽은 물을 뜨러 다가갈 수 있게 틉니다.</summary>
        private static void PlaceSpringStones(IslandMap map, ref int nextId)
        {
            int rule = Array.FindIndex(map.Rules.Scatter, r => r.Formation == IslandFormationPart.Boulder);
            if (rule < 0) return;
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("rock-spring-stones")));
            foreach (var l in map.Landmarks)
            {
                if (l.Kind != IslandLandmarkKind.BananaSpring) continue;
                float open = (float)Math.Atan2(map.CampPosition.z - l.Position.z, map.CampPosition.x - l.Position.x);
                for (int k = 0; k < 11; k++)
                {
                    // 뒤로 갈수록 큰 바위가 겹친다.
                    float turn = 0.75f + k * (6.2832f - 1.5f) / 10f, back = 0.5f - 0.5f * (float)Math.Cos(turn);
                    float a = open + turn + rng.Range(-0.12f, 0.12f), size = (0.5f + 0.95f * back) * rng.Range(0.8f, 1.2f), r = IslandLandmarks.SpringRadius + 0.35f + 0.75f * size;
                    float x = l.Position.x + (float)Math.Cos(a) * r, z = l.Position.z + (float)Math.Sin(a) * r;
                    float y = IslandRockFormations.MinGround(map.Field, x, z, 0.6f * size, out _);
                    map.Objects.Add(new IslandPlacement
                    {
                        Id = nextId++, Rule = rule, Scale = size, Position = new Vector3(x, Math.Max(y, l.Position.y - 0.1f) + 0.12f * size, z),
                        Rotation = Quaternion.Euler(rng.Range(-28f, 28f), rng.Range(0f, 360f), rng.Range(-14f, 14f)),
                    });
                }
            }
        }

        /// <summary>
        /// 높은 산의 빽빽한 숲. 참나무(벨 수 있음)만 촘촘히 심고 사이를 덤불로 메웁니다.
        /// 경사 조건이 있는 일반 배치로는 비탈이 비어서 따로 심습니다.
        /// </summary>
        private static void PlantForest(IslandMap map, Occupancy occupancy, ref int nextId)
        {
            var m = map.Mountain;
            if (m == null) return;
            var trees = new List<int>();
            var bushes = new List<int>();
            for (int k = 0; k < map.Rules.Kinds.Length; k++)
                if (k < map.Rules.Species.Length && map.Rules.Species[k] == IslandTreeSpecies.Oak) trees.Add(k);
                else if (map.Rules.Kinds[k] == IslandScatterKind.Bush) bushes.Add(k);
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("forest")));
            Plant(trees, ForestTreeStep, 0.94f, 1.6f, map.Objects, ref nextId);
            Plant(bushes, ForestBushStep, 0.6f, 1f, map.TerrainTrees, ref nextId);

            void Plant(List<int> kinds, float step, float chance, float room, List<IslandPlacement> to, ref int id)
            {
                if (kinds.Count == 0) return;
                for (float dz = -m.MaxReach; dz <= m.MaxReach; dz += step)
                    for (float dx = -m.MaxReach; dx <= m.MaxReach; dx += step)
                    {
                        float px = dx + rng.Range(-0.42f, 0.42f) * step, pz = dz + rng.Range(-0.42f, 0.42f) * step;
                        int k = kinds[rng.Range(0, kinds.Count)];
                        float scaleT = rng.NextFloat(), yaw = rng.Range(0f, 360f), roll = rng.NextFloat();
                        float x = m.Center.x + px, z = m.Center.y + pz, t = m.Out(x, z);
                        // 산자락 끝에서는 성겨지며 둘레 숲과 이어지고, 꼭대기는 둘러볼 수 있게 조금 튼다.
                        if (t >= 1f || roll > chance * Math.Min(1f, (1f - t) * 6f)) continue;
                        if (px * px + pz * pz < ForestSummitClearing * ForestSummitClearing) continue;
                        if (map.Field.SampleSlope(x, z) > ForestMaxSlope || !occupancy.TryClaim(x, z, room)) continue;
                        var rule = map.Rules.Scatter[k];
                        float scale = rule.MinScale + (rule.MaxScale - rule.MinScale) * (0.25f + 0.75f * scaleT);
                        // 비탈 아래쪽 밑동이 뜨지 않게 둘레의 낮은 땅에 맞춘다.
                        float y = IslandRockFormations.MinGround(map.Field, x, z, 0.5f, out _);
                        to.Add(new IslandPlacement
                        {
                            Id = id++, Rule = k, Position = new Vector3(x, y - rule.Sink * scale, z), Rotation = Quaternion.Euler(0f, yaw, 0f), Scale = scale,
                        });
                    }
            }
        }

        /// <summary>산 숲의 나무·덤불 간격, 꼭대기 빈터 반지름(m), 나무가 서는 가장 가파른 경사(도).</summary>
        private const float ForestTreeStep = 5f, ForestBushStep = 4.5f, ForestSummitClearing = IslandLandmarks.SummitBald + 2f, ForestMaxSlope = 48f;

        private static bool OnTrail(IslandMap map, float x, float z)
        {
            const float Width = 2.5f;
            foreach (var m in map.GroundMarks)
            {
                if (m.Kind != IslandGroundKind.Trail) continue;
                float dx = m.Center.x - x, dz = m.Center.y - z;
                if (dx * dx + dz * dz < Width * Width) return true;
            }
            return false;
        }

        private static float LandmarkClearRadius(in IslandLandmark l)
        {
            switch (l.Kind)
            {
                // 절벽 고원 모델: 긴 쪽 반지름(25m)에 둘레 여유. 나무가 벽에 기대 계단이 되거나 윗면을 뚫지 않게 합니다.
                case IslandLandmarkKind.Plateau: return l.Radius + 6f;
                case IslandLandmarkKind.WolfDen: return l.Radius + 5f;
                case IslandLandmarkKind.RamRock: return IslandLandmarks.RamRockClearing + 1f;
                case IslandLandmarkKind.MudWallow: return l.Radius + 1f;
                case IslandLandmarkKind.Cave: return l.Radius + 5f;
                // 서식지는 숲 그대로 둡니다(안의 연못·연료통은 따로 비움).
                case IslandLandmarkKind.BoarHabitat:
                case IslandLandmarkKind.River:
                case IslandLandmarkKind.WolfHabitat: return 0f;
                // 정상은 나무도 바위도 없는 민둥 봉우리.
                case IslandLandmarkKind.Mountain: return IslandLandmarks.SummitBald;
                case IslandLandmarkKind.Pond: return l.Radius + 2f;
                case IslandLandmarkKind.CargoPile: return IslandLandmarks.PileRadius + 2f;
                case IslandLandmarkKind.BananaSpring: return IslandLandmarks.SpringRadius + 3f;
                // 풀만 자라는 트인 땅이라 멀리서도 사냥감이 보인다.
                case IslandLandmarkKind.GameMeadow: return IslandLandmarks.MeadowRadius;
                case IslandLandmarkKind.BaseSite: return 12f;
                case IslandLandmarkKind.BigTree: return IslandLandmarks.TreeClearing;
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
                    // 절벽 고원·바위 굴·큰 나무 모델 밑에는 동물이 생기지 않게 합니다(모델 안에 갇힘).
                    if (UnderModel(map, x, z) || map.River != null && map.River.Near(x, z, 1f, out _, out _)) continue;
                    map.Habitat.Add(new Vector3(x, f.SampleHeight(x, z), z));
                }
        }

        private static bool UnderModel(IslandMap map, float x, float z)
        {
            foreach (var l in map.Landmarks)
            {
                float r;
                switch (l.Kind)
                {
                    case IslandLandmarkKind.Plateau: r = l.Radius + 3f; break;
                    case IslandLandmarkKind.Pond: r = l.Radius; break;
                    case IslandLandmarkKind.Cave:
                    case IslandLandmarkKind.WolfDen: r = l.Radius + 2f; break;
                    case IslandLandmarkKind.RamRock:
                    case IslandLandmarkKind.BigTree: r = 8f; break;
                    default: continue;
                }
                float dx = x - l.Position.x, dz = z - l.Position.z;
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
            Add((uint)map.Props.Count);
            foreach (var o in map.Props) Add((uint)BitConverter.SingleToInt32Bits(o.Position.x + o.Position.z));
            if (map.River != null)
                foreach (var r in map.River.Points) Add((uint)BitConverter.SingleToInt32Bits(r.At.x + r.Surface + r.At.y));
            Add((uint)map.Landmarks.Count);
            foreach (var l in map.Landmarks) Add((uint)BitConverter.SingleToInt32Bits(l.Position.x + l.Position.y + l.Position.z));
            return h;
        }
    }
}
