using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    // 시작 위치에서 기믹으로 걷는 길 중간에 들를 곳(GDD 6-4): 화물 잔해 무리, 바위틈 샘과 바나나, 사냥감 풀밭.
    public static partial class IslandLandmarks
    {
        /// <summary>들를 곳이 길에서 떨어져도 되는 거리(m).</summary>
        public const float WaypointReach = 40f;
        /// <summary>길에서 들를 곳(또는 시작 위치·기믹) 사이가 이보다(m) 벌어지면 검증에서 떨어집니다. 걸어서 2분(약 300m)이 목표입니다.</summary>
        public const float WaypointGapMax = 400f;
        public const int CargoPiles = 3, BananaSpringsMax = 2, GameMeadowsMax = 2;
        /// <summary>들를 곳 수의 범위.</summary>
        public const int WaypointsMin = 5, WaypointsMax = CargoPiles + BananaSpringsMax + GameMeadowsMax;
        /// <summary>화물 잔해가 흩어진 반지름과 사냥감 풀밭의 반지름(m).</summary>
        public const float PileRadius = 5f, MeadowRadius = 25f;
        /// <summary>바위틈 샘의 반지름과 깊이(m).</summary>
        public const float SpringRadius = 1.5f, SpringDepth = 0.55f;

        private const float WaypointGap = 300f, WaypointCampGap = 150f, WaypointApart = 110f;

        public static bool IsWaypoint(IslandLandmarkKind kind) =>
            kind == IslandLandmarkKind.CargoPile || kind == IslandLandmarkKind.BananaSpring || kind == IslandLandmarkKind.GameMeadow;

        public static bool IsGimmick(IslandLandmarkKind kind) =>
            kind == IslandLandmarkKind.BigTree || kind == IslandLandmarkKind.Cave || kind == IslandLandmarkKind.BoarHabitat
            || kind == IslandLandmarkKind.WolfHabitat || kind == IslandLandmarkKind.Plateau;

        /// <summary>시작 위치에서 각 기믹으로 걷는 길(점 사이 약 2m).</summary>
        internal static List<(IslandLandmarkKind To, List<Vector2> Path)> GimmickPaths(IslandMap map, IslandWalkDistance walk)
        {
            var paths = new List<(IslandLandmarkKind, List<Vector2>)>();
            foreach (var l in map.Landmarks)
            {
                if (!IsGimmick(l.Kind)) continue;
                var path = new List<Vector2>();
                if (!walk.PathTo(WalkTarget(map, l), path) || path.Count < 2) continue;
                if ((path[0] - Camp(map)).sqrMagnitude > (path[path.Count - 1] - Camp(map)).sqrMagnitude) path.Reverse();
                paths.Add((l.Kind, Resample(path, 4f)));
            }
            return paths;
        }

        /// <summary>path 위에서 at에 가장 가까운 곳까지 걸은 거리(m). 길에서 WaypointReach보다 멀면 -1.</summary>
        internal static float AlongPath(List<Vector2> path, Vector2 at)
        {
            float best = WaypointReach * WaypointReach;
            int found = -1;
            for (int i = 0; i < path.Count; i++)
            {
                float d = (path[i] - at).sqrMagnitude;
                if (d > best) continue;
                best = d;
                found = i;
            }
            return found < 0 ? -1f : found * 4f;
        }

        /// <summary>길 위의 들를 곳들(stops, m) 사이에서 가장 긴 빈 구간(m).</summary>
        internal static float LongestGap(List<float> stops, float length)
        {
            stops.Sort();
            float last = 0f, longest = 0f;
            foreach (float s in stops)
            {
                longest = Math.Max(longest, s - last);
                last = s;
            }
            return Math.Max(longest, length - last);
        }

        private static void PlaceWaypoints(IslandMap map, List<Site> sites)
        {
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("waypoints")));
            var walk = WalkAround(map);
            var paths = GimmickPaths(map, walk);
            var stops = new List<List<float>>();
            foreach (var _ in paths) stops.Add(new List<float>());
            var candidates = new List<Vector2>();
            foreach (var (_, path) in paths)
                for (int i = 30; i + 8 < path.Count; i += 4)
                    for (int k = 0; k < 6; k++)
                    {
                        var p = path[i] + Polar(rng.Range(0f, 6.2832f), rng.Range(9f, 33f));
                        if (walk.At(p) >= WaypointCampGap && walk.At(p) < FarMax) candidates.Add(p);
                    }

            var left = new Dictionary<IslandLandmarkKind, int>
            {
                { IslandLandmarkKind.CargoPile, CargoPiles }, { IslandLandmarkKind.BananaSpring, BananaSpringsMax }, { IslandLandmarkKind.GameMeadow, GameMeadowsMax },
            };
            var placed = new List<Vector2>();
            // 자리를 가리는 풀밭과 샘을 하나씩 먼저 정하고, 나머지는 가장 길게 빈 구간부터 메운다.
            var order = new[]
            {
                new[] { IslandLandmarkKind.GameMeadow }, new[] { IslandLandmarkKind.BananaSpring }, new[] { IslandLandmarkKind.CargoPile },
                new[] { IslandLandmarkKind.CargoPile }, new[] { IslandLandmarkKind.CargoPile },
                new[] { IslandLandmarkKind.BananaSpring, IslandLandmarkKind.GameMeadow }, new[] { IslandLandmarkKind.BananaSpring, IslandLandmarkKind.GameMeadow },
            };
            for (int turn = 0; turn < order.Length; turn++)
            {
                float now = Waste(null);
                if (turn >= WaypointsMin && now <= 0f) break;
                float best = float.MinValue;
                var at = Vector2.zero;
                var kind = IslandLandmarkKind.CargoPile;
                foreach (var p in candidates)
                {
                    if (!Apart(p)) continue;
                    float gain = now - Waste(p);
                    if (gain <= best) continue;
                    foreach (var k in order[turn])
                        if (left[k] > 0 && WaypointFits(map, sites, p, k))
                        {
                            best = gain;
                            at = p;
                            kind = k;
                            break;
                        }
                }
                if (best == float.MinValue)
                {
                    if (turn < WaypointsMin) map.LandmarkErrors.Add($"들를 곳: {order[turn][0]} 자리가 없음");
                    continue;
                }
                if (turn >= WaypointsMin && best <= 0f) break;
                left[kind]--;
                placed.Add(at);
                for (int i = 0; i < paths.Count; i++)
                {
                    float s = AlongPath(paths[i].Path, at);
                    if (s >= 0f) stops[i].Add(s);
                }
                PutWaypoint(map, rng, sites, at, kind);
            }

            bool Apart(Vector2 p)
            {
                foreach (var q in placed)
                    if ((p - q).sqrMagnitude < WaypointApart * WaypointApart) return false;
                return true;
            }

            // 길마다 300m보다 길게 빈 구간의 합. 길수록 크게 친다. extra는 하나 더 놓아 보는 자리.
            float Waste(Vector2? extra)
            {
                float sum = 0f;
                for (int i = 0; i < paths.Count; i++)
                {
                    var on = new List<float>(stops[i]);
                    float s = extra.HasValue ? AlongPath(paths[i].Path, extra.Value) : -1f;
                    if (s >= 0f) on.Add(s);
                    on.Add(paths[i].Path.Count * 4f);
                    on.Sort();
                    float last = 0f;
                    foreach (float v in on)
                    {
                        float over = Math.Max(0f, v - last - WaypointGap);
                        sum += over * over;
                        last = v;
                    }
                }
                return sum;
            }
        }

        private static bool WaypointFits(IslandMap map, List<Site> sites, Vector2 p, IslandLandmarkKind kind)
        {
            var f = map.Field;
            float radius, coast, relief;
            switch (kind)
            {
                case IslandLandmarkKind.GameMeadow: (radius, coast, relief) = (MeadowRadius, 34f, 9f); break;
                // 샘 둘레 바나나가 자랄 자리까지 본다.
                case IslandLandmarkKind.BananaSpring: (radius, coast, relief) = (13f, 30f, 5f); break;
                default: (radius, coast, relief) = (PileRadius + 2f, 14f, 3f); break;
            }
            if (f.SampleRegion(p.x, p.y) != 1 || f.SampleCoast(p.x, p.y) < coast || f.SampleHeight(p.x, p.y) < 1.4f) return false;
            if (!Clear(sites, p, radius, 3f)) return false;
            if (map.River != null && map.River.Near(p.x, p.y, radius + 3f, out _, out _)) return false;
            foreach (var g in map.GroundMarks)
                if ((g.Center - p).sqrMagnitude < (g.Radius + radius) * (g.Radius + radius)) return false;
            return Relief(f, p.x, p.y, radius, out _) < relief;
        }

        private static void PutWaypoint(IslandMap map, DeterministicRandom rng, List<Site> sites, Vector2 p, IslandLandmarkKind kind)
        {
            switch (kind)
            {
                case IslandLandmarkKind.CargoPile:
                    Add(map, kind, kind, p, 0f, PileRadius, 0f);
                    sites.Add(new Site { Center = p, Radius = PileRadius + 2f });
                    // 사람 키보다 낮은 짐 서너 개가 한데 흩어져 있다. 가까이서 하나씩 뒤진다.
                    int count = rng.Range(3, 5);
                    float turn = rng.Range(0f, 6.2832f);
                    for (int i = 0; i < count; i++)
                    {
                        var at = p + Polar(turn + i * 6.2832f / count + rng.Range(-0.4f, 0.4f), rng.Range(1.3f, 3.9f));
                        Add(map, IslandLandmarkKind.ClueCargo, kind, at, rng.Range(0f, 360f), 1f, 0f);
                    }
                    break;
                case IslandLandmarkKind.BananaSpring:
                    StampSpring(map, p);
                    sites.Add(new Site { Center = p, Radius = 16f });
                    break;
                case IslandLandmarkKind.GameMeadow:
                    Add(map, kind, kind, p, 0f, MeadowRadius, 0f);
                    sites.Add(new Site { Center = p, Radius = MeadowRadius });
                    break;
            }
        }

        /// <summary>바위틈에서 솟는 지름 3m 샘. 연못과 같은 맑은 물이지만 헤엄칠 깊이는 아닙니다.</summary>
        private static void StampSpring(IslandMap map, Vector2 p)
        {
            var f = map.Field;
            var pool = new IslandPondShape { Center = p, Seed = SeedHash.Combine(map.Seed, SeedHash.Id("rock-spring"), (ulong)map.Landmarks.Count), Stretch = 1.08f, Turn = 0.7f, Radius = SpringRadius, Wobble = 0.12f };
            float ground = Math.Max(LowestShore(f, pool), SpringDepth + 0.8f), surface = ground - 0.12f;
            const float Bank = 5f;
            map.Ponds.Add(pool);
            Stamp(f, p.x, p.y, SpringRadius * 1.4f + Bank, (x, z, h) =>
            {
                float r = ShapeRadius(pool, x - p.x, z - p.y, out float d);
                if (d >= r + Bank) return h;
                if (d >= r) return ground + (h - ground) * IslandShapeBuilder.Smooth((d - r) / Bank);
                return surface - 0.12f - (SpringDepth - 0.12f) * IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((r - d) / 0.8f));
            });
            AddAt(map, IslandLandmarkKind.BananaSpring, IslandLandmarkKind.BananaSpring, new Vector3(p.x, surface, p.y), 0f, SpringRadius * 1.15f, 0f);
        }
    }
}
