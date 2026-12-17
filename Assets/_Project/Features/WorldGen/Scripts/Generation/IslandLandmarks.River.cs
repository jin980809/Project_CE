using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    // 산줄기에서 바다까지 흐르는 강(GDD 6-4). 다른 큰 구조물 자리와 산줄기를 정한 뒤 남은 땅에 넣는다.
    public static partial class IslandLandmarks
    {
        /// <summary>강이 시작 위치에서 떨어져야 하는 거리(m).</summary>
        private const float RiverCampGap = 130f;

        // ---------------- 강 ----------------

        private const float RiverGrid = 6f, RiverStep = 2f, RiverMargin = 16f;
        /// <summary>강이 시작하는 샘의 자리: 정상에서 떨어진 거리(m). 민둥 봉우리 바로 아래 비탈이다.</summary>
        private const float SpringMin = 42f, SpringMax = 52f;
        /// <summary>산 위 샘에서 바다까지 강의 길이(m, GDD 6-4).</summary>
        public const float RiverMinLength = 400f, RiverMaxLength = 800f;
        // 길을 찾을 때의 길이 범위. 굽이를 넣으면 조금 길어진다.
        private const float RouteMin = 415f, RouteMax = 720f;
        /// <summary>강폭의 절반(m). 폭 6~12m이고, 상류 일부만 이보다 좁다.</summary>
        public const float RiverMinHalf = 3f, RiverMaxHalf = 6f;
        private const float RiverSourceHalf = 1.4f;
        /// <summary>폭이 좁아도 되는 상류의 비율.</summary>
        public const float RiverNarrowShare = 0.22f;
        /// <summary>하구 쪽 헤엄 구간: 강 길이의 비율과 최대 길이(m), 물 깊이(m).</summary>
        public const float RiverDeepShare = 0.2f, RiverDeepMax = 150f, RiverDeepDepth = 2.7f;
        /// <summary>물길 가운데가 이보다(m) 깊으면 걸어서 못 건너는 깊은 구간으로 봅니다.</summary>
        public const float RiverWadeDepth = 1.4f;
        /// <summary>깊은 구간 바로 위 여울의 깊이와, 여울이 있어야 하는 거리(m).</summary>
        public const float FordDepth = 0.5f, FordReach = 50f;
        /// <summary>샘 웅덩이가 차지하는 점 수.</summary>
        internal const int SpringPoints = 5;

        private static void PlaceRiver(IslandMap map, List<Site> sites)
        {
            if (map.Mountain == null) return;
            var path = RouteRiver(map, sites);
            if (path == null)
            {
                map.LandmarkErrors.Add("강: 산에서 바다까지 물길을 낼 자리가 없음");
                return;
            }
            var points = ShapeRiver(map, path);
            var river = map.River = new IslandRiver(points, SeedHash.Combine(map.Seed, SeedHash.Id("river-bank")));
            CarveRiver(map, river);
            for (int i = 0; i < points.Count; i += 2)
            {
                // 굽이 안쪽으로 치우친 자갈밭.
                var flow = (points[Math.Min(points.Count - 1, i + 1)].At - points[Math.Max(0, i - 1)].At).normalized;
                float half = points[i].HalfWidth;
                map.GroundMarks.Add(new IslandGroundMark
                {
                    Center = points[i].At + new Vector2(-flow.y, flow.x) * (points[i].Bend * half * 0.7f), Radius = half + 2.6f, Strength = 1f, Kind = IslandGroundKind.Riverbed,
                });
                if (i % 12 == 0) sites.Add(new Site { Center = points[i].At, Radius = points[i].HalfWidth + 8f });
            }
            AddAt(map, IslandLandmarkKind.River, IslandLandmarkKind.Mountain, new Vector3(points[0].At.x, points[0].Surface, points[0].At.y), 0f, RiverSourceHalf, 0f);
        }

        /// <summary>샘에서 바다까지의 길. 오르막과 높은 땅을 피하고 구불거리며, 구조물 자리는 지나지 않습니다.</summary>
        private static List<Vector2> RouteRiver(IslandMap map, List<Site> sites)
        {
            var f = map.Field;
            var m = map.Mountain;
            int n = (int)Math.Ceiling(f.Size / RiverGrid);
            ulong bend = SeedHash.Combine(map.Seed, SeedHash.Id("river-bend"));
            var blocked = new bool[n * n];
            var cost = new float[n * n];
            var height = new float[n * n];
            var wet = new bool[n * n];
            var camp = Camp(map);
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int k = j * n + i;
                    var p = Cell(i, j);
                    height[k] = f.SampleHeight(p.x, p.y);
                    float coast = f.SampleCoast(p.x, p.y);
                    wet[k] = coast <= 0f;
                    cost[k] = 1f + 2.4f * IslandShapeBuilder.N01(ValueNoise.Fbm(bend, p.x / 75f, p.y / 75f, 2)) + Math.Max(0f, height[k] - 3f) * 0.03f;
                    // 바닷가를 따라 흐르면 하구가 여럿처럼 보이고 굽이가 바다를 스친다. 안쪽을 지나다 곧게 빠져나가게 한다.
                    if (coast > 0f) cost[k] += 7f * IslandShapeBuilder.Saturate((48f - coast) / 24f);
                    blocked[k] = !f.Contains(p.x, p.y) || (p - camp).sqrMagnitude < RiverCampGap * RiverCampGap;
                }
            foreach (var s in sites)
                if ((s.Center - m.Center).sqrMagnitude > 1f) Block(s.Center, s.Radius + RiverMargin);
            foreach (var g in map.GroundMarks) Block(g.Center, g.Radius + RiverMargin);

            // 샘 자리 후보를 산 둘레에 두고 한꺼번에 시작해, 바다까지 가장 자연스럽게 내려가는 쪽을 쓴다.
            var dist = new float[n * n];
            var from = new int[n * n];
            var length = new float[n * n];
            for (int k = 0; k < dist.Length; k++)
            {
                dist[k] = float.PositiveInfinity;
                from[k] = -1;
            }
            var heap = new IslandWalkDistance.MinHeap(n * 4);
            for (int a = 0; a < 96; a++)
            {
                var dir = Polar(a * 6.2832f / 48f, 1f);
                var spring = m.Center + dir * (a < 48 ? SpringMin : SpringMax);
                // 등성이 위가 아니라 비탈에서 솟는다.
                float o = m.Out(spring.x, spring.y);
                int k = Index(spring);
                if (o < 0.3f || o > 0.66f || blocked[k] || dist[k] == 0f) continue;
                dist[k] = 0f;
                heap.Push(k, 0f);
            }
            int end = -1;
            while (heap.Count > 0)
            {
                heap.Pop(out int k, out float d);
                if (d > dist[k]) continue;
                int i = k % n, j = k / n;
                var p = Cell(i, j);
                if (f.SampleCoast(p.x, p.y) < -14f && height[k] < -0.8f)
                {
                    end = k;
                    break;
                }
                for (int dj = -1; dj <= 1; dj++)
                    for (int di = -1; di <= 1; di++)
                    {
                        int ii = i + di, jj = j + dj;
                        if (di == 0 && dj == 0 || ii < 0 || jj < 0 || ii >= n || jj >= n) continue;
                        int q = jj * n + ii;
                        if (blocked[q] || wet[k] && !wet[q]) continue;
                        // 너무 가깝거나 먼 바다로는 빠지지 않고, 길이가 맞는 하구를 찾을 때까지 뭍으로만 간다.
                        if (wet[q] && !wet[k] && (length[k] < RouteMin || length[k] > RouteMax)) continue;
                        float step = di != 0 && dj != 0 ? 1.41421356f : 1f;
                        float nd = d + step * cost[q] + Math.Max(0f, height[q] - height[k] + 0.05f) * 6f;
                        if (nd >= dist[q]) continue;
                        dist[q] = nd;
                        from[q] = k;
                        length[q] = length[k] + step * RiverGrid;
                        heap.Push(q, nd);
                    }
            }
            if (end < 0) return null;
            var path = new List<Vector2>();
            for (int k = end; k >= 0; k = from[k]) path.Add(Cell(k % n, k / n));
            path.Reverse();
            // 칸을 따라 꺾인 길을 굽이치는 선으로.
            for (int pass = 0; pass < 3; pass++)
            {
                var soft = new List<Vector2>(path);
                for (int i = 1; i + 1 < path.Count; i++) soft[i] = (path[i - 1] + path[i] * 2f + path[i + 1]) * 0.25f;
                path = soft;
            }
            return Meander(map, sites, Resample(path, RiverStep));

            Vector2 Cell(int i, int j) => new Vector2(f.Origin + (i + 0.5f) * RiverGrid, f.Origin + (j + 0.5f) * RiverGrid);
            int Axis(float v) => Math.Max(0, Math.Min(n - 1, (int)((v - f.Origin) / RiverGrid)));
            int Index(Vector2 p) => Axis(p.y) * n + Axis(p.x);
            void Block(Vector2 c, float r)
            {
                for (int j = Axis(c.y - r); j <= Axis(c.y + r); j++)
                    for (int i = Axis(c.x - r); i <= Axis(c.x + r); i++)
                        if ((Cell(i, j) - c).sqrMagnitude < r * r) blocked[j * n + i] = true;
            }
        }

        private const float MeanderReach = 17f;

        // 길 찾기만으로는 곧게 뻗은 수로처럼 보인다. 산에서는 조금, 평지에서는 크게 좌우로 흔든다.
        private static List<Vector2> Meander(IslandMap map, List<Site> sites, List<Vector2> path)
        {
            const int Ramp = 16;
            int n = path.Count;
            ulong seed = SeedHash.Combine(map.Seed, SeedHash.Id("river-meander"));
            var camp = Camp(map);
            var room = new float[n];
            for (int i = 0; i < n; i++)
            {
                float far = IslandShapeBuilder.Saturate((map.Mountain.Out(path[i].x, path[i].y) - 0.35f) * 1.6f);
                float r = Math.Min(MeanderReach * (0.35f + 0.65f * far), Vector2.Distance(path[i], camp) - RiverCampGap * 0.8f);
                r = Math.Min(r, Math.Abs(map.Field.SampleCoast(path[i].x, path[i].y)) * 0.5f);
                foreach (var s in sites)
                    if ((s.Center - map.Mountain.Center).sqrMagnitude > 1f) r = Math.Min(r, Vector2.Distance(path[i], s.Center) - s.Radius - RiverMargin * 0.7f);
                foreach (var g in map.GroundMarks) r = Math.Min(r, Vector2.Distance(path[i], g.Center) - g.Radius - RiverMargin * 0.7f);
                room[i] = Math.Max(0f, Math.Min(r, Math.Min(i, n - 1 - i) * 0.6f));
            }
            var result = new List<Vector2>(n);
            for (int i = 0; i < n; i++)
            {
                // 구조물 가까이에서 갑자기 꺾이지 않게, 앞뒤에서 가장 좁은 값에 맞춰 천천히 줄인다.
                float amp = room[i];
                for (int k = Math.Max(0, i - Ramp * 2); k <= Math.Min(n - 1, i + Ramp * 2); k++) amp = Math.Min(amp, room[k] + Math.Abs(k - i) * 0.5f);
                var flow = (path[Math.Min(n - 1, i + 6)] - path[Math.Max(0, i - 6)]).normalized;
                float along = i * RiverStep, phase = along / 17f + 2.4f * ValueNoise.Fbm(seed, along / 70f, 0.5f, 2);
                float swing = (float)Math.Sin(phase) * (0.75f + 0.5f * ValueNoise.Fbm(seed, along / 45f, 5.5f, 1));
                result.Add(path[i] + new Vector2(-flow.y, flow.x) * (amp * Mathf.Clamp(swing, -1f, 1f)));
            }
            for (int pass = 0; pass < 2; pass++)
                for (int i = 1; i + 1 < n; i++) result[i] = (result[i - 1] + result[i] * 2f + result[i + 1]) * 0.25f;
            return Resample(result, RiverStep);
        }

        private static List<Vector2> Resample(List<Vector2> path, float step)
        {
            var result = new List<Vector2> { path[0] };
            float left = step;
            for (int i = 1; i < path.Count; i++)
            {
                var a = path[i - 1];
                float length = Vector2.Distance(a, path[i]);
                var dir = length > 1e-4f ? (path[i] - a) / length : Vector2.zero;
                while (length >= left)
                {
                    a += dir * left;
                    length -= left;
                    result.Add(a);
                    left = step;
                }
                left -= length;
            }
            return result;
        }

        // 폭·깊이와 수면 높이. 수면은 하류로 갈수록 낮아지기만 하고, 양쪽 땅보다 늘 낮다.
        private static List<IslandRiverPoint> ShapeRiver(IslandMap map, List<Vector2> path)
        {
            var f = map.Field;
            int n = path.Count;
            ulong seed = SeedHash.Combine(map.Seed, SeedHash.Id("river-width"));
            // 해안선을 처음 지나는 곳 = 하구. 그 뒤는 바닷속으로 잠긴다.
            int mouth = path.FindIndex(p => f.SampleCoast(p.x, p.y) <= 0f);
            if (mouth < 0) mouth = n - 1;
            float total = mouth * RiverStep;
            if (total < RiverMinLength || total > RiverMaxLength) map.LandmarkErrors.Add($"강: 길이 {total:0}m가 {RiverMinLength:0}~{RiverMaxLength:0}m 밖");
            // 해안을 조금 지난 곳까지만 강물로 친다.
            n = Math.Min(n, mouth + 6);
            var points = new List<IslandRiverPoint>(n);
            var bank = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = Math.Min(1f, i / (float)Math.Max(1, mouth)), along = i * RiverStep;
                // 상류는 좁은 개울이고, 아래로는 폭 6~12m 안에서 좁은 여울과 넓은 소가 번갈아 나온다.
                float wide = ValueNoise.Fbm(seed, along / 31f, 0.5f, 2) * 1.5f + 0.5f * ValueNoise.Fbm(seed, along / 11f, 3.5f, 1);
                float narrowest = RiverSourceHalf + (RiverMinHalf - RiverSourceHalf) * Math.Min(1f, t / RiverNarrowShare);
                float widest = 2.6f + (RiverMaxHalf - 2.6f) * Math.Min(1f, t / 0.5f);
                float half = narrowest + Math.Max(0f, widest - narrowest) * IslandShapeBuilder.Saturate(0.45f + 0.15f * t + 0.75f * wide);
                // 샘은 물이 솟아 고인 넓은 웅덩이이고, 좁은 목으로 흘러 나간다.
                if (i < SpringPoints) half = 4.4f - 0.28f * (i - 1.5f) * (i - 1.5f);
                else if (i < SpringPoints + 3) half = 1.2f;
                half = Math.Min(half, RiverMaxHalf);
                // 군데군데 얕은 여울이 있어 동물도 건넌다. 깊은 곳도 허리 아래라 통을 들고 걸어서 건널 수 있다.
                float pool = IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate(0.5f + 1.5f * ValueNoise.Fbm(seed, along / 30f, 7.5f, 1)));
                points.Add(new IslandRiverPoint { At = path[i], HalfWidth = half, Depth = i < SpringPoints ? 0.75f : 0.32f + (0.12f + 0.4f * t) * pool, Bend = BendAt(path, i) });
                var flow = (path[Math.Min(path.Count - 1, i + 1)] - path[Math.Max(0, i - 1)]).normalized;
                var side = new Vector2(-flow.y, flow.x) * (half + 1.5f);
                Vector2 c = path[i], l = c + side, r = c - side;
                float low = Math.Min(f.SampleHeight(c.x, c.y), Math.Min(f.SampleHeight(l.x, l.y), f.SampleHeight(r.x, r.y)));
                // 산에서는 골짜기를 더 깊이 파고 흐른다.
                bank[i] = low - (i < SpringPoints ? 0.9f : 0.35f) - 1.5f * IslandShapeBuilder.Saturate((1f - map.Mountain.Out(c.x, c.y)) * 4f) * Math.Min(1f, i / 12f);
            }
            const int Blend = 5;
            var level = new float[n];
            float run = float.MaxValue;
            for (int i = 0; i < n; i++) level[i] = run = Math.Min(run, bank[i]);
            run = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                float sum = 0f;
                int count = 0;
                for (int k = Math.Max(0, i - Blend); k <= Math.Min(n - 1, i + Blend); k++, count++) sum += level[k];
                run = Math.Min(run, Math.Min(sum / count, bank[i]));
                var p = points[i];
                // 해변 앞에서 한꺼번에 떨어져 폭포가 되지 않게, 하구로 갈수록 바다 높이로 천천히 내려간다.
                run = Math.Min(run, MouthLevel((mouth - i) * RiverStep));
                p.Surface = p.Grade = Math.Max(RiverSeaLevel, run);
                points[i] = p;
            }
            Cascade(points, new DeterministicRandom(SeedHash.Combine(seed, 0xFA11UL)));
            DeepenMouth(points, mouth);
            return points;
        }

        /// <summary>하구의 수면 높이(m). 바다 파도(±0.12m)보다 낮으면 파도가 강물을 뚫고 올라와 구멍처럼 보인다.</summary>
        private const float RiverSeaLevel = 0.2f;

        // 하구에서 away(m)만큼 올라간 곳의 가장 높은 수면.
        private static float MouthLevel(float away)
        {
            const float Slope = 0.025f, Calm = 80f;
            float up = Math.Max(0f, away), over = Math.Max(0f, up - Calm);
            return RiverSeaLevel + up * Slope + over * over * 0.0008f;
        }

        // 하구 쪽 끝은 헤엄쳐야 건너는 깊은 물이고, 바로 위에 걸어서 건너는 얕은 여울이 있다.
        private static void DeepenMouth(List<IslandRiverPoint> points, int mouth)
        {
            const int Ramp = 4, Ford = 8, Gap = 3, Flare = 12;
            int end = Math.Min(points.Count - 1, mouth - 2);
            int start = end - (int)(Math.Min(RiverDeepMax, mouth * RiverStep * RiverDeepShare) * 0.92f / RiverStep);
            for (int i = SpringPoints + 3; i < points.Count; i++)
            {
                var p = points[i];
                if (i >= mouth * RiverNarrowShare) p.HalfWidth = Mathf.Clamp(p.HalfWidth, RiverMinHalf, RiverMaxHalf);
                if (i >= start && i <= end)
                {
                    float k = Math.Min(1f, Math.Min(i - start + 1, end - i + 1) / (float)Ramp);
                    p.Depth += (RiverDeepDepth - p.Depth) * k;
                    p.HalfWidth = Math.Max(p.HalfWidth, RiverMinHalf + 1.6f * k);
                    // 굽이 안쪽에 얕은 자갈밭이 생기면 깊은 물이 끊긴다.
                    p.Bend *= 1f - k;
                }
                else if (i < start - Gap && i >= start - Gap - Ford)
                {
                    p.Depth = Math.Min(p.Depth, FordDepth);
                    p.HalfWidth = Math.Max(p.HalfWidth, 4.6f);
                }
                // 바다로 나가며 넓어진다.
                p.HalfWidth += Math.Max(0f, RiverMaxHalf - p.HalfWidth) * IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((i - (points.Count - 1 - Flare)) / (float)Flare));
                points[i] = p;
            }
        }

        private static float BendAt(List<Vector2> path, int i)
        {
            const int Span = 5;
            if (i < Span || i + Span >= path.Count) return 0f;
            Vector2 a = (path[i] - path[i - Span]).normalized, b = (path[i + Span] - path[i]).normalized;
            return Mathf.Clamp((a.x * b.y - a.y * b.x) * 2.2f, -1f, 1f);
        }

        // 가파른 산에서는 고른 미끄럼틀도, 일정한 계단도 아니게 흐른다. 바위 사이를 거칠게 내려가는 급류가 대부분이고,
        // 사이사이에 크기가 제각각인 작은 폭포와 그 아래 웅덩이가 드문드문 나온다.
        private static void Cascade(List<IslandRiverPoint> points, DeterministicRandom rng)
        {
            int n = points.Count;
            var grade = new float[n];
            for (int i = 0; i < n; i++) grade[i] = points[i].Surface;
            for (int k = 0; k < SpringPoints; k++) Set(k, grade[SpringPoints - 1], 1f, 0f);
            // 급한 비탈의 물은 넓은 장막처럼 퍼지지 않고 좁은 골로 몰린다.
            for (int i = SpringPoints; i < n - 3; i++)
            {
                var p = points[i];
                float narrow = (i > n * RiverNarrowShare ? RiverMinHalf : 1.9f) + 4f * (1f - IslandShapeBuilder.Saturate((grade[i - 3] - grade[i + 3]) / 6f / 0.8f));
                p.HalfWidth = Math.Min(p.HalfWidth, narrow);
                points[i] = p;
            }

            for (int i = SpringPoints; i < n - 10;)
            {
                // 급류: 고른 비탈에서 조금씩만 벗어난다. 낮추기만 하므로 둑보다 높아지지 않는다.
                int rapids = rng.Range(4, 16);
                for (int k = 0; k < rapids && i < n - 10; k++, i++)
                {
                    float fall = grade[i] - grade[i + 1];
                    if (fall > 0.15f) Set(i, grade[i] - fall * rng.Range(0f, 0.6f), rng.Range(0.8f, 1.1f), 0.1f);
                }
                if (i >= n - 10) break;
                // 가파를수록 웅덩이를 짧게 해 폭포가 사람 키를 크게 넘지 않게 한다.
                int length = grade[i] - grade[i + 1] > 0.6f ? 1 : rng.Range(1, 4);
                float drop = grade[i] - grade[i + length];
                if (drop < 0.35f || grade[i] < 1.5f) continue;
                // 아주 가파른 곳에 평평한 웅덩이가 이어지면 계단이 되므로 거의 만들지 않는다.
                if (drop / length > 0.6f && rng.NextFloat() < 0.7f) continue;
                // 폭포 아래 웅덩이: 물이 조금씩 기울어 흘러 나간다.
                float foot = grade[i + length], keep = rng.Range(0.2f, 0.55f);
                var lip = points[i - 1];
                lip.Drop = lip.Surface - (foot + drop * keep);
                points[i - 1] = lip;
                for (int k = 0; k <= length; k++)
                    Set(i + k, foot + drop * keep * (1f - k / (float)length), k == length ? 0.85f : 1.25f, k == 0 ? 0.3f : 0.15f);
                i += length + 1;
            }
            for (int i = 1; i < n; i++)
                if (points[i].Surface > points[i - 1].Surface) Set(i, points[i - 1].Surface, 1f, 0f);

            void Set(int i, float surface, float wide, float deeper)
            {
                var p = points[i];
                p.Surface = surface;
                p.HalfWidth *= wide;
                p.Depth = Math.Min(1f, p.Depth + deeper);
                points[i] = p;
            }
        }

        // 둑 비탈: 높이 1m마다 수평 거리(m), 그 폭의 범위(m).
        private const float RiverBankSlope = 2.4f, RiverBankMin = 3f, RiverBankMax = 34f;
        /// <summary>둑이 고른 폭·높이를 따르는 데 걸리는 물가로부터의 거리(m)와, 고르게 펼 때 앞뒤로 보는 점 수(2m 간격).</summary>
        private const float BankSettle = 5f;
        private const int BankCalm = 8;

        /// <summary>강바닥을 파고, 물가에서 원래 땅까지 비탈을 이어 줍니다.</summary>
        private static void CarveRiver(IslandMap map, IslandRiver river)
        {
            var f = map.Field;
            int n = f.Resolution, r = (int)Math.Ceiling((RiverMaxHalf * 1.3f + RiverBankMax) / f.Cell);
            // 강폭은 몇 m마다 여울·소로 바뀌고 수면은 급류·폭포로 층이 진다. 둑 비탈이 이걸 그대로 따르면
            // 물가의 들쭉날쭉함이 산비탈 끝까지 번져 주름(지그재그)이 생긴다. 물가에서 조금만 벗어나면 고른 폭·높이를 따른다.
            int count = river.Points.Count;
            var calmHalf = new float[count];
            var calmGrade = new float[count];
            for (int i = 0; i < count; i++)
            {
                float sumHalf = 0f, sumGrade = 0f;
                int c = 0;
                for (int k = Math.Max(0, i - BankCalm); k <= Math.Min(count - 1, i + BankCalm); k++, c++) sumHalf += river.Points[k].HalfWidth;
                calmHalf[i] = sumHalf / c;
                // 위쪽 점만 평균 내면 수면이 하류로 낮아지기만 하므로 늘 그 자리 수면보다 높다(둑이 물보다 낮아지지 않는다).
                c = 0;
                for (int k = Math.Max(0, i - BankCalm); k <= i; k++, c++) sumGrade += river.Points[k].Grade;
                calmGrade[i] = sumGrade / c;
            }
            var near = new Dictionary<int, (float Edge, float Half, float Surface, float Depth, float Inner, float Grade, float Calm)>();
            for (int s = 0; s + 1 < river.Points.Count; s++)
            {
                IslandRiverPoint a = river.Points[s], b = river.Points[s + 1];
                int ix = (int)((a.At.x - f.Origin) / f.Cell), iz = (int)((a.At.y - f.Origin) / f.Cell);
                for (int z = Math.Max(0, iz - r); z <= Math.Min(n - 1, iz + r); z++)
                    for (int x = Math.Max(0, ix - r); x <= Math.Min(n - 1, ix + r); x++)
                    {
                        int i = f.Index(x, z);
                        if (f.Coast[i] <= 0f) continue;
                        float d = river.Distance(s, f.Origin + x * f.Cell, f.Origin + z * f.Cell, out float t);
                        float half = a.HalfWidth + (b.HalfWidth - a.HalfWidth) * t, edge = d - half;
                        // 고른 폭으로 잰 거리는 실제보다 조금 짧을 수 있어, 둑 끝에 턱이 남지 않게 조금 더 넓게 본다.
                        if (edge > RiverBankMax + 4f || near.TryGetValue(i, out var old) && old.Edge <= edge) continue;
                        // 굽이 안쪽이면 +, 바깥쪽이면 -.
                        Vector2 ab = b.At - a.At;
                        float side = ab.x * (f.Origin + z * f.Cell - a.At.y) - ab.y * (f.Origin + x * f.Cell - a.At.x);
                        float inner = Math.Sign(side) * Math.Min(1f, d / half) * (a.Bend + (b.Bend - a.Bend) * t);
                        // 물가에서 멀어질수록 고른 강폭에서 잰 거리로 바꾼다. 안쪽으로 너무 당겨지지 않게 실제 거리의 절반 아래로는 내리지 않는다.
                        float calm = d - (calmHalf[s] + (calmHalf[s + 1] - calmHalf[s]) * t);
                        calm = edge > 0f ? Math.Max(edge * 0.5f, edge + (calm - edge) * IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate(edge / BankSettle))) : edge;
                        float grade = calmGrade[s] + (calmGrade[s + 1] - calmGrade[s]) * t;
                        near[i] = (edge, half, river.SurfaceAt(s + t, f.Origin + x * f.Cell, f.Origin + z * f.Cell), a.Depth + (b.Depth - a.Depth) * t, inner, grade, calm);
                    }
            }
            foreach (var kv in near)
            {
                var c = kv.Value;
                float h = f.Heights[kv.Key], to;
                // 물가만 들쭉날쭉하게 하고, 둑 위로 올라갈수록 흔들림을 줄인다.
                float ragged = river.Ragged(f.Origin + kv.Key % n * f.Cell, f.Origin + kv.Key / n * f.Cell, c.Half);
                c.Edge -= ragged;
                if (c.Edge > 0f) c.Edge = c.Calm - ragged * (1f - IslandShapeBuilder.Saturate(c.Calm / BankSettle));
                if (c.Edge <= 0f)
                {
                    // 굽이 안쪽은 얕은 자갈밭, 바깥쪽은 깊게 파인 물길.
                    float k = Math.Max(0f, 1f + c.Edge / c.Half), depth = c.Depth * (1f - 0.75f * Math.Max(0f, c.Inner) + 0.3f * Math.Max(0f, -c.Inner));
                    to = c.Surface - 0.02f - depth * (1f - k * k * k);
                }
                else
                {
                    // 물가는 폭포 턱을 따르고, 조금만 벗어나면 턱 없는 고른 비탈로 이어진다.
                    // 고르게 편 높이가 낮은 쪽 둑의 원래 땅보다 높으면 강가에 둑이 솟으므로 원래 땅 높이를 넘지 않는다.
                    float lip = c.Surface + 0.12f + Math.Max(0f, Math.Min(c.Grade, h) - c.Surface) * IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate(c.Edge / BankSettle)), width = Mathf.Clamp(Math.Abs(h - lip) * RiverBankSlope * (1f + 0.9f * Math.Max(0f, c.Inner) - 0.35f * Math.Max(0f, -c.Inner)), RiverBankMin, RiverBankMax);
                    if (c.Edge >= width) continue;
                    to = lip + (h - lip) * IslandShapeBuilder.Smooth(c.Edge / width);
                }
                f.Heights[kv.Key] = Mathf.Clamp(to, f.MinY + 0.5f, f.MaxY - 0.5f);
            }
        }
    }
}
