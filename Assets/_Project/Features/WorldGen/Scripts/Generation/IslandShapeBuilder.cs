using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 시드 → 섬 높이 격자. 실제 섬처럼 보이게 도형(원·별·아령·고리)을 이어 붙이지 않고,
    /// 조금 늘인 땅덩이를 큰 노이즈(반도·만)·좁은 노이즈(깊은 후미)·잔 노이즈(해안 굴곡)로 깎아 만듭니다.
    /// 작은 섬은 본섬 해안 가까운 앞바다에 불규칙한 모양으로 무리 지어 둡니다.
    /// L01 조건(육지 1.56km, 본섬 70% 이상, 작은 섬 2개)은 거친 격자로 먼저 확인하고, 안 맞으면 같은 시드에서 정해진 순서로 다른 모양을 고릅니다.
    /// UnityEngine.Random·Mathf.PerlinNoise를 쓰지 않으므로 같은 시드·같은 설정이면 호스트와 클라이언트가 같은 섬을 얻습니다.
    /// </summary>
    public static class IslandShapeBuilder
    {
        private struct Blob
        {
            public Vector2 Center;
            public float A, B;       // 타원 반지름(정규화 좌표)
            public float Cos, Sin;   // 타원 방향
            public ulong Noise;      // 모양을 흔드는 노이즈 시드
        }

        /// <summary>본섬 모양 수치와 작은 섬 목록. 좌표는 정규화(1 = 영역 반 변).</summary>
        private sealed class Layout
        {
            public float Cos, Sin, Stretch, Radius;
            public ulong WarpX, WarpZ, Lobe, Inlet, Detail;
            public float WarpAmp, LobeAmp, InletAmp, DetailAmp;
            /// <summary>따로 떠 있는 작은 섬과 바위섬.</summary>
            public readonly List<Blob> Islets = new List<Blob>();
        }

        /// <summary>영역 가장자리(반 변 대비) 이 밖은 바다로 깎습니다. 2km 기준 0.9 = 900m, 바깥 100m는 늘 바다.</summary>
        private const float EdgeSea = 0.9f;

        /// <summary>육지 1.56km(L01 2장)를 정규화 좌표로 바꾼 값(반 변 1,000m 기준 1.56)에 거친 격자 오차만큼 여유를 둔 것.</summary>
        private const float MinSpan = 1.59f;

        /// <summary>본섬이 전체 육지에서 차지해야 하는 비율(L01 8장 70%)에 여유를 둔 것.</summary>
        private const float MinMainShare = 0.73f;

        private const int MaxAttempts = 40;

        /// <summary>레벨 요청서 L01-03: 작은 섬 2개 이상(IslandLandmarks.MinSmallIslands와 같음).</summary>
        private const int MinSmallIslands = 2;

        public static string ShapeName(ulong seed) => "자연형 섬";

        public static IslandHeightField Build(ulong seed, in IslandShapeParams p)
        {
            var field = new IslandHeightField(p.Resolution, p.Size);
            var layout = ChooseLayout(seed, p);
            int n = field.Resolution;
            int count = n * n;
            var land = new bool[count];
            var signedField = new float[count];
            float half = p.Size * 0.5f;

            // 1) 땅/물 마스크. 칸마다 따로 계산하는 일이라 줄 단위로 나눠 여러 코어에서 돌린다(결과는 같다).
            Parallel.For(0, n, z =>
            {
                for (int x = 0; x < n; x++)
                {
                    var pn = new Vector2((field.Origin + x * field.Cell) / half, (field.Origin + z * field.Cell) / half);
                    float d = LandDistance(layout, pn);
                    signedField[field.Index(x, z)] = d;
                    land[field.Index(x, z)] = d > 0f;
                }
            });

            // 섬 안에 갇힌 물(바다와 이어지지 않은 웅덩이)은 땅으로 메웁니다. 해수면 높이의 호수는 바다처럼 그려져 어색합니다.
            FillEnclosedWater(land, signedField, n);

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
            // 높은 곳은 산줄기 하나뿐이다(IslandLandmarks.Ridge). 노이즈 산은 나지막한 언덕으로만 남긴다.
            varied.MountainHeight *= relief.Range(0.5f, 1.35f) * 0.3f;
            varied.RollingHeight *= relief.Range(0.6f, 1.6f);
            varied.CliffCoverage = Saturate(varied.CliffCoverage * relief.Range(0.2f, 1.8f));
            FillHeights(seed, varied, field);
            IslandFords.Build(seed, field);

            // 4) 시작 캠프 자리 평탄화는 IslandMapGenerator가 위치를 고른 뒤 합니다.
            return field;
        }

        private static void FillEnclosedWater(bool[] land, float[] signedField, int n)
        {
            var sea = new bool[land.Length];
            var stack = new Stack<int>();
            for (int k = 0; k < n; k++)
            {
                Seed(k); Seed((n - 1) * n + k); Seed(k * n); Seed(k * n + n - 1);
            }
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                int x = i % n, z = i / n;
                if (x > 0) Seed(i - 1);
                if (x < n - 1) Seed(i + 1);
                if (z > 0) Seed(i - n);
                if (z < n - 1) Seed(i + n);
            }
            for (int i = 0; i < land.Length; i++)
            {
                if (land[i] || sea[i]) continue;
                land[i] = true;
                signedField[i] = 0.002f;
            }

            void Seed(int i)
            {
                if (land[i] || sea[i]) return;
                sea[i] = true;
                stack.Push(i);
            }
        }

        // ---------------- 모양 고르기 ----------------

        /// <summary>
        /// 시드에서 모양 후보를 정해진 순서로 만들어, 본섬 범위·작은 섬 수가 맞는 첫 후보를 씁니다.
        /// 끝내 맞는 것이 없으면 가장 가까운 후보를 쓰고, IslandValidator가 그 시드를 떨어뜨립니다.
        /// </summary>
        private static Layout ChooseLayout(ulong seed, in IslandShapeParams p)
        {
            Layout best = null;
            float bestScore = float.MinValue;
            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                var l = CreateLayout(seed, attempt, p);
                float score = CoarseScore(l, out bool ok);
                if (ok) return l;
                if (score > bestScore) { bestScore = score; best = l; }
            }
            return best;
        }

        private static Layout CreateLayout(ulong seed, int attempt, in IslandShapeParams p)
        {
            ulong s = SeedHash.Combine(seed, SeedHash.Id("layout"), (ulong)attempt);
            var rng = new DeterministicRandom(s);
            float angle = rng.Range(0f, 3.1416f);
            var l = new Layout
            {
                Cos = (float)Math.Cos(angle),
                Sin = (float)Math.Sin(angle),
                // 실제 섬은 한쪽으로 조금 긴 경우가 많습니다. 육지 범위를 양쪽 모두 채워야 해서 크게 늘이지는 않습니다.
                Stretch = rng.Range(1f, 1.22f),
                Radius = p.MainRadius * rng.Range(0.7f, 0.84f),
                WarpX = SeedHash.Combine(s, SeedHash.Id("warp-x")),
                WarpZ = SeedHash.Combine(s, SeedHash.Id("warp-z")),
                Lobe = SeedHash.Combine(s, SeedHash.Id("lobe")),
                Inlet = SeedHash.Combine(s, SeedHash.Id("inlet")),
                Detail = SeedHash.Combine(s, SeedHash.Id("coast")),
                WarpAmp = p.Warp * rng.Range(1.2f, 2.4f),
                LobeAmp = rng.Range(0.5f, 0.85f),
                InletAmp = rng.Range(0.03f, 0.12f),
                DetailAmp = p.CoastNoise * rng.Range(1f, 1.6f),
            };
            PlaceIslets(l, rng, p);
            return l;
        }

        /// <summary>
        /// 작은 섬(L01-03)은 본섬 해안에서 40~150m 떨어진 앞바다에, 바위섬은 해안 바로 앞에 둡니다.
        /// 작은 섬은 절반쯤 곁섬을 하나 더 붙여 무리 지은 모양으로 만듭니다.
        /// </summary>
        private static void PlaceIslets(Layout l, DeterministicRandom rng, in IslandShapeParams p)
        {
            int satellites = Math.Max(2, rng.Range(p.SatelliteMin, p.SatelliteMax + 1));
            int placed = 0;
            // 실제 섬 둘레의 작은 섬은 고르게 흩어지지 않고 한두 방향(곶 앞, 얕은 바다)에 몰려 있습니다.
            float side1 = rng.Range(0f, 6.2832f), side2 = side1 + rng.Range(1.8f, 4.5f);
            bool twoSides = rng.NextFloat() < 0.5f;
            for (int tries = 0; placed < satellites && tries < 300; tries++)
            {
                float t = (twoSides && rng.NextFloat() < 0.5f ? side2 : side1) + rng.Range(-0.8f, 0.8f) * (1f + tries / 100f);
                float ra = rng.Range(0.035f, 0.065f), rb = ra * rng.Range(0.5f, 0.9f);
                var c = OffshorePoint(l, t, rng.Range(0.07f, 0.25f) + ra);
                if (c == null) continue;
                var at = c.Value;
                if (!InsideEdge(at, ra + 0.03f) || !ClearOfIslets(l, at, ra + 0.06f)) continue;
                AddBlob(l.Islets, at, ra, rb, rng.Range(0f, 3.1416f), rng);
                placed++;
                // 곁섬: 바로 옆에 작은 덩이를 붙이거나 살짝 띄워 둡니다.
                if (rng.NextFloat() < 0.55f)
                {
                    float a2 = rng.Range(0f, 6.2832f), r2 = ra * rng.Range(0.35f, 0.6f);
                    var c2 = at + new Vector2((float)Math.Cos(a2), (float)Math.Sin(a2)) * (ra + r2 * rng.Range(0.3f, 1.6f));
                    if (InsideEdge(c2, r2 + 0.02f) && MainDistance(l, c2) < -(r2 + 0.05f))
                        AddBlob(l.Islets, c2, r2, r2 * rng.Range(0.5f, 0.9f), rng.Range(0f, 3.1416f), rng);
                }
            }
            // 해안 바위섬: 곶 앞에 잘 생기므로 해안 바로 앞(10~35m)에 작게 둡니다.
            int rocks = rng.Range(p.IsletMin, p.IsletMax + 1) / 3;
            for (int i = 0, tries = 0; i < rocks && tries < 200; tries++)
            {
                float t = (rng.NextFloat() < 0.6f ? side1 : rng.Range(0f, 6.2832f)) + rng.Range(-1f, 1f), ra = rng.Range(0.01f, 0.025f);
                var c = OffshorePoint(l, t, rng.Range(0.015f, 0.06f) + ra);
                if (c == null || !InsideEdge(c.Value, ra + 0.01f)) continue;
                AddBlob(l.Islets, c.Value, ra, ra * rng.Range(0.5f, 1f), rng.Range(0f, 3.1416f), rng);
                i++;
            }
        }

        /// <summary>가운데에서 angle 방향으로 나가다 본섬 해안을 지난 뒤 offset만큼 더 간 점. 바다를 끝내 못 만나면 null.</summary>
        private static Vector2? OffshorePoint(Layout l, float angle, float offset)
        {
            var dir = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
            float r = 0.3f;
            for (; r < 1.3f; r += 0.01f)
                if (MainDistance(l, dir * r) < 0f) break;
            if (r >= 1.3f) return null;
            // 해안을 지난 뒤에도 땅(반도 끝 등)을 다시 만나면 그만큼 더 나갑니다.
            float target = r + offset;
            for (float k = r; k < target + 0.3f && k < 1.3f; k += 0.01f)
                if (MainDistance(l, dir * k) > 0f) target = k + offset;
            var at = dir * target;
            return MainDistance(l, at) < -offset * 0.6f ? at : (Vector2?)null;
        }

        private static bool InsideEdge(Vector2 c, float margin) => Math.Max(Math.Abs(c.x), Math.Abs(c.y)) + margin <= EdgeSea - 0.02f;

        private static bool ClearOfIslets(Layout l, Vector2 c, float gap)
        {
            foreach (var b in l.Islets)
                if ((b.Center - c).magnitude < Math.Max(b.A, b.B) + gap) return false;
            return true;
        }

        /// <summary>
        /// 거친 격자(약 7.5m 칸)로 마스크를 만들어 본섬 가로·세로 범위와 작은 섬 수를 셉니다.
        /// ok = 조건 통과. 점수는 모자란 정도가 작을수록 큽니다.
        /// </summary>
        private static float CoarseScore(Layout l, out bool ok)
        {
            const int N = 161;
            var land = new bool[N * N];
            for (int z = 0; z < N; z++)
                for (int x = 0; x < N; x++)
                    land[z * N + x] = LandDistance(l, new Vector2(-1f + 2f * x / (N - 1), -1f + 2f * z / (N - 1))) > 0f;
            var region = new int[N * N];
            LabelRegions(land, N, region);
            int minX = N, maxX = -1, minZ = N, maxZ = -1;
            var sizes = new Dictionary<int, int>();
            for (int i = 0; i < region.Length; i++)
            {
                int r = region[i];
                if (r == 0) continue;
                sizes[r] = sizes.TryGetValue(r, out int c) ? c + 1 : 1;
                if (r != 1) continue;
                int x = i % N, z = i / N;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (z < minZ) minZ = z;
                if (z > maxZ) maxZ = z;
            }
            float cell = 2f / (N - 1);
            float span = Math.Min(maxX - minX, maxZ - minZ) * cell;
            // 작은 섬: 해안에서 5m 넘게 들어간 땅이 있으려면 거친 칸으로 최소 6칸은 되어야 합니다.
            int small = 0, main = 0, total = 0;
            foreach (var kv in sizes) 
            {
                total += kv.Value;
                if (kv.Key == 1) main = kv.Value;
                else if (kv.Value >= 6) small++;
            }
            float share = total > 0 ? main / (float)total : 0f;
            ok = span >= MinSpan && small >= MinSmallIslands && share >= MinMainShare;
            return Math.Min(0f, span - MinSpan) * 10f + Math.Min(0, small - MinSmallIslands) + Math.Min(0f, share - MinMainShare) * 5f;
        }

        // ---------------- 땅 함수 ----------------

        private static void AddBlob(List<Blob> list, Vector2 center, float a, float b, float angle, DeterministicRandom rng)
        {
            list.Add(new Blob
            {
                Center = center, A = a, B = b, Cos = (float)Math.Cos(angle), Sin = (float)Math.Sin(angle),
                Noise = rng.NextULong(),
            });
        }

        /// <summary>양수 = 땅 안쪽. 단위는 정규화 좌표(1 = 영역 반 변).</summary>
        private static float LandDistance(Layout l, Vector2 q)
        {
            float d = MainDistance(l, q);
            foreach (var b in l.Islets) d = Math.Max(d, IsletDistance(b, q, l));
            // 영역 가장자리는 늘 바다.
            float edge = Math.Max(Math.Abs(q.x), Math.Abs(q.y));
            return d - Math.Max(0f, edge - EdgeSea) * 1.5f;
        }

        /// <summary>본섬. 늘인 원에서 시작해 휨·큰 굴곡·좁은 후미·잔 굴곡을 차례로 더합니다.</summary>
        private static float MainDistance(Layout l, Vector2 pn)
        {
            // 도메인 휨: 해안선이 한 방향으로 쏠리거나 휘어 들어가게 합니다.
            var q = pn + l.WarpAmp * new Vector2(ValueNoise.Fbm(l.WarpX, pn.x * 1.4f, pn.y * 1.4f, 3), ValueNoise.Fbm(l.WarpZ, pn.x * 1.4f, pn.y * 1.4f, 3));
            float u = (q.x * l.Cos + q.y * l.Sin) / l.Stretch;
            float v = -q.x * l.Sin + q.y * l.Cos;
            float d = l.Radius - (float)Math.Sqrt(u * u + v * v);
            // 영역 가장자리에 가까워질수록 서서히 깎아, 땅이 영역 끝에 닿아 직선 해안이 생기지 않게 합니다.
            float rim = Math.Max(0f, (float)Math.Sqrt(q.x * q.x + q.y * q.y) - 0.8f);
            d -= rim * rim * 8f;
            // 큰 굴곡(수백 m): 반도와 넓은 만.
            d += l.LobeAmp * ValueNoise.Fbm(l.Lobe, q.x * 1.15f, q.y * 1.15f, 4);
            // 좁고 깊은 후미: 노이즈가 0을 지나는 가는 선을 따라 해안 근처만 파 들어갑니다.
            if (l.InletAmp > 0f)
            {
                float ridge = 1f - Math.Abs(ValueNoise.Fbm(l.Inlet, q.x * 2.4f, q.y * 2.4f, 3));
                float r8 = ridge * ridge; r8 *= r8; r8 *= r8;
                float nearCoast = Saturate(1f - Math.Abs(d) / 0.22f);
                d -= l.InletAmp * r8 * nearCoast;
            }
            // 잔 굴곡(수 m~수십 m): 실제 해안처럼 큰 굴곡 안에 작은 굴곡이 겹칩니다.
            d += l.DetailAmp * ValueNoise.Fbm(l.Detail, q.x * 6f, q.y * 6f, 6);
            return d;
        }

        /// <summary>작은 섬 하나. 타원을 자기 크기에 맞춘 노이즈로 흔들어 바위가 깎인 듯한 윤곽을 만듭니다.</summary>
        private static float IsletDistance(in Blob b, Vector2 q, Layout l)
        {
            var o = q - b.Center;
            float lx = o.x * b.Cos + o.y * b.Sin;
            float ly = -o.x * b.Sin + o.y * b.Cos;
            float e = (float)Math.Sqrt(lx * lx / (b.A * b.A) + ly * ly / (b.B * b.B));
            float size = Math.Min(b.A, b.B);
            if (e > 2.2f) return -size;
            float d = (1f - e) * size;
            float scale = 1.4f / b.A;
            d += size * 0.35f * ValueNoise.Fbm(b.Noise, o.x * scale, o.y * scale, 4);
            d += l.DetailAmp * 0.6f * ValueNoise.Fbm(l.Detail, q.x * 6f, q.y * 6f, 6);
            return d;
        }

        private static void FillHeights(ulong seed, IslandShapeParams p, IslandHeightField f)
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

            Parallel.For(0, n, z =>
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
            });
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
