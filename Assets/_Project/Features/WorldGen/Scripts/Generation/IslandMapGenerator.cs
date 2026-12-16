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
    public static class IslandMapGenerator
    {
        /// <summary>생성 규칙이 바뀌어 같은 시드에서 다른 섬이 나오면 올립니다. 저장된 섬과 맞지 않을 때 경고에 씁니다.</summary>
        public const int GenVersion = 21;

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
            PlantBushRing(map, occupancy, ref nextId);
            // 돌산이 가장 크므로 먼저 자리를 잡습니다.
            IslandRockFormations.Build(map, (x, z, radius) => zones.AllowFormation(x, z, radius) && occupancy.TryClaim(x, z, radius), (rule, position, rotation, scale) =>
                map.Objects.Add(new IslandPlacement { Id = nextId++, Rule = rule, Position = position, Rotation = rotation, Scale = scale }));
            for (int k = 0; k < rules.Length; k++)
            {
                var rule = rules[k];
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
                case IslandLandmarkKind.WolfHabitat: return 0f;
                case IslandLandmarkKind.Pond: return l.Radius + 2f;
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
                    if (UnderModel(map, x, z)) continue;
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
            Add((uint)map.Landmarks.Count);
            foreach (var l in map.Landmarks) Add((uint)BitConverter.SingleToInt32Bits(l.Position.x + l.Position.y + l.Position.z));
            return h;
        }
    }
}
