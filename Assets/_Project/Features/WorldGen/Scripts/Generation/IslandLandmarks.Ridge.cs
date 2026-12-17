using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    // 섬 안쪽을 가로지르는 산줄기(GDD 6-4). 기믹 자리를 고를 때 들어갈 공간이 있는지 먼저 보고, 자리를 다듬은 뒤 실제로 올린다.
    public static partial class IslandLandmarks
    {
        /// <summary>정상의 해발 높이(m). 절벽 고원(약 74m)보다 낮다.</summary>
        public const float SummitMin = 40f, SummitMax = 60f;
        /// <summary>나무 없는 민둥 봉우리의 반지름(m).</summary>
        public const float SummitBald = 20f;
        public const int MinPasses = 2;
        /// <summary>고개는 정상보다 이만큼(m) 넘게 낮다.</summary>
        public const float PassDrop = 14f;
        /// <summary>시작 위치와 처음 만나는 연료통 해안(200m 안) 사이에 산줄기가 끼지 않게 두는 거리(m).</summary>
        public const float RidgeCampGap = 215f;

        private const float CrestStep = 20f, CrestSpan = 165f, CrestMax = 320f;
        // 산자락이 바다·구조물에 닿지 않고 들어가야 하는 폭: 정상 / 나머지 등성이.
        private const float SummitRoom = 92f, CrestRoom = 52f, CrestWidest = 118f, RidgeShore = 26f;

        private sealed class RidgePlan
        {
            public float Score;
            public List<Vector2> Line;
            public List<float> Room;
            public int Summit;
        }

        private static readonly float[] Turns = { 0f, -6f, 6f, -11f, 11f };

        /// <summary>정상 자리와 방향을 훑어, 양쪽으로 고개 하나와 낮은 봉우리 하나씩 들어갈 만큼 길게 뻗는 자리를 찾습니다. 없으면 null.</summary>
        private static RidgePlan PlanRidge(IslandMap map, List<Site> sites)
        {
            var f = map.Field;
            var camp = Camp(map);
            var keepOut = new List<Site>(sites) { new Site { Center = camp, Radius = RidgeCampGap } };
            // 시작 해안에서 큰 나무를 보는 선을 산줄기가 막지 않게 한다.
            foreach (var s in sites)
                if (Math.Abs(s.Radius - TreeRoom) < 0.01f)
                    for (float t = 0f; t <= 1f; t += 0.05f) keepOut.Add(new Site { Center = Vector2.Lerp(camp, s.Center, t), Radius = 8f });

            int n = (int)Math.Ceiling(f.Size / CrestStep);
            var room = new float[n * n];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    var p = new Vector2(f.Origin + i * CrestStep, f.Origin + j * CrestStep);
                    float r = f.Contains(p.x, p.y) && f.SampleRegion(p.x, p.y) == 1 ? f.SampleCoast(p.x, p.y) - RidgeShore : 0f;
                    foreach (var s in keepOut)
                    {
                        if (r < CrestRoom) break;
                        r = Math.Min(r, Vector2.Distance(p, s.Center) - s.Radius);
                    }
                    room[j * n + i] = r;
                }

            RidgePlan best = null;
            const int Directions = 24;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    float own = room[j * n + i];
                    if (own < SummitRoom) continue;
                    var at = new Vector2(f.Origin + i * CrestStep, f.Origin + j * CrestStep);
                    float hidden = HiddenHeight(map, at, 46f, 2f);
                    if (hidden > 4f) continue;
                    var arms = new List<Vector2>[Directions];
                    for (int k = 0; k < Directions; k++) arms[k] = Arm(at, k * 360f / Directions);
                    for (int k = 0; k < Directions; k++)
                        for (int o = k + 1; o < Directions; o++)
                        {
                            // 두 팔은 거의 반대로 뻗는다(최대 45도까지 꺾임).
                            if (arms[k] == null || arms[o] == null || Math.Abs(o - k - Directions / 2) > 3) continue;
                            float length = (arms[k].Count + arms[o].Count) * CrestStep;
                            float score = length + Math.Min(own, CrestWidest) - hidden * 60f;
                            if (best != null && score <= best.Score) continue;
                            var line = new List<Vector2>(arms[k]);
                            line.Reverse();
                            int summit = line.Count;
                            line.Add(at);
                            line.AddRange(arms[o]);
                            best = new RidgePlan { Score = score, Line = line, Summit = summit };
                        }
                }
            if (best == null) return null;
            best.Room = new List<float>(best.Line.Count);
            foreach (var p in best.Line) best.Room.Add(Room(p));
            return best;

            float Room(Vector2 p)
            {
                float u = (p.x - f.Origin) / CrestStep, v = (p.y - f.Origin) / CrestStep;
                int i = (int)Math.Floor(u), j = (int)Math.Floor(v);
                if (i < 0 || j < 0 || i + 1 >= n || j + 1 >= n) return 0f;
                u -= i;
                v -= j;
                float a = room[j * n + i] * (1f - u) + room[j * n + i + 1] * u, b = room[(j + 1) * n + i] * (1f - u) + room[(j + 1) * n + i + 1] * u;
                return a * (1f - v) + b * v;
            }

            // 한쪽 팔: 조금씩 방향을 틀며 자리가 넓은 쪽으로 뻗는다. 고개와 봉우리 하나가 못 들어가면 null.
            List<Vector2> Arm(Vector2 from, float heading)
            {
                var line = new List<Vector2>();
                var p = from;
                while (line.Count * CrestStep < CrestMax)
                {
                    float top = float.MinValue, turn = 0f;
                    foreach (float t in Turns)
                    {
                        var q = p + Turn(new Vector2(CrestStep, 0f), heading + t);
                        float value = Math.Min(Room(q), Room(q + (q - p)) + 8f) - Math.Abs(t) * 0.4f;
                        if (value <= top) continue;
                        top = value;
                        turn = t;
                    }
                    heading += turn;
                    p += Turn(new Vector2(CrestStep, 0f), heading);
                    if (Room(p) < CrestRoom) break;
                    line.Add(p);
                }
                return line.Count * CrestStep >= CrestSpan ? line : null;
            }
        }

        private static void PlaceRidge(IslandMap map, List<Site> sites)
        {
            var f = map.Field;
            var plan = PlanRidge(map, sites);
            if (plan == null)
            {
                map.LandmarkErrors.Add("산줄기: 자리가 없음");
                return;
            }
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("ridge-line")));
            float summit = rng.Range(48f, 57f);
            var passes = new List<Vector2>();
            int count = plan.Line.Count;
            var height = new float[count];
            height[plan.Summit] = summit;
            foreach (int side in new[] { -1, 1 })
            {
                int length = side < 0 ? plan.Summit : count - 1 - plan.Summit;
                // 정상 → 고개 → 낮은 봉우리 → (길면 고개와 봉우리 하나 더) → 산자락.
                int humps = length * CrestStep >= 270f ? 2 : 1, from = 0;
                float high = summit;
                for (int h = 0; h < humps; h++)
                {
                    int end = length * (h + 1) / humps, pass = from + Math.Max(4, (int)Math.Round((end - from) * rng.Range(0.5f, 0.6f)));
                    float low = summit * rng.Range(0.34f, 0.44f), next = summit * rng.Range(0.58f, 0.7f) * (1f - 0.12f * h);
                    for (int k = from + 1; k <= pass; k++) height[plan.Summit + side * k] = high + (low - high) * IslandShapeBuilder.Smooth((k - from) / (float)(pass - from));
                    for (int k = pass + 1; k <= end; k++) height[plan.Summit + side * k] = low + (next - low) * IslandShapeBuilder.Smooth((k - pass) / (float)(end - pass));
                    passes.Add(plan.Line[plan.Summit + side * pass]);
                    from = end;
                    high = next;
                }
            }
            var crest = new List<IslandCrestPoint>(count);
            for (int k = 0; k < count; k++)
            {
                // 낮은 곳은 폭도 좁다. 비탈이 35도를 크게 넘지 않는 폭을 지키되 주어진 자리를 넘지 않는다.
                float width = Mathf.Clamp(height[k] * 2.25f, 60f, CrestWidest);
                crest.Add(new IslandCrestPoint { At = plan.Line[k], Height = height[k], Width = Math.Min(width, Math.Max(CrestRoom, plan.Room[k])) });
            }
            var mountain = map.Mountain = new IslandMountain(plan.Line[plan.Summit], crest, passes, SeedHash.Combine(map.Seed, SeedHash.Id("ridge-foot")));
            f.MaxY = Math.Max(f.MaxY, SummitMax + 20f);
            var at = mountain.Center;
            ulong folds = SeedHash.Combine(map.Seed, SeedHash.Id("ridge-folds")), rough = SeedHash.Combine(map.Seed, SeedHash.Id("ridge-rough"));
            Stamp(f, at.x, at.y, mountain.MaxReach, (x, z, h) =>
            {
                float y = mountain.Raise(x, z, h), up = y - h;
                if (up <= 0.01f) return h;
                // 등성이에서 흘러내린 골과 잔 굴곡. 정상 둘레는 고르게 남긴다.
                float dx = x - at.x, dz = z - at.y, calm = IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate(((float)Math.Sqrt(dx * dx + dz * dz) - 14f) / 40f));
                return y + calm * Math.Min(1f, up / 10f) * (4.5f * ValueNoise.Fbm(folds, x / 58f, z / 58f, 2) + 1.8f * ValueNoise.Fbm(rough, x / 22f, z / 22f, 2));
            });
            float top = f.SampleHeight(at.x, at.y);
            AddAt(map, IslandLandmarkKind.Mountain, IslandLandmarkKind.Mountain, new Vector3(at.x, top, at.y), 0f, SummitBald, top);
        }

        /// <summary>산비탈에 연못이 걸리지 않게 산줄기 자리를 적습니다. 강은 산에서 시작하므로 강을 낸 뒤에 부릅니다.</summary>
        private static void ReserveRidge(IslandMap map, List<Site> sites)
        {
            if (map.Mountain == null) return;
            foreach (var c in map.Mountain.Crest) sites.Add(new Site { Center = c.At, Radius = c.Width * 0.85f });
        }
    }
}
