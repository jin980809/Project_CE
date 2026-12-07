using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 시드 → 섬 높이 격자. 시드마다 섬 종류(초승달·둥근 섬·긴 섬·군도·환초·반도·쌍둥이)를 고르고
    /// 방향·크기·굴곡도 다르게 하며, 둘레에 중간 섬과 작은 바위섬을 흩뿌립니다.
    /// UnityEngine.Random·Mathf.PerlinNoise를 쓰지 않으므로 같은 시드·같은 설정이면 호스트와 클라이언트가 같은 섬을 얻습니다.
    /// </summary>
    public static class IslandShapeBuilder
    {
        private struct Blob
        {
            public Vector2 Center;
            public float A, B;       // 타원 반지름(정규화 좌표)
            public float Cos, Sin;   // 타원 방향
        }

        private sealed class Layout
        {
            /// <summary>부드럽게 이어 붙이는 본섬 덩어리.</summary>
            public readonly List<Blob> Land = new List<Blob>();
            /// <summary>본섬에서 파내는 만·석호·물길.</summary>
            public readonly List<Blob> Cuts = new List<Blob>();
            /// <summary>따로 떠 있는 작은 섬(파내기의 영향을 받지 않음).</summary>
            public readonly List<Blob> Islets = new List<Blob>();
            public float Blend = 0.08f;
            public float NoiseScale = 1f, WarpScale = 1f;
        }

        private static readonly string[] ShapeNames = { "초승달", "둥근 섬", "긴 섬", "군도", "환초", "반도", "쌍둥이" };

        // 군도(3)는 땅이 여러 섬으로 쪼개져 육지 900m(레벨 요청서 L01-02)를 채우지 못하므로 고르지 않습니다.
        private static readonly int[] AllowedShapes = { 0, 1, 2, 4, 5, 6 };

        private static int Shape(ulong seed) => AllowedShapes[(int)(SeedHash.Combine(seed, SeedHash.Id("shape")) % (ulong)AllowedShapes.Length)];

        public static string ShapeName(ulong seed) => ShapeNames[Shape(seed)];

        public static IslandHeightField Build(ulong seed, in IslandShapeParams p)
        {
            var field = new IslandHeightField(p.Resolution, p.Size);
            var layout = CreateLayout(seed, p);
            int n = field.Resolution;
            int count = n * n;
            var land = new bool[count];
            var signedField = new float[count];

            ulong warpX = SeedHash.Combine(seed, SeedHash.Id("warp-x"));
            ulong warpZ = SeedHash.Combine(seed, SeedHash.Id("warp-z"));
            ulong coastSeed = SeedHash.Combine(seed, SeedHash.Id("coast"));
            float half = p.Size * 0.5f;

            // 1) 땅/물 마스크
            for (int z = 0; z < n; z++)
            {
                for (int x = 0; x < n; x++)
                {
                    var pn = new Vector2((field.Origin + x * field.Cell) / half, (field.Origin + z * field.Cell) / half);
                    var q = pn + p.Warp * layout.WarpScale * new Vector2(ValueNoise.Fbm(warpX, pn.x * 1.6f, pn.y * 1.6f, 3), ValueNoise.Fbm(warpZ, pn.x * 1.6f, pn.y * 1.6f, 3));
                    float d = LandDistance(layout, q);
                    d += p.CoastNoise * layout.NoiseScale * ValueNoise.Fbm(coastSeed, q.x * 5f, q.y * 5f, 4);
                    float edge = Math.Max(Math.Abs(pn.x), Math.Abs(pn.y));
                    d -= Math.Max(0f, edge - 0.82f) * 1.5f;
                    signedField[field.Index(x, z)] = d;
                    land[field.Index(x, z)] = d > 0f;
                }
            }

            // 2) 해안까지 거리(m)와 섬 번호
            var toWater = DistanceField(land, n, true);
            var toLand = DistanceField(land, n, false);
            for (int i = 0; i < count; i++)
                field.Coast[i] = land[i] ? toWater[i] * field.Cell : -toLand[i] * field.Cell;
            SmoothShoreline(field, signedField);
            LabelRegions(land, n, field.Region);

            // 3) 높이
            // 낮은 섬과 높은 섬이 섞여 나오게 높이도 시드로 바꿉니다.
            var relief = new DeterministicRandom(SeedHash.Combine(seed, SeedHash.Id("relief")));
            var varied = p;
            varied.MountainHeight *= relief.Range(0.5f, 1.35f);
            varied.RollingHeight *= relief.Range(0.6f, 1.6f);
            varied.CliffCoverage = Saturate(varied.CliffCoverage * relief.Range(0.2f, 1.8f));
            FillHeights(seed, varied, field);

            // 4) 시작 캠프 자리 평탄화는 IslandMapGenerator가 위치를 고른 뒤 합니다.
            return field;
        }

        private static Layout CreateLayout(ulong seed, in IslandShapeParams p)
        {
            var rng = new DeterministicRandom(SeedHash.Combine(seed, SeedHash.Id("layout")));
            float spin = rng.Range(0f, 360f) * Mathf.Deg2Rad;
            float cr = (float)Math.Cos(spin), sr = (float)Math.Sin(spin);
            bool flip = rng.NextFloat() < 0.5f;
            Vector2 World(float vx, float vy)
            {
                if (flip) vx = -vx;
                return new Vector2(vx * cr - vy * sr, vx * sr + vy * cr);
            }
            // 덩어리의 축도 전체 회전·뒤집기를 따라가야 모양이 유지됩니다.
            float Turn(float angle) => (flip ? (float)Math.PI - angle : angle) + spin;

            var l = new Layout
            {
                NoiseScale = rng.Range(0.7f, 1.5f),
                WarpScale = rng.Range(0.5f, 1.6f),
                Blend = rng.Range(0.06f, 0.14f),
            };
            float r = p.MainRadius * rng.Range(0.88f, 1.06f);
            // 긴 섬·반도·쌍둥이는 덩어리 크기를 숫자로 적어 두었습니다. 처음 맞춘 반지름(0.62) 대비 배율로 함께 키웁니다.
            float k = p.MainRadius / 0.62f;
            switch (Shape(seed))
            {
                case 0: // 초승달: 가운데 만과 입구를 파냅니다.
                {
                    float bayR = p.BayRadius * rng.Range(0.75f, 1.2f);
                    float bx = r * rng.Range(0.25f, 0.45f), by = rng.Range(-0.1f, 0.1f);
                    float mouth = bayR * rng.Range(0.7f, 1.2f);
                    Circle(l.Land, World(0f, 0f), r);
                    Circle(l.Cuts, World(bx, by), bayR);
                    Circle(l.Cuts, World(bx + bayR + mouth * 0.55f, by + rng.Range(-0.1f, 0.1f)), mouth);
                    break;
                }
                case 1: // 둥근 섬: 둘레에 작은 만 몇 개.
                {
                    float ra = r * rng.Range(0.8f, 0.98f), rb = ra * rng.Range(0.7f, 1f);
                    AddBlob(l.Land, World(0f, 0f), ra, rb, Turn(0f));
                    int bays = rng.Range(1, 5);
                    for (int i = 0; i < bays; i++)
                    {
                        float t = rng.Range(0f, 360f) * Mathf.Deg2Rad;
                        Circle(l.Cuts, World((float)Math.Cos(t) * ra, (float)Math.Sin(t) * rb), rng.Range(0.1f, 0.2f));
                    }
                    break;
                }
                case 2: // 긴 섬: 굽은 줄기를 따라 굵기가 다른 덩어리를 잇습니다.
                {
                    int parts = rng.Range(4, 6);
                    float bend = rng.Range(-0.35f, 0.35f);
                    for (int i = 0; i < parts; i++)
                    {
                        float t = -1f + 2f * i / (parts - 1);
                        Circle(l.Land, World(t * 0.52f * k, (bend * (t * t - 0.4f) + rng.Range(-0.05f, 0.05f)) * k), rng.Range(0.19f, 0.28f) * k);
                    }
                    break;
                }
                case 3: // 군도: 큰 섬 하나와 중간 섬 여럿.
                {
                    l.Blend = 0.03f;
                    AddBlob(l.Land, World(0f, 0f), r * rng.Range(0.5f, 0.62f), r * rng.Range(0.4f, 0.5f), Turn(rng.Range(0f, 3.14f)));
                    int parts = rng.Range(4, 7);
                    float start = rng.Range(0f, 6.28f);
                    for (int i = 0; i < parts; i++)
                    {
                        float t = start + 6.2832f * (i + rng.Range(-0.25f, 0.25f)) / parts;
                        float dist = rng.Range(0.5f, 0.64f), ra = rng.Range(0.1f, 0.21f);
                        AddBlob(l.Land, World((float)Math.Cos(t) * dist, (float)Math.Sin(t) * dist), ra, ra * rng.Range(0.55f, 1f), Turn(rng.Range(0f, 3.14f)));
                    }
                    break;
                }
                case 4: // 환초: 석호를 둘러싼 고리와 물길 1~2개.
                {
                    Circle(l.Land, World(0f, 0f), r);
                    float lagoon = r * rng.Range(0.42f, 0.55f);
                    Circle(l.Cuts, World(rng.Range(-0.06f, 0.06f), rng.Range(-0.06f, 0.06f)), lagoon);
                    int channels = rng.Range(1, 3);
                    float t = rng.Range(0f, 6.28f);
                    for (int i = 0; i < channels; i++)
                    {
                        float dist = (lagoon + r) * 0.5f;
                        AddBlob(l.Cuts, World((float)Math.Cos(t) * dist, (float)Math.Sin(t) * dist), r * 0.5f, rng.Range(0.06f, 0.1f), Turn(t));
                        t += rng.Range(1.8f, 4f);
                    }
                    break;
                }
                case 5: // 반도: 가운데에서 여러 갈래로 뻗습니다.
                {
                    Circle(l.Land, World(0f, 0f), r * rng.Range(0.45f, 0.58f));
                    int arms = rng.Range(3, 6);
                    float start = rng.Range(0f, 6.28f);
                    for (int i = 0; i < arms; i++)
                    {
                        float t = start + 6.2832f * (i + rng.Range(-0.2f, 0.2f)) / arms;
                        float length = rng.Range(0.24f, 0.34f) * k, dist = (0.3f + rng.Range(0f, 0.08f)) * k;
                        AddBlob(l.Land, World((float)Math.Cos(t) * dist, (float)Math.Sin(t) * dist), length, rng.Range(0.11f, 0.17f) * k, Turn(t));
                    }
                    break;
                }
                default: // 쌍둥이: 두 덩어리를 잘록한 목으로 잇습니다.
                {
                    float dist = rng.Range(0.3f, 0.38f) * k;
                    AddBlob(l.Land, World(-dist, rng.Range(-0.1f, 0.1f) * k), r * rng.Range(0.5f, 0.62f), r * rng.Range(0.42f, 0.55f), Turn(1.57f));
                    AddBlob(l.Land, World(dist, rng.Range(-0.1f, 0.1f) * k), r * rng.Range(0.4f, 0.55f), r * rng.Range(0.36f, 0.5f), Turn(rng.Range(0f, 3.14f)));
                    AddBlob(l.Land, World(0f, 0f), dist, rng.Range(0.07f, 0.14f) * k, Turn(0f));
                    break;
                }
            }

            int satellites = rng.Range(p.SatelliteMin, p.SatelliteMax + 1);
            for (int i = 0; i < satellites; i++)
            {
                float t = rng.Range(0f, 360f) * Mathf.Deg2Rad, dist = rng.Range(0.55f, 0.74f);
                float ra = rng.Range(0.07f, 0.16f);
                AddBlob(l.Islets, World((float)Math.Cos(t) * dist, (float)Math.Sin(t) * dist), ra, ra * rng.Range(0.45f, 0.9f), Turn(rng.Range(0f, 3.14f)));
            }
            int islets = rng.Range(p.IsletMin, p.IsletMax + 1);
            for (int i = 0; i < islets; i++)
            {
                float t = rng.Range(0f, 360f) * Mathf.Deg2Rad, dist = rng.Range(0.3f, 0.85f);
                float ra = rng.Range(0.018f, 0.05f);
                AddBlob(l.Islets, World((float)Math.Cos(t) * dist, (float)Math.Sin(t) * dist), ra, ra * rng.Range(0.5f, 1f), Turn(rng.Range(0f, 3.14f)));
            }
            return l;
        }

        private static void Circle(List<Blob> list, Vector2 center, float radius) => AddBlob(list, center, radius, radius, 0f);

        private static void AddBlob(List<Blob> list, Vector2 center, float a, float b, float angle)
        {
            list.Add(new Blob { Center = center, A = a, B = b, Cos = (float)Math.Cos(angle), Sin = (float)Math.Sin(angle) });
        }

        /// <summary>양수 = 땅 안쪽. 단위는 정규화 좌표(1 = 영역 반 변).</summary>
        private static float LandDistance(Layout l, Vector2 q)
        {
            float d = -10f;
            foreach (var b in l.Land) d = SmoothMax(d, Inside(b, q), l.Blend);
            foreach (var b in l.Cuts) d = Math.Min(d, -Inside(b, q));
            foreach (var b in l.Islets) d = Math.Max(d, Inside(b, q));
            return d;
        }

        private static float Inside(in Blob b, Vector2 q)
        {
            var o = q - b.Center;
            float lx = o.x * b.Cos + o.y * b.Sin;
            float ly = -o.x * b.Sin + o.y * b.Cos;
            float e = (float)Math.Sqrt(lx * lx / (b.A * b.A) + ly * ly / (b.B * b.B));
            return (1f - e) * Math.Min(b.A, b.B);
        }

        private static float SmoothMax(float a, float b, float k)
        {
            float h = Math.Max(k - Math.Abs(a - b), 0f) / k;
            return Math.Max(a, b) + h * h * k * 0.25f;
        }

        private static void FillHeights(ulong seed, in IslandShapeParams p, IslandHeightField f)
        {
            ulong beachSeed = SeedHash.Combine(seed, SeedHash.Id("beach"));
            ulong cliffSeed = SeedHash.Combine(seed, SeedHash.Id("cliff"));
            ulong rollSeed = SeedHash.Combine(seed, SeedHash.Id("rolling"));
            ulong mountSeed = SeedHash.Combine(seed, SeedHash.Id("mountain"));
            ulong ridgeSeed = SeedHash.Combine(seed, SeedHash.Id("ridge"));
            ulong bedSeed = SeedHash.Combine(seed, SeedHash.Id("seabed"));
            int n = f.Resolution;
            float minY = -(p.SeaDepth + 8f);
            float maxY = p.BeachHeight + p.RollingHeight + p.MountainHeight * 1.2f + p.CliffHeight + 6f;
            f.MinY = minY;
            f.MaxY = maxY;
            // 해안 거리는 섬 등줄기에서 꺾이므로 그대로 쓰면 산이 칼날처럼 각집니다. 언덕은 흐리게 만든 거리로 올립니다.
            var soft = Blur(Blur(f.Coast, n, 14), n, 14);
            // 해안 근처 높이도 칸 단위 거리의 꺾임이 턱으로 보이지 않게 살짝 흐린 거리로 계산합니다.
            var near = Blur(Blur(f.Coast, n, 3), n, 3);

            for (int z = 0; z < n; z++)
            {
                float wz = f.Origin + z * f.Cell;
                for (int x = 0; x < n; x++)
                {
                    float wx = f.Origin + x * f.Cell;
                    int i = f.Index(x, z);
                    float coast = near[i];
                    float y;
                    if (coast > 0f)
                    {
                        float bw = p.BeachWidth * (0.7f + 0.6f * N01(ValueNoise.Fbm(beachSeed, wx / 90f, wz / 90f, 2)));
                        float cliff = Saturate((N01(ValueNoise.Fbm(cliffSeed, wx / 160f, wz / 160f, 2)) - (1f - p.CliffCoverage)) / 0.12f);
                        // 절벽 쪽도 물가에는 완만한 모래톱을 남겨, 물에서 바로 솟는 턱이 생기지 않게 합니다.
                        float beach = Math.Max(7f, bw * (1f - 0.6f * cliff));
                        // 해안선(해안 거리 0)에서 높이 0으로 이어지게 합니다. 물 쪽 경사와 맞물려 해안선이 매끄러운 곡선이 됩니다.
                        float bt = 1f - Saturate(coast / beach);
                        y = p.BeachHeight * (1f - bt * bt);
                        float inland = Smooth(Saturate((Math.Min(coast, soft[i]) - beach) / 60f));
                        float rolling = p.RollingHeight * Saturate(N01(1.6f * ValueNoise.Fbm(rollSeed, wx / 170f, wz / 170f, 4)));
                        // 산: 섬 안쪽일수록, 산 노이즈가 높을수록 솟습니다. 좁은 C자 섬에서도 등줄기에 봉우리가 생기게 해안 거리를 같이 씁니다.
                        float th = (1f - p.MountainCoverage) * 0.4f;
                        float mm = Saturate((N01(1.8f * ValueNoise.Fbm(mountSeed, wx / 380f, wz / 380f, 4)) - th) / (1f - th));
                        float mount = p.MountainHeight * Smooth(Saturate((soft[i] - beach) / 120f)) * Smooth(mm);
                        mount *= 0.85f + 0.3f * N01(ValueNoise.Fbm(ridgeSeed, wx / 60f, wz / 60f, 3));
                        y += inland * (rolling + mount);
                        y += cliff * p.CliffHeight * Smooth(Saturate((coast - beach * 0.6f) / 22f));
                    }
                    else
                    {
                        float dw = -coast;
                        float s = Smooth(Saturate(dw / 170f));
                        // 물가 몇 m는 조금 더 빨리 깊어지게 합니다. 경사가 너무 완만하면 지형 메시의 작은 오차에도
                        // 물이 닿는 선(파도 거품)이 크게 흔들려 계단처럼 보입니다.
                        float shelf = 0.6f * (1f - (float)Math.Exp(-dw / 3f));
                        y = -((dw * 0.1f + shelf) * (1f - s) + p.SeaDepth * s);
                        y += ValueNoise.Fbm(bedSeed, wx / 70f, wz / 70f, 3) * 2.5f * s;
                    }
                    f.Heights[i] = Mathf.Clamp(y, minY + 0.5f, maxY - 0.5f);
                }
            }
            SmoothShoreHeights(f, near);
        }

        /// <summary>
        /// 칸 단위 거리만 쓰면 해안선이 격자를 따라 계단처럼 꺾입니다. 해안 가까이(3칸 안)에서는
        /// 연속인 땅 함수 값을 기울기로 나눠 칸 사이 위치까지 반영한 거리로 바꿉니다.
        /// </summary>
        private static void SmoothShoreline(IslandHeightField f, float[] d)
        {
            int n = f.Resolution;
            float cell = f.Cell;
            float band = cell * 3f;
            var result = (float[])f.Coast.Clone();
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int i = f.Index(x, z);
                    float chamfer = f.Coast[i];
                    float abs = Math.Abs(chamfer);
                    if (abs >= band) continue;
                    int x0 = Math.Max(0, x - 1), x1 = Math.Min(n - 1, x + 1);
                    int z0 = Math.Max(0, z - 1), z1 = Math.Min(n - 1, z + 1);
                    float gx = (d[f.Index(x1, z)] - d[f.Index(x0, z)]) / ((x1 - x0) * cell);
                    float gz = (d[f.Index(x, z1)] - d[f.Index(x, z0)]) / ((z1 - z0) * cell);
                    float g = (float)Math.Sqrt(gx * gx + gz * gz);
                    if (g < 1e-6f) continue;
                    float exact = d[i] / g;
                    exact = Math.Max(-band, Math.Min(band, exact));
                    float t = Smooth(Saturate((abs - cell) / (band - cell)));
                    result[i] = exact + (chamfer - exact) * t;
                }
            Array.Copy(result, f.Coast, result.Length);
        }

        /// <summary>물가(해안 거리 -15~+25m)의 높이를 3x3 평균으로 두 번 고릅니다. 남은 잔턱을 없애는 마무리입니다.</summary>
        private static void SmoothShoreHeights(IslandHeightField f, float[] coast)
        {
            int n = f.Resolution;
            var h = f.Heights;
            var tmp = new float[h.Length];
            for (int pass = 0; pass < 2; pass++)
            {
                Array.Copy(h, tmp, h.Length);
                for (int z = 1; z < n - 1; z++)
                    for (int x = 1; x < n - 1; x++)
                    {
                        int i = z * n + x;
                        float c = coast[i];
                        if (c < -15f || c > 25f) continue;
                        float sum = 0f;
                        for (int dz = -n; dz <= n; dz += n)
                            sum += tmp[i + dz - 1] + tmp[i + dz] + tmp[i + dz + 1];
                        h[i] = sum / 9f;
                    }
            }
        }

        /// <summary>상자 흐림(가로·세로). 값의 합을 double로 굴려 큰 격자에서도 오차가 쌓이지 않게 합니다.</summary>
        private static float[] Blur(float[] source, int n, int r)
        {
            var tmp = new float[source.Length];
            var result = new float[source.Length];
            BlurLines(source, tmp, n, r, 1, n);
            BlurLines(tmp, result, n, r, n, 1);
            return result;
        }

        private static void BlurLines(float[] from, float[] to, int n, int r, int step, int line)
        {
            for (int l = 0; l < n; l++)
            {
                int start = l * line;
                double sum = 0;
                for (int k = -r; k <= r; k++) sum += from[start + Math.Max(0, Math.Min(n - 1, k)) * step];
                for (int k = 0; k < n; k++)
                {
                    to[start + k * step] = (float)(sum / (2 * r + 1));
                    sum += from[start + Math.Min(n - 1, k + r + 1) * step] - from[start + Math.Max(0, k - r) * step];
                }
            }
        }

        /// <summary>마스크의 각 칸에서 반대쪽(target이 땅이면 물) 칸까지의 거리, 칸 단위. 8방향 챔퍼 거리.</summary>
        private static float[] DistanceField(bool[] land, int n, bool fromLand)
        {
            const float Diag = 1.41421356f;
            var d = new float[n * n];
            float inf = n * 4f;
            for (int i = 0; i < d.Length; i++)
                d[i] = land[i] == fromLand ? inf : 0f;
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int i = z * n + x;
                    if (d[i] == 0f) continue;
                    float v = d[i];
                    if (x > 0) v = Math.Min(v, d[i - 1] + 1f);
                    if (z > 0)
                    {
                        v = Math.Min(v, d[i - n] + 1f);
                        if (x > 0) v = Math.Min(v, d[i - n - 1] + Diag);
                        if (x < n - 1) v = Math.Min(v, d[i - n + 1] + Diag);
                    }
                    d[i] = v;
                }
            for (int z = n - 1; z >= 0; z--)
                for (int x = n - 1; x >= 0; x--)
                {
                    int i = z * n + x;
                    if (d[i] == 0f) continue;
                    float v = d[i];
                    if (x < n - 1) v = Math.Min(v, d[i + 1] + 1f);
                    if (z < n - 1)
                    {
                        v = Math.Min(v, d[i + n] + 1f);
                        if (x < n - 1) v = Math.Min(v, d[i + n + 1] + Diag);
                        if (x > 0) v = Math.Min(v, d[i + n - 1] + Diag);
                    }
                    d[i] = v;
                }
            // 경계 칸 자체도 반 칸 떨어진 것으로 봅니다(땅 첫 칸이 0이 되지 않게).
            for (int i = 0; i < d.Length; i++)
                if (land[i] == fromLand) d[i] = Math.Max(0.5f, d[i] - 0.5f);
            return d;
        }

        /// <summary>땅 덩어리마다 번호를 붙입니다. 가장 큰 덩어리가 1.</summary>
        private static void LabelRegions(bool[] land, int n, int[] region)
        {
            var labels = new int[land.Length];
            var sizes = new List<int> { 0 };
            var stack = new Stack<int>();
            for (int start = 0; start < land.Length; start++)
            {
                if (!land[start] || labels[start] != 0) continue;
                int id = sizes.Count;
                int size = 0;
                labels[start] = id;
                stack.Push(start);
                while (stack.Count > 0)
                {
                    int i = stack.Pop();
                    size++;
                    int x = i % n, z = i / n;
                    if (x > 0) Visit(i - 1);
                    if (x < n - 1) Visit(i + 1);
                    if (z > 0) Visit(i - n);
                    if (z < n - 1) Visit(i + n);
                }
                sizes.Add(size);

                void Visit(int j)
                {
                    if (!land[j] || labels[j] != 0) return;
                    labels[j] = id;
                    stack.Push(j);
                }
            }

            // 크기순으로 번호를 다시 매깁니다(같은 크기는 먼저 찾은 쪽이 앞). 결정적입니다.
            var order = new List<int>();
            for (int i = 1; i < sizes.Count; i++) order.Add(i);
            order.Sort((a, b) => sizes[b] != sizes[a] ? sizes[b].CompareTo(sizes[a]) : a.CompareTo(b));
            var remap = new int[sizes.Count];
            for (int r = 0; r < order.Count; r++) remap[order[r]] = r + 1;
            for (int i = 0; i < land.Length; i++) region[i] = labels[i] == 0 ? 0 : remap[labels[i]];
        }

        internal static float N01(float v) => v * 0.5f + 0.5f;
        internal static float Saturate(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        internal static float Smooth(float t) => t * t * (3f - 2f * t);
    }
}
