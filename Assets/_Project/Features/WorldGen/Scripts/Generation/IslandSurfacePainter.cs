using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ProjectCE.Shared.Procedural;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 지면 텍스처(스플랫맵) 계산. 데모 섬 분석값을 따릅니다:
    /// 깊은 바다 = 해저 모래, 얕은 바다 = 수중 모래, 해변 = 해변 모래(군데군데 조개 모래), 땅 = 풀 두 종류 섞기, 비탈 = 진흙/바위.
    /// 결과 배열은 TerrainData.SetAlphamaps 형식 [z, x, layer]입니다.
    /// </summary>
    public static class IslandSurfacePainter
    {
        public static float[,,] Paint(IslandMap map, int resolution)
        {
            var f = map.Field;
            var roles = map.Rules.Surface;
            int layers = Math.Max(1, map.Rules.LayerCount);
            var alpha = new float[resolution, resolution, layers];
            ulong grassSeed = SeedHash.Combine(map.Seed, SeedHash.Id("surface-grass"));
            ulong shellSeed = SeedHash.Combine(map.Seed, SeedHash.Id("surface-shells"));
            ulong mudSeed = SeedHash.Combine(map.Seed, SeedHash.Id("surface-mud"));
            float beachWidth = map.Params.BeachWidth;
            float beachHeight = map.Params.BeachHeight;
            var w = new float[8];

            for (int zi = 0; zi < resolution; zi++)
            {
                float z = f.Origin + (zi + 0.5f) * f.Size / resolution;
                for (int xi = 0; xi < resolution; xi++)
                {
                    float x = f.Origin + (xi + 0.5f) * f.Size / resolution;
                    Array.Clear(w, 0, w.Length);
                    float y = f.SampleHeight(x, z);
                    float coast = f.SampleCoast(x, z);

                    if (coast <= 0f)
                    {
                        float shallow = IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((y + 7f) / 6f));
                        float shore = IslandShapeBuilder.Saturate((coast + 4f) / 4f);
                        w[1] = shore;                              // 물가 = 해변 모래
                        w[3] = shallow * (1f - shore);             // 얕은 물
                        w[0] = (1f - shallow) * (1f - shore);      // 깊은 바다
                    }
                    else
                    {
                        float slope = f.SampleSlope(x, z);
                        float beach = 1f - IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((coast - beachWidth * 0.7f) / (beachWidth * 0.6f)));
                        beach *= 1f - IslandShapeBuilder.Saturate((y - beachHeight - 1f) / 2f);
                        float shells = beach * IslandShapeBuilder.Saturate((IslandShapeBuilder.N01(ValueNoise.Fbm(shellSeed, x / 25f, z / 25f, 2)) - 0.6f) / 0.1f);
                        float grass = 1f - beach;
                        // Grass02는 모래가 비치는 풀이라 해변에서 풀밭으로 넘어가는 띠에만, 흙은 가파른 곳과 드문 흙길에만 옅게 씁니다.
                        float edge = coast + 5f * ValueNoise.Fbm(grassSeed, x / 22f, z / 22f, 2);
                        float alt = 1f - IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((edge - beachWidth * 1.1f) / (beachWidth * 0.7f)));
                        float steep = IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((slope - 36f) / 12f));
                        float bare = IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((IslandShapeBuilder.N01(1.4f * ValueNoise.Fbm(mudSeed, x / 70f, z / 70f, 2)) - 0.8f) / 0.15f));
                        float mud = Math.Max(0.6f * steep, 0.5f * bare) * (1f - alt);
                        w[1] = beach - shells;
                        w[2] = shells;
                        w[7] = grass * alt;
                        w[6] = grass * (1f - alt) * (1f - mud);
                        w[5] = grass * (1f - alt) * mud;
                    }

                    Write(alpha, zi, xi, roles.SeaFloor, w[0], roles);
                    Write(alpha, zi, xi, roles.Beach, w[1], roles);
                    Write(alpha, zi, xi, roles.Shells, w[2], roles);
                    Write(alpha, zi, xi, roles.Shallow, w[3], roles);
                    Write(alpha, zi, xi, roles.Mud, w[4], roles);
                    Write(alpha, zi, xi, roles.Rock, w[5], roles);
                    Write(alpha, zi, xi, roles.Grass, w[6], roles);
                    Write(alpha, zi, xi, roles.GrassAlt, w[7], roles);

                    float sum = 0f;
                    for (int l = 0; l < layers; l++) sum += alpha[zi, xi, l];
                    if (sum <= 1e-5f) alpha[zi, xi, 0] = 1f;
                    else for (int l = 0; l < layers; l++) alpha[zi, xi, l] /= sum;
                }
            }
            ForMarkCells(map, resolution, (zi, xi, strength, kind) =>
            {
                for (int l = 0; l < layers; l++) alpha[zi, xi, l] *= 1f - strength;
                // 마른 물길은 모래와 자갈, 짐승 길과 파헤친 땅은 흙.
                bool channel = kind == IslandGroundKind.DryChannel;
                // 강가 자갈밭은 모래 섞인 흙.
                if (kind == IslandGroundKind.Riverbed)
                {
                    Write(alpha, zi, xi, roles.Shells, strength * .4f, roles);
                    Write(alpha, zi, xi, roles.Mud, strength * .6f, roles);
                    return;
                }
                Write(alpha, zi, xi, channel ? roles.Shells : roles.Mud, strength * (channel ? .35f : .6f), roles);
                Write(alpha, zi, xi, roles.Rock, strength * (channel ? .65f : .4f), roles);
            });
            // 자갈밭 자국은 굽이 안쪽으로 치우쳐 바깥쪽 물가가 비므로, 실제 물가 선을 따라 풀을 걷어 내고 자갈 바닥을 칠한다.
            ForRiverCells(map, resolution, (zi, xi, edge, cell) =>
            {
                float patch = ValueNoise.Fbm(mudSeed, xi * cell * .35f, zi * cell * .35f, 2);
                float blend = IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((1.5f + patch * .9f + cell * .5f - edge) / 1.1f));
                if (blend <= 0f) return;
                // 물속으로 들어갈수록 모래가 줄고 젖은 흙이 는다. 바위 레이어는 이끼 낀 초록빛이라 물속에 쓰지 않는다.
                float mud = IslandShapeBuilder.Saturate(.45f + .25f * IslandShapeBuilder.Saturate(-edge / 2f) + .5f * patch);
                for (int l = 0; l < layers; l++) alpha[zi, xi, l] *= 1f - blend;
                Write(alpha, zi, xi, roles.Shells, blend * (1f - mud), roles);
                Write(alpha, zi, xi, roles.Mud, blend * mud, roles);
            });
            ForPondCells(map, resolution, (zi, xi, edge, cell) =>
            {
                float blend = IslandShapeBuilder.Saturate((edge + 1.35f + cell) / .75f);
                if (blend <= 0f) return;
                float sand = .14f + .49f * IslandShapeBuilder.Saturate(1f - edge / 3f);
                float mud = .5f + .35f * ValueNoise.Fbm(mudSeed, xi * cell * .6f, zi * cell * .6f, 2);
                for (int l = 0; l < layers; l++) alpha[zi, xi, l] *= 1f - blend;
                Write(alpha, zi, xi, roles.Shallow, blend * sand, roles);
                Write(alpha, zi, xi, roles.Mud, blend * (1f - sand) * mud, roles);
                Write(alpha, zi, xi, roles.Rock, blend * (1f - sand) * (1f - mud), roles);
            });
            return alpha;
        }

        /// <summary>지면 자국이 덮는 칸마다 (z, x, 세기, 종류). 겹친 자국은 가장 센 값 하나만 넘깁니다(점을 이어 찍은 길이 얼룩지지 않게).</summary>
        internal static void ForMarkCells(IslandMap map, int res, Action<int, int, float, IslandGroundKind> apply)
        {
            float cell = map.Field.Size / res, origin = map.Field.Origin + cell * .5f;
            var strongest = new Dictionary<int, (float Strength, IslandGroundKind Kind)>();
            foreach (var m in map.GroundMarks)
            {
                // 격자보다 좁은 길도 끊기지 않게 가장자리를 한 칸만큼 부드럽게 푼다.
                float reach = m.Radius + cell;
                int x0 = Math.Max(0, (int)Math.Floor((m.Center.x - reach - origin) / cell)), x1 = Math.Min(res - 1, (int)Math.Ceiling((m.Center.x + reach - origin) / cell));
                int z0 = Math.Max(0, (int)Math.Floor((m.Center.y - reach - origin) / cell)), z1 = Math.Min(res - 1, (int)Math.Ceiling((m.Center.y + reach - origin) / cell));
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = origin + x * cell - m.Center.x, dz = origin + z * cell - m.Center.y;
                        float s = m.Strength * IslandShapeBuilder.Saturate((reach - (float)Math.Sqrt(dx * dx + dz * dz)) / (cell + m.Radius * .4f));
                        if (s <= .02f) continue;
                        int k = z * res + x;
                        if (!strongest.TryGetValue(k, out var old) || s > old.Strength) strongest[k] = (s, m.Kind);
                    }
            }
            foreach (var kv in strongest) apply(kv.Key / res, kv.Key % res, kv.Value.Strength, kv.Value.Kind);
        }

        private const float RiverShore = 3.2f;

        /// <summary>강과 물가(RiverShore 안)의 칸마다 (z, x, 물가까지 거리(물속이면 음수), 칸 크기).</summary>
        internal static void ForRiverCells(IslandMap map, int res, Action<int, int, float, float> apply)
        {
            if (map.River == null) return;
            float cell = map.Field.Size / res, origin = map.Field.Origin + cell * .5f;
            var seen = new HashSet<int>();
            foreach (var p in map.River.Points)
            {
                float reach = p.HalfWidth + IslandRiver.MaxRagged + RiverShore + cell;
                int x0 = Math.Max(0, (int)Math.Floor((p.At.x - reach - origin) / cell)), x1 = Math.Min(res - 1, (int)Math.Ceiling((p.At.x + reach - origin) / cell));
                int z0 = Math.Max(0, (int)Math.Floor((p.At.y - reach - origin) / cell)), z1 = Math.Min(res - 1, (int)Math.Ceiling((p.At.y + reach - origin) / cell));
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                        if (seen.Add(z * res + x) && map.River.Near(origin + x * cell, origin + z * cell, RiverShore, out _, out float edge)) apply(z, x, edge, cell);
            }
        }

        // 섬 전체를 매번 검색하지 않고 각 연못의 최대 외곽 안에서만 물가까지의 거리를 구한다.
        internal static void ForPondCells(IslandMap map, int res, Action<int, int, float, float> apply, bool? mud = null)
        {
            float cell = map.Field.Size / res;
            float origin = map.Field.Origin + cell * .5f;
            foreach (var pond in map.Ponds)
            {
                if (mud.HasValue && pond.Mud != mud.Value) continue;
                float radius = pond.Radius;
                float extent = radius * 1.85f + 5f;
                int span = (int)Math.Ceiling(extent / cell) + 2;
                int cx = (int)((pond.Center.x - origin) / cell);
                int cz = (int)((pond.Center.y - origin) / cell);
                for (int z = Math.Max(0, cz - span); z <= Math.Min(res - 1, cz + span); z++)
                for (int x = Math.Max(0, cx - span); x <= Math.Min(res - 1, cx + span); x++)
                {
                    float r = IslandLandmarks.ShapeRadius(pond, origin + x * cell - pond.Center.x,
                        origin + z * cell - pond.Center.y, out float d);
                    if (d <= r + 5f + cell) apply(z, x, r - d, cell);
                }
            }
        }

        private static void Write(float[,,] alpha, int z, int x, int layer, float value, in IslandSurfaceRoles roles)
        {
            if (value <= 0f) return;
            // 역할에 맞는 레이어가 없으면 풀(없으면 0번)에 더합니다.
            if (layer < 0) layer = roles.Grass >= 0 ? roles.Grass : 0;
            if (layer >= alpha.GetLength(2)) return;
            alpha[z, x, layer] += value;
        }
    }

    /// <summary>풀·해초 분포(Terrain 디테일, Coverage 방식 0~255).</summary>
    public static class IslandDetailPainter
    {
        /// <summary>규칙 하나의 디테일 레이어를 buffer[z, x]에 채웁니다. 반환값 = 0이 아닌 칸 수.</summary>
        public static int Fill(IslandMap map, int ruleIndex, int[,] buffer)
        {
            var f = map.Field;
            var rule = map.Rules.Details[ruleIndex];
            int res = buffer.GetLength(0);
            ulong seed = SeedHash.Combine(map.Seed, SeedHash.Id("detail"), (ulong)ruleIndex);
            float density = map.Params.DetailDensity;
            float cell = f.Size / res;
            float campClear2 = map.Params.CampClearRadius * 0.5f;
            campClear2 *= campClear2;
            int filled = 0;
            // 풀 종류마다 섬 전체를 훑어 섬 세우기에서 가장 오래 걸리던 곳. 칸마다 따로 계산하므로 줄 단위로 나눈다.
            Parallel.For(0, res, zi =>
            {
                int row = 0;
                float z = f.Origin + (zi + 0.5f) * cell;
                for (int xi = 0; xi < res; xi++)
                {
                    buffer[zi, xi] = 0;
                    float x = f.Origin + (xi + 0.5f) * cell;
                    float y = f.SampleHeight(x, z);
                    if (y < rule.MinHeight || y > rule.MaxHeight) continue;
                    float coast = f.SampleCoast(x, z);
                    if (coast < rule.MinCoast || coast > rule.MaxCoast) continue;
                    if (rule.MaxSlope < 89f && f.SampleSlope(x, z) > rule.MaxSlope) continue;
                    float cdx = x - map.CampPosition.x, cdz = z - map.CampPosition.z;
                    if (cdx * cdx + cdz * cdz < campClear2) continue;
                    float scale = Math.Max(1f, rule.PatchScale);
                    float noise = ValueNoise.Fbm(seed, x / scale, z / scale, 2);
                    float t = IslandShapeBuilder.Saturate((noise - rule.PatchThreshold) / 0.25f);
                    int v = (int)(rule.Coverage * density * t);
                    if (v <= 0) continue;
                    buffer[zi, xi] = Math.Min(255, v);
                    row++;
                }
                Interlocked.Add(ref filled, row);
            });
            IslandSurfacePainter.ForMarkCells(map, res, (z, x, strength, kind) =>
            {
                if (buffer[z, x] == 0) return;
                // 짐승 길은 풀이 눌려 성기고, 파헤친 흙과 물길에는 거의 없다.
                buffer[z, x] = (int)(buffer[z, x] * Math.Max(0f, 1f - strength * (kind == IslandGroundKind.Trail ? 1.15f : 1.4f)));
                if (buffer[z, x] == 0) filled--;
            });
            // 물속에는 땅의 풀이 나지 않는다. 풀 한 칸이 물 위로 걸치지 않게 칸 크기만큼 더 비운다.
            IslandSurfacePainter.ForRiverCells(map, res, (z, x, edge, size) =>
            {
                if (edge > .5f + size || buffer[z, x] == 0) return;
                buffer[z, x] = 0;
                filled--;
            });
            // 속이 빈 늑대 굴 바닥을 뚫고 풀이 나지 않게.
            foreach (var l in map.Landmarks)
            {
                if (l.Kind != IslandLandmarkKind.WolfDen) continue;
                const float Inside = IslandLandmarks.WolfDenEntrance;
                int cx = (int)((l.Position.x - f.Origin) / cell), cz = (int)((l.Position.z - f.Origin) / cell), span = (int)Math.Ceiling(Inside / cell) + 1;
                for (int z = Math.Max(0, cz - span); z <= Math.Min(res - 1, cz + span); z++)
                    for (int x = Math.Max(0, cx - span); x <= Math.Min(res - 1, cx + span); x++)
                    {
                        float dx = f.Origin + (x + .5f) * cell - l.Position.x, dz = f.Origin + (z + .5f) * cell - l.Position.z;
                        if (buffer[z, x] == 0 || dx * dx + dz * dz > Inside * Inside) continue;
                        buffer[z, x] = 0;
                        filled--;
                    }
            }
            IslandSurfacePainter.ForPondCells(map, res, (z, x, edge, size) =>
            {
                if (edge < -.65f - size || buffer[z, x] == 0) return;
                buffer[z, x] = 0;
                filled--;
            });
            return filled;
        }
    }
}
