using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    // 큰 구조물 다섯 곳의 자리를 한꺼번에 고른다. 지형은 아직 바꾸지 않는다.
    public static partial class IslandLandmarks
    {
        private sealed class Plan
        {
            public Vector2? Wolf, Boar, Cave, Tree, Plateau;
        }

        private struct Spot
        {
            public Vector2 At;
            public float Bearing;
            /// <summary>낮을수록 좋음(땅을 덜 고쳐도 되는 자리 등).</summary>
            public float Cost;
        }

        // 서로 겹치지 않게 비우는 반지름. 서식지는 활동 범위 밖 길 중간 잔해까지 들어가게 조금 넓다.
        private const float WolfRoom = WolfNightRadius + 8f, BoarRoom = HabitatRadius + 8f, CaveRoom = 20f,
            TreeRoom = TreeClearing + 6f, PlateauRoom = PlateauHalfLength + 14f;

        // 조건을 푸는 단계. 여유(Slack)가 음수면 거리대를 그만큼 안쪽으로 좁혀, 땅을 다듬은 뒤 길이 조금 달라져도 벗어나지 않게 한다.
        // 모양이 나쁜 섬에서도 구조물이 빠지지 않게 하되, 앞 단계에서 찾은 시드만 검증을 통과한다.
        private static readonly (float WolfCoast, float BoarCoast, float Angle, float Slack)[] Loosen =
        {
            (172f, 126f, 50f, -25f), (164f, 118f, 35f, -25f), (125f, 95f, 25f, 60f), (95f, 80f, 12f, 250f), (70f, 60f, 0f, 1200f),
        };

        // 기믹끼리 곧은 거리. 걷는 길은 이보다 조금 길다.
        private const float GimmickStraight = GimmickApart - 70f;
        // 산줄기까지 들어가는 조합을 몇 개까지 견줘 볼지.
        private const int PlansToCompare = 5;

        private static bool Neighbours(List<(Vector2 At, float Room)> used)
        {
            for (int i = 0; i < used.Count; i++)
            {
                float near = float.MaxValue;
                for (int j = 0; j < used.Count; j++)
                    if (i != j) near = Math.Min(near, Vector2.Distance(used[i].At, used[j].At));
                if (near > GimmickStraight) return false;
            }
            return true;
        }

        private static Plan ChooseSites(IslandMap map, DeterministicRandom rng, List<Site> sites, IslandWalkDistance walk)
        {
            var f = map.Field;
            var camp = Camp(map);
            var spots = Scan(map, walk);
            var best = new Plan();
            int bestCount = -1, compared = 0;
            float bestRidge = 0f;
            foreach (var level in Loosen)
            {
                float slack = level.Slack;
                var wolf = new List<Spot>();
                var boar = new List<Spot>();
                var cave = new List<Spot>();
                var tree = new List<Spot>();
                var plateau = new List<Spot>();
                foreach (var s in spots)
                {
                    var p = s.At;
                    float d = s.Walk, coast = s.Coast, y = s.Height;
                    var spot = new Spot { At = p, Bearing = Bearing(p - camp) };
                    if (d >= MidMin - slack && d <= MidMax + slack && y < 45f)
                    {
                        if (coast >= level.WolfCoast && Clear(sites, p, WolfRoom)) wolf.Add(With(spot, Relief(f, p.x, p.y, WolfNightRadius, out _)));
                        if (coast >= level.BoarCoast && Clear(sites, p, BoarRoom)) boar.Add(With(spot, Relief(f, p.x, p.y, HabitatRadius, out _)));
                        if (coast >= 32f && s.Slope < 14f && Clear(sites, p, CaveRoom))
                        {
                            float relief = Relief(f, p.x, p.y, 16f, out _);
                            if (relief < 5f + Math.Max(0f, slack) * 0.05f) cave.Add(With(spot, relief));
                        }
                    }
                    if (d >= NearMin - Math.Min(slack, 200f) && d <= NearMax + slack && coast >= TreeClearing + 6f && Clear(sites, p, TreeRoom))
                    {
                        float relief = Relief(f, p.x, p.y, TreeClearing, out _);
                        // 시작 해안에서 꼭대기가 보이는 자리가 먼저다(L01 5-3).
                        float hidden = HiddenHeight(map, p, 2.5f);
                        if (relief < 18f) tree.Add(With(spot, relief + hidden * 8f + Math.Max(0f, Vector2.Distance(p, camp) - 480f) * 0.05f));
                    }
                    if (d >= FarMin - slack && d <= FarMax + slack && coast >= PlateauRoom && y >= 2f && Clear(sites, p, PlateauRoom))
                    {
                        float relief = Relief(f, p.x, p.y, PlateauRoom - 4f, out _);
                        // 고지대(L02 5장): 높은 땅일수록 먼저.
                        if (relief < 14f + Math.Max(0f, slack) * 0.02f) plateau.Add(With(spot, relief - y * 1.2f));
                    }
                }
                foreach (var list in new[] { wolf, boar, cave, tree, plateau }) list.Sort((a, b) => a.Cost.CompareTo(b.Cost));
                for (int attempt = 0; attempt < 720; attempt++)
                {
                    var plan = new Plan();
                    var used = new List<(Vector2 At, float Room)>();
                    var mid = new List<float>();
                    // 고를 수 있는 자리가 가장 적은 늑대 서식지부터.
                    plan.Wolf = Pick(wolf, rng, used, WolfRoom, mid, level.Angle, attempt / 3);
                    plan.Boar = Pick(boar, rng, used, BoarRoom, mid, level.Angle, attempt / 3);
                    plan.Cave = Pick(cave, rng, used, CaveRoom, mid, level.Angle, attempt / 3);
                    plan.Tree = Pick(tree, rng, used, TreeRoom, null, 0f, attempt / 3);
                    plan.Plateau = Pick(plateau, rng, used, PlateauRoom, null, 0f, attempt / 3);
                    if (bestRidge <= 0f && used.Count > bestCount)
                    {
                        bestCount = used.Count;
                        best = plan;
                    }
                    if (used.Count < 5 || !Neighbours(used)) continue;
                    // 다 놓이는 조합 몇 개 중에서 산줄기가 가장 길게 들어가는 것을 쓴다.
                    var all = new List<Site>(sites);
                    foreach (var u in used) all.Add(new Site { Center = u.At, Radius = u.Room });
                    var ridge = PlanRidge(map, all);
                    if (ridge == null) continue;
                    if (ridge.Score > bestRidge)
                    {
                        bestRidge = ridge.Score;
                        best = plan;
                    }
                    if (++compared == PlansToCompare) return best;
                }
                if (bestRidge > 0f) return best;
            }
            if (best.Wolf == null) map.LandmarkErrors.Add("늑대 서식지: 자리가 없음");
            if (best.Boar == null) map.LandmarkErrors.Add("멧돼지 서식지: 자리가 없음");
            if (best.Cave == null) map.LandmarkErrors.Add("동굴: 자리가 없음");
            if (best.Tree == null) map.LandmarkErrors.Add("큰 나무: 자리가 없음");
            if (best.Plateau == null) map.LandmarkErrors.Add("절벽 고원: 자리가 없음");
            return best;
        }

        private static Spot With(Spot s, float cost)
        {
            s.Cost = cost;
            return s;
        }

        // 좋은 자리부터 조금씩 범위를 넓혀 가며 시드로 하나 고른다.
        private static Vector2? Pick(List<Spot> spots, DeterministicRandom rng, List<(Vector2 At, float Room)> used, float room,
            List<float> mid, float degrees, int attempt)
        {
            int pool = Math.Min(spots.Count, Math.Max(6, spots.Count * (attempt + 12) / 200));
            for (int tries = 0; tries < 16 && pool > 0; tries++)
            {
                var s = spots[rng.Range(0, pool)];
                bool ok = true;
                foreach (var u in used)
                    if ((u.At - s.At).sqrMagnitude < (u.Room + room) * (u.Room + room)) ok = false;
                if (mid != null)
                    foreach (float b in mid)
                        if (Math.Abs(Mathf.DeltaAngle(b, s.Bearing)) < degrees) ok = false;
                if (!ok) continue;
                used.Add((s.At, room));
                mid?.Add(s.Bearing);
                return s.At;
            }
            return null;
        }

        private static List<(Vector2 At, float Walk, float Coast, float Height, float Slope)> Scan(IslandMap map, IslandWalkDistance walk)
        {
            var f = map.Field;
            const float Step = 12f;
            var spots = new List<(Vector2, float, float, float, float)>();
            int cells = (int)Math.Ceiling(f.Size / Step);
            for (int j = 0; j < cells; j++)
                for (int i = 0; i < cells; i++)
                {
                    var p = new Vector2(f.Origin + (i + 0.5f) * Step, f.Origin + (j + 0.5f) * Step);
                    if (!f.Contains(p.x, p.y) || f.SampleRegion(p.x, p.y) != 1) continue;
                    float coast = f.SampleCoast(p.x, p.y);
                    if (coast < 30f) continue;
                    float d = walk.At(p);
                    if (float.IsPositiveInfinity(d)) continue;
                    spots.Add((p, d, coast, f.SampleHeight(p.x, p.y), f.SampleSlope(p.x, p.y)));
                }
            return spots;
        }

        /// <summary>시작 해안에서 보여야 하는 큰 나무 윗부분의 길이(m).</summary>
        public const float TreeShown = 8f;

        /// <summary>시작 위치에 선 사람 눈에서 큰 나무 윗부분까지의 선을 땅과 그 위 덤불이 얼마나(m) 가리는지. 0이면 보입니다. 자리를 고를 때는 땅을 다듬으며 달라질 몫을 margin(m)으로 더 봅니다.</summary>
        public static float HiddenHeight(IslandMap map, Vector2 tree, float margin = 0f) =>
            HiddenHeight(map, tree, map.Field.SampleHeight(tree.x, tree.y) + TreeHeight - TreeShown - margin, 0f);

        /// <summary>시작 위치에 선 사람 눈에서 (at, top 높이)까지의 선을 땅과 덤불이 가리는 높이(m). 끝의 near(m) 안은 목표가 선 봉우리 자신이라 보지 않습니다.</summary>
        public static float HiddenHeight(IslandMap map, Vector2 at, float top, float near)
        {
            var f = map.Field;
            var eye = new Vector2(map.SpawnPosition.x, map.SpawnPosition.z);
            float from = map.SpawnPosition.y + 1.6f, to = top;
            float length = Vector2.Distance(eye, at);
            float worst = 0f;
            const int Steps = 60;
            for (int i = 1; i < Steps; i++)
            {
                float t = i / (float)Steps;
                if ((1f - t) * length < near) break;
                var p = Vector2.Lerp(eye, at, t);
                // 모래밭을 벗어나면 덤불이 있다.
                float brush = 2.5f * IslandShapeBuilder.Saturate((t * length - 30f) / 30f);
                worst = Math.Max(worst, f.SampleHeight(p.x, p.y) + brush - (from + (to - from) * t));
            }
            return worst;
        }
    }
}
