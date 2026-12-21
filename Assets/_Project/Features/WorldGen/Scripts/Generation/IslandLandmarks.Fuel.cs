using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    // 자연배치 연료통과 화물 잔해(L01 6·7장).
    public static partial class IslandLandmarks
    {
        private const float TraceApart = 400f;

        /// <summary>하나는 시작 위치에서 200m 안 해안, 나머지는 걸어 건널 수 있는 작은 섬(있으면 하나)과 먼 해안.</summary>
        private static void PlaceTraceFuel(IslandMap map, DeterministicRandom rng, IslandWalkDistance walk, PlacementGrid taken)
        {
            var f = map.Field;
            var camp = Camp(map);
            var chosen = new List<Vector2>();
            var first = new List<Vector2>();
            var coast = new List<Vector2>();
            const float Step = 6f;
            int cells = (int)Math.Ceiling(f.Size / Step);
            for (int j = 0; j < cells; j++)
                for (int i = 0; i < cells; i++)
                {
                    var p = new Vector2(f.Origin + (i + 0.5f) * Step, f.Origin + (j + 0.5f) * Step);
                    if (!f.Contains(p.x, p.y) || f.SampleRegion(p.x, p.y) != 1) continue;
                    float c = f.SampleCoast(p.x, p.y), y = f.SampleHeight(p.x, p.y);
                    if (c < 4f || c > 14f || y < 0.4f || y > 5f || f.SampleSlope(p.x, p.y) > 20f) continue;
                    float d = walk.At(p);
                    if (d < 90f || d > FarMax || taken.Near(p, 2.5f) || NearLandmark(map, p, 35f)) continue;
                    if (d <= FirstCanMax - 15f) first.Add(p);
                    else if (d >= 350f) coast.Add(p);
                }
            if (first.Count > 0) chosen.Add(first[rng.Range(0, first.Count)]);
            else map.LandmarkErrors.Add("자연배치 연료통: 시작 위치 200m 안 해안에 자리가 없음");

            foreach (var kv in SmallIslandCenters(f))
            {
                if (chosen.Count >= 2) break;
                var w = f.CellToWorld(kv.Value % f.Resolution, kv.Value / f.Resolution);
                // 섬 가운데가 나무로 차 있을 수 있어 둘레로 조금씩 넓혀 본다.
                for (int k = 0; k < 60; k++)
                {
                    var p = new Vector2(w.x, w.z) + Polar(k * 2.4f, k * 0.5f);
                    if (f.SampleCoast(p.x, p.y) < 3f || f.SampleHeight(p.x, p.y) < 0.4f || f.SampleSlope(p.x, p.y) > 25f || taken.Near(p, 2.5f)) continue;
                    if (walk.At(p) > FarMax) continue;
                    chosen.Add(p);
                    break;
                }
            }

            // 이미 고른 통과 시작 위치에서 먼 해안부터 골라 섬 둘레에 흩어지게 합니다.
            while (chosen.Count < TraceCans && coast.Count > 0)
            {
                int best = -1;
                float bestGap = float.MinValue;
                for (int c = 0; c < coast.Count; c++)
                {
                    float gap = Vector2.Distance(coast[c], camp);
                    foreach (var o in chosen) gap = Math.Min(gap, Vector2.Distance(coast[c], o));
                    gap = Math.Min(gap, TraceApart) * (0.7f + 0.3f * Hash01(map.Seed ^ 0x5A5AUL, c));
                    if (gap <= bestGap) continue;
                    bestGap = gap;
                    best = c;
                }
                chosen.Add(coast[best]);
                coast.RemoveAt(best);
            }
            // 순서를 바꾸지 말 것: 맨 앞(시작 위치 가까운 해안)이 탈출 개수에 들어가는 첫 통이다(IslandWorld.IsFirstCan).
            foreach (var p in chosen)
                Add(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.FuelCan, p, 0f, 0.5f, 0f, small: true);
            if (chosen.Count < TraceCans) map.LandmarkErrors.Add($"자연배치 연료통: {chosen.Count}개 < {TraceCans}개");
        }

        private static bool NearLandmark(IslandMap map, Vector2 p, float range)
        {
            foreach (var l in map.Landmarks)
            {
                if (l.Kind == IslandLandmarkKind.ClueCargo) continue;
                bool habitat = l.Kind == IslandLandmarkKind.BoarHabitat || l.Kind == IslandLandmarkKind.WolfHabitat;
                float r = habitat ? WolfNightRadius : range;
                if ((At(l) - p).sqrMagnitude < r * r) return true;
            }
            return false;
        }

        // ---------------- 화물 잔해 ----------------

        private static void PlaceClues(IslandMap map, DeterministicRandom rng, IslandWalkDistance walk, PlacementGrid taken)
        {
            foreach (var fuel in new List<IslandLandmark>(map.Landmarks))
            {
                if (fuel.Kind != IslandLandmarkKind.FuelCan) continue;
                var center = At(fuel);
                var foot = WalkTarget(map, fuel);
                switch (fuel.Site)
                {
                    case IslandLandmarkKind.FuelCan:
                        Around(map, rng, taken, center, center, 1, 2.5f, 6f);
                        break;
                    case IslandLandmarkKind.BigTree:
                        Around(map, rng, taken, center, center, 2, 6f, 10f);
                        OnPath(map, rng, walk, taken, fuel, TreeClearing + 2f, TreeClearing + 14f);
                        break;
                    case IslandLandmarkKind.BoarHabitat:
                        Around(map, rng, taken, center, center, 3, 5.5f, 9.5f);
                        OnPath(map, rng, walk, taken, fuel, HabitatRadius + 2f, HabitatRadius + 18f);
                        break;
                    case IslandLandmarkKind.WolfHabitat:
                        Around(map, rng, taken, foot, center, 3, 2f, 8f);
                        OnPath(map, rng, walk, taken, fuel, WolfNightRadius + 2f, WolfNightRadius + 18f);
                        break;
                    case IslandLandmarkKind.Plateau:
                        // 통은 74m 위라, 사다리를 세우기 시작할 벽 밑에 모아 둔다.
                        Around(map, rng, taken, foot, center, 3, 0f, 10f);
                        OnPath(map, rng, walk, taken, fuel, PlateauHalfLength + 45f, PlateauHalfLength + 80f);
                        break;
                }
            }
        }

        /// <summary>걸어서 닿아야 하는 지점: 모델이 덮는 자리는 시작 위치 쪽 바로 앞(굴은 입구 앞)입니다.</summary>
        public static Vector2 WalkTarget(IslandMap map, in IslandLandmark l)
        {
            var p = At(l);
            var front = Toward(p, Camp(map));
            if (l.Kind == IslandLandmarkKind.ClueCargo || l.Kind == IslandLandmarkKind.CargoPile || l.Kind == IslandLandmarkKind.GameMeadow) return p;
            if (l.Kind == IslandLandmarkKind.BananaSpring) return p + front * (SpringRadius + 2f);
            if (l.Kind == IslandLandmarkKind.Pond || l.Kind == IslandLandmarkKind.MudWallow) return p + front * (l.Radius + 1f);
            switch (l.Site)
            {
                case IslandLandmarkKind.Plateau: return p + front * (PlateauHalfWidth + 4f);
                case IslandLandmarkKind.WolfHabitat: return p + front * (WolfDenEntrance + 2f);
                case IslandLandmarkKind.BoarHabitat: return p + front * 5f;
                case IslandLandmarkKind.BigTree: return p + front * 6f;
                case IslandLandmarkKind.Cave: return p + front * 13f;
                default: return p;
            }
        }

        private static bool Open(IslandMap map, PlacementGrid taken, Vector2 p)
        {
            var f = map.Field;
            if (f.SampleHeight(p.x, p.y) < 0.4f || f.SampleCoast(p.x, p.y) < 2f || f.SampleSlope(p.x, p.y) > 25f) return false;
            return !taken.Near(p, 2.2f) && PropRoom(map, p, 1.2f);
        }

        private static void Around(IslandMap map, DeterministicRandom rng, PlacementGrid taken, Vector2 center, Vector2 toward, int count, float min, float max)
        {
            int placed = 0;
            for (int tries = 0; tries < 300 && placed < count; tries++)
            {
                var p = center + Polar(rng.Range(0f, 6.2832f), rng.Range(min, max));
                if (!Open(map, taken, p)) continue;
                AddClue(map, taken, p, toward);
                placed++;
            }
            if (placed < count) map.LandmarkErrors.Add($"화물 잔해: 트인 자리가 모자람({placed}/{count})");
        }

        // 시작 위치에서 오는 길이 구역 바로 밖을 지나는 곳. 길 위가 막혀 있으면 조금씩 비켜 본다.
        private static void OnPath(IslandMap map, DeterministicRandom rng, IslandWalkDistance walk, PlacementGrid taken, in IslandLandmark fuel, float min, float max)
        {
            var path = new List<Vector2>();
            var center = At(fuel);
            if (walk.PathTo(WalkTarget(map, fuel), path))
                for (int pass = 0; pass < 3; pass++)
                    foreach (var at in path)
                        for (int k = 0; k < 6; k++)
                        {
                            var p = at + Polar(rng.Range(0f, 6.2832f), rng.Range(0f, 2f + 4f * pass));
                            float d = Vector2.Distance(p, center);
                            if (d < min || d > max || !Open(map, taken, p)) continue;
                            AddClue(map, taken, p, center);
                            return;
                        }
            map.LandmarkErrors.Add($"화물 잔해: {fuel.Site} 가는 길에 놓을 자리가 없음");
        }

        private static void AddClue(IslandMap map, PlacementGrid taken, Vector2 at, Vector2 toward)
        {
            Add(map, IslandLandmarkKind.ClueCargo, IslandLandmarkKind.ClueCargo, at, Bearing(Toward(at, toward)), 1f, 0f);
            taken.Put(at, 0f);
        }

        /// <summary>뿌린 나무·바위·표지 위치를 칸별로 모아 둔 것. 연료통과 잔해가 그 속에 묻히지 않게 씁니다.</summary>
        private sealed class PlacementGrid
        {
            private readonly Dictionary<long, List<Vector3>> _cells = new Dictionary<long, List<Vector3>>();
            private readonly float _size;

            public PlacementGrid(IslandMap map, float size)
            {
                _size = size;
                var rules = map.Rules.Scatter;
                foreach (var o in map.Objects)
                    Put(new Vector2(o.Position.x, o.Position.z), rules[o.Rule].Formation == IslandFormationPart.None ? rules[o.Rule].Radius * o.Scale * 0.5f : 5f);
                if (map.River != null)
                    foreach (var r in map.River.Points) Put(r.At, r.HalfWidth);
                foreach (var o in map.TerrainTrees) Put(new Vector2(o.Position.x, o.Position.z), 0f);
                foreach (var o in map.Props)
                    if (o.Kind != IslandPropKind.WolfPaw) Put(new Vector2(o.Position.x, o.Position.z), o.Kind == IslandPropKind.FallenTree ? 2.5f : -0.8f);
            }

            private static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

            public void Put(Vector2 p, float radius)
            {
                long k = Key((int)Math.Floor(p.x / _size), (int)Math.Floor(p.y / _size));
                if (!_cells.TryGetValue(k, out var list)) _cells[k] = list = new List<Vector3>();
                list.Add(new Vector3(p.x, Math.Min(radius, 5f), p.y));
            }

            public bool Near(Vector2 p, float range)
            {
                int cx = (int)Math.Floor(p.x / _size), cz = (int)Math.Floor(p.y / _size);
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (_cells.TryGetValue(Key(cx + dx, cz + dz), out var list))
                            foreach (var q in list)
                            {
                                float r = range + q.y, x = q.x - p.x, z = q.z - p.y;
                                if (x * x + z * z < r * r) return true;
                            }
                return false;
            }
        }

        /// <summary>본섬 말고 SmallIslandMinCoast보다 큰 섬마다 해안에서 가장 먼 칸. 섬 번호(크기순)대로.</summary>
        public static SortedDictionary<int, int> SmallIslandCenters(IslandHeightField f)
        {
            var best = new Dictionary<int, int>();
            for (int i = 0; i < f.Region.Length; i++)
            {
                int r = f.Region[i];
                if (r < 2) continue;
                if (!best.TryGetValue(r, out int b) || f.Coast[i] > f.Coast[b]) best[r] = i;
            }
            var small = new SortedDictionary<int, int>();
            foreach (var kv in best)
                if (f.Coast[kv.Value] >= SmallIslandMinCoast) small[kv.Key] = kv.Value;
            return small;
        }
    }
}
