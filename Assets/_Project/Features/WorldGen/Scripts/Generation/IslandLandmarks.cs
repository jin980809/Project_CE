using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// L01 맵 크기와 필수 구조물, L02 기준 섬 배치의 순서·거리대대로 구조물을 섬에 넣습니다.
    /// 1) 시작 위치(남쪽 해변): 비행기·기장·거점 터·수원
    /// 2) 시작 위치에서 걷는 길(얕은 물 포함)의 길이를 잼
    /// 3) 큰 구조물 다섯 곳(큰 나무, 동굴, 멧돼지·늑대 서식지, 절벽 고원)의 자리를 한꺼번에 정한 뒤 지형을 다듬음
    /// 4) 섬 안쪽을 가로지르는 산줄기와 바다까지 흐르는 강
    /// 5) 수원 → 자연배치 연료통 → 화물 잔해
    /// 자리를 하나씩 정하면 앞에서 놓은 것이 뒤의 큰 서식지 자리를 막는 일이 많아, 다 맞는 조합을 찾은 다음에만 지형을 바꿉니다.
    /// 자리를 끝내 못 찾으면 LandmarkErrors에 적고, IslandValidator가 그 시드를 떨어뜨립니다.
    /// 나눈 파일: Sites(자리 고르기), Terrain(큰 구조물 지형), Ridge(산줄기), River(강), Waypoints(길 중간에 들를 곳), Ponds(연못·진흙탕), Signs(서식지 표지), Fuel(연료통·잔해).
    /// </summary>
    public static partial class IslandLandmarks
    {
        // ---- 거리대: 시작 위치에서 걷는 길의 길이(m, GDD 6-4의 이번 범위 값) ----
        public const float NearMin = 300f, NearMax = 500f;
        public const float MidMin = 500f, MidMax = 800f;
        public const float FarMin = 800f, FarMax = 1100f;
        /// <summary>기믹 하나에서 걸어서 이 거리(m) 안에 다른 기믹이 하나 이상 있다.</summary>
        public const float GimmickApart = 500f;

        // ---- 시작 위치 ----
        public const float BaseSiteRadius = 12f;
        public const float StartPondMaxDistance = 60f;

        // ---- 큰 나무 (L01 5-3) ----
        /// <summary>낮은 풀만 있는 빈터 반지름. 나무 길이보다 넓어 어느 쪽으로 쓰러져도 통이 빈터 안에 떨어집니다.</summary>
        public const float TreeClearing = 40f;
        /// <summary>땅에서 잰 나무 높이(m).</summary>
        public const float TreeHeight = 35f;

        // ---- 동굴 (고인돌 모델) ----
        /// <summary>모델(입구 기준 한쪽으로 14.5m 뻗음) 밑을 고르게 펴는 반지름(m).</summary>
        public const float CavePad = 13f;

        // ---- 서식지 (L01 5장) ----
        public const float HabitatCore = 50f;
        public const float HabitatRadius = 100f;
        /// <summary>늑대가 밤에 나오는 거리이자 평지가 이어져야 하는 거리.</summary>
        public const float WolfNightRadius = 150f;
        /// <summary>박치기 바위 둘레의 트인 평지.</summary>
        public const float RamRockClearing = 15f;
        /// <summary>늑대 굴 모델(지름 28.4m)이 차지하는 반지름과 입구 앞 평지까지의 거리(모델 앞 +Z).</summary>
        public const float WolfDenRadius = 15f, WolfDenEntrance = 16.25f;

        // ---- 절벽 고원 모델(CE_CliffPlateauR6, 50x30.5x83.6m, 7단) ----
        // 바닥 가운데가 원점, 긴 쪽이 X(반 길이 25m), 짧은 쪽이 Z(반 폭 15.3m). 둘레는 거의 수직 바위벽.
        public const float PlateauHalfLength = 25f, PlateauHalfWidth = 15.3f;
        /// <summary>모델 밑동이 땅에 묻히게 내리는 깊이(m, 모델 안내문 값).</summary>
        public const float PlateauSink = 0.8f;
        /// <summary>꼭대기 단 윗면 높이(모델 원점 기준, m).</summary>
        public const float PlateauTop = 75f;

        // ---- 수원·연료통·잔해 ----
        /// <summary>시작 위치 밖 수원: 늑대 서식지 1, 큰 나무 근처 1, 빈 곳 3 (L02 4장의 5곳).</summary>
        public const int OuterPonds = 5;
        public const int TraceCans = 3;
        /// <summary>처음 만나는 자연배치 연료통: 시작 위치에서 이만큼 안의 해안(L01 6장).</summary>
        public const float FirstCanMax = 200f;
        public const int MinSmallIslands = 2;
        /// <summary>작은 섬으로 치는 최소 크기: 해안에서 가장 먼 곳이 이만큼(m) 떨어져 있어야 합니다.</summary>
        public const float SmallIslandMinCoast = 5f;

        /// <summary>이미 쓰는 땅 하나. 새 자리는 반지름끼리 더한 만큼 떨어져야 합니다.</summary>
        private struct Site
        {
            public Vector2 Center;
            public float Radius;
        }

        /// <summary>나무·바위를 뿌리기 전: 시작 위치, 큰 구조물 다섯 곳, 수원, 서식지 표지.</summary>
        public static void PlaceBeforeScatter(IslandMap map)
        {
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("landmarks")));
            var sites = new List<Site>();
            PlaceStartZone(map, rng, sites);
            var walk = new IslandWalkDistance(map.Field, Camp(map), IslandWalkDistance.Wading);
            var plan = ChooseSites(map, rng, sites, walk);
            ShapeSites(map, rng, sites, plan);
            PlaceRidge(map, sites);
            PlaceRiver(map, sites);
            // 연못은 산비탈을 피하고, 길 중간에 들를 곳은 고개에도 둘 수 있다.
            var level = new List<Site>(sites);
            ReserveRidge(map, level);
            int slopes = level.Count;
            PlaceGapPonds(map, level, walk, rng);
            sites.AddRange(level.GetRange(slopes, level.Count - slopes));
            PlaceSigns(map);
            PlaceWaypoints(map, sites);
        }

        /// <summary>나무·바위를 뿌린 뒤: 자연배치 연료통, 화물 잔해.</summary>
        public static void PlaceAfterScatter(IslandMap map)
        {
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("landmarks-after")));
            var walk = WalkAround(map);
            var taken = new PlacementGrid(map, 8f);
            PlaceTraceFuel(map, rng, walk, taken);
            PlaceClues(map, rng, walk, taken);
        }

        /// <summary>연못 깊은 곳과 모델을 피해 걷는 길. 통을 들고는 헤엄칠 수 없으므로 귀환 길도 이것으로 봅니다.</summary>
        public static IslandWalkDistance WalkAround(IslandMap map) => WalkFrom(map, Camp(map));

        public static IslandWalkDistance WalkFrom(IslandMap map, Vector2 start) =>
            new IslandWalkDistance(map.Field, start, IslandWalkDistance.Wading, p => Blocked(map, p));

        private static bool Blocked(IslandMap map, Vector2 p)
        {
            // 하구 쪽 깊은 강은 헤엄쳐야 한다.
            if (map.River != null && map.River.Near(p.x, p.y, -0.8f, out _, out _, out float deep) && deep > RiverWadeDepth) return true;
            foreach (var l in map.Landmarks)
            {
                float r;
                switch (l.Kind)
                {
                    case IslandLandmarkKind.Pond: r = l.Radius - PondShallow - 1f; break;
                    case IslandLandmarkKind.Plateau:
                        if (InsidePlateau(l, p, 1f)) return true;
                        continue;
                    case IslandLandmarkKind.Cave: r = 10f; break;
                    case IslandLandmarkKind.WolfDen: r = WolfDenRadius - 1f; break;
                    case IslandLandmarkKind.RamRock: r = 3f; break;
                    case IslandLandmarkKind.BigTree: r = 4f; break;
                    default: continue;
                }
                if ((At(l) - p).sqrMagnitude < r * r) return true;
            }
            return false;
        }

        // ---------------- 시작 위치 (L01 3-1) ----------------

        private static void PlaceStartZone(IslandMap map, DeterministicRandom rng, List<Site> sites)
        {
            var f = map.Field;
            float yaw = map.CampYaw * Mathf.Deg2Rad;
            var toSea = new Vector2((float)Math.Sin(yaw), (float)Math.Cos(yaw));
            var side = new Vector2(toSea.y, -toSea.x);
            var camp = Camp(map);

            // 비행기: 캠프에서 바다 쪽으로 가다 물이 0.6m 넘게 깊어지는 곳에 띄웁니다.
            bool plane = false;
            for (float d = 2f; d < 90f; d += 1f)
            {
                var p = camp + toSea * d;
                if (f.SampleHeight(p.x, p.y) > -0.6f) continue;
                var at = p + toSea * 4f;
                AddAt(map, IslandLandmarkKind.Plane, IslandLandmarkKind.BaseSite, new Vector3(at.x, 0f, at.y), map.CampYaw + rng.Range(70f, 110f), 6f, 0f);
                // 기장: 비행기 옆 물가 모래 위.
                var pilot = OnLand(f, camp + toSea * Math.Max(2f, d - 3f) + side * 5f, -toSea);
                Add(map, IslandLandmarkKind.Pilot, IslandLandmarkKind.BaseSite, pilot, map.CampYaw + 180f + rng.Range(-30f, 30f), 1f, 0f);
                plane = true;
                break;
            }
            if (!plane) map.LandmarkErrors.Add("비행기: 캠프 앞바다에 띄울 물이 없음");

            // 거점 터: 캠프에서 섬 안쪽으로 18m. 안쪽이 좁으면 옆으로 돌려 가며 찾습니다.
            bool baseOk = false;
            foreach (float turn in new[] { 0f, 45f, -45f, 90f, -90f })
            {
                var at = camp + Turn(-toSea, turn) * 18f;
                if (f.SampleCoast(at.x, at.y) <= 6f) continue;
                float baseY = Math.Max(f.SampleHeight(at.x, at.y), 0.9f);
                IslandMapGenerator.Flatten(f, at.x, at.y, baseY, BaseSiteRadius, 20f);
                Add(map, IslandLandmarkKind.BaseSite, IslandLandmarkKind.BaseSite, at, map.CampYaw, 8f, 0f);
                sites.Add(new Site { Center = at, Radius = BaseSiteRadius });
                baseOk = true;
                break;
            }
            if (!baseOk) map.LandmarkErrors.Add("거점 터: 캠프 안쪽에 평지를 만들 땅이 없음");
            sites.Add(new Site { Center = camp, Radius = 9f });

            if (FindPond(map, rng, sites, camp, 24f, StartPondMaxDistance, out var pond)) StampPond(map, rng, sites, pond, IslandLandmarkKind.BaseSite);
            else
            {
                map.LandmarkErrors.Add("민물 수원: 시작 위치 근처에 연못 자리가 없음");
                // 검증을 거치지 않은 시드로 열린 섬에서도 첫날 물은 마실 수 있게 조금 먼 곳까지 찾는다.
                if (FindPond(map, rng, sites, camp, StartPondMaxDistance, StartPondMaxDistance * 3f, out pond)) StampPond(map, rng, sites, pond, IslandLandmarkKind.BaseSite);
            }
        }

        private static Vector2 OnLand(IslandHeightField f, Vector2 p, Vector2 inland)
        {
            for (int i = 0; i < 40 && f.SampleHeight(p.x, p.y) < 0.4f; i++) p += inland;
            return p;
        }

        // ---------------- 공통 계산 ----------------

        private static Vector2 Camp(IslandMap map) => new Vector2(map.CampPosition.x, map.CampPosition.z);
        private static Vector2 At(in IslandLandmark l) => new Vector2(l.Position.x, l.Position.z);
        private static float Bearing(Vector2 v) => (float)(Math.Atan2(v.x, v.y) * (180.0 / Math.PI));
        private static Vector2 Polar(float angle, float radius) => new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * radius;

        private static Vector2 Turn(Vector2 v, float degrees)
        {
            float a = degrees * Mathf.Deg2Rad, c = (float)Math.Cos(a), s = (float)Math.Sin(a);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        private static Vector2 Toward(Vector2 from, Vector2 to)
        {
            var v = to - from;
            return v.sqrMagnitude < 1e-4f ? new Vector2(0f, -1f) : v.normalized;
        }

        private static bool Clear(List<Site> sites, Vector2 p, float radius, float margin = 4f)
        {
            foreach (var s in sites)
            {
                float need = s.Radius + radius + margin;
                if ((s.Center - p).sqrMagnitude < need * need) return false;
            }
            return true;
        }

        private static bool TryGet(IslandMap map, IslandLandmarkKind kind, out IslandLandmark found)
        {
            foreach (var l in map.Landmarks)
                if (l.Kind == kind)
                {
                    found = l;
                    return true;
                }
            found = default;
            return false;
        }

        /// <summary>
        /// 노이즈로 흔든 타원 반지름. 각도마다 반지름이 ±wobble만큼 바뀌고 turn 방향으로 stretch배 늘어납니다.
        /// distance는 (dx, dz)까지의 거리입니다.
        /// </summary>
        internal static float ShapeRadius(in IslandPondShape pond, float dx, float dz, out float distance)
        {
            distance = (float)Math.Sqrt(dx * dx + dz * dz);
            if (distance < 1e-4f) return pond.Radius;
            float c = (float)Math.Cos(pond.Turn), s = (float)Math.Sin(pond.Turn);
            float u = (dx * c + dz * s) / distance, v = (-dx * s + dz * c) / distance;
            float stretch2 = pond.Stretch * pond.Stretch;
            float ellipse = 1f / (float)Math.Sqrt(u * u / stretch2 + v * v * stretch2);
            float n = ValueNoise.Fbm(pond.Seed, u * 1.7f + 10f, v * 1.7f + 10f, 3);
            return pond.Radius * ellipse * (1f + pond.Wobble * n);
        }

        /// <summary>반지름 안(세 겹 고리와 가운데) 땅의 높낮이 차.</summary>
        private static float Relief(IslandHeightField f, float x, float z, float radius, out float low)
        {
            low = f.SampleHeight(x, z);
            float high = low;
            for (int ring = 1; ring <= 3; ring++)
                for (int k = 0; k < 12; k++)
                {
                    var o = Polar(k * 0.5236f, radius * ring / 3f);
                    float y = f.SampleHeight(x + o.x, z + o.y);
                    low = Math.Min(low, y);
                    high = Math.Max(high, y);
                }
            return high - low;
        }

        private static float MeanGround(IslandHeightField f, Vector2 p, float radius)
        {
            float sum = f.SampleHeight(p.x, p.y);
            int count = 1;
            for (int ring = 1; ring <= 4; ring++)
                for (int k = 0; k < 8 * ring; k++)
                {
                    var o = Polar(k * 6.2832f / (8 * ring), radius * ring / 4f);
                    sum += f.SampleHeight(p.x + o.x, p.y + o.y);
                    count++;
                }
            return sum / count;
        }

        /// <summary>정사각 범위 안의 땅 칸 높이를 바꿉니다. shape(월드 x, 월드 z, 원래 높이) → 새 높이.</summary>
        private static void Stamp(IslandHeightField f, float cx, float cz, float radius, Func<float, float, float, float> shape)
        {
            int n = f.Resolution;
            int r = (int)Math.Ceiling(radius / f.Cell) + 1;
            int ix = (int)Math.Round((cx - f.Origin) / f.Cell), iz = (int)Math.Round((cz - f.Origin) / f.Cell);
            for (int z = Math.Max(0, iz - r); z <= Math.Min(n - 1, iz + r); z++)
                for (int x = Math.Max(0, ix - r); x <= Math.Min(n - 1, ix + r); x++)
                {
                    int i = f.Index(x, z);
                    if (f.Coast[i] <= 0f) continue;
                    float wx = f.Origin + x * f.Cell, wz = f.Origin + z * f.Cell;
                    f.Heights[i] = Mathf.Clamp(shape(wx, wz, f.Heights[i]), f.MinY + 0.5f, f.MaxY - 0.5f);
                }
        }

        private static void Add(IslandMap map, IslandLandmarkKind kind, IslandLandmarkKind site, Vector2 p, float yaw, float radius, float height, bool small = false) =>
            AddAt(map, kind, site, new Vector3(p.x, map.Field.SampleHeight(p.x, p.y), p.y), yaw, radius, height, small);

        private static void AddAt(IslandMap map, IslandLandmarkKind kind, IslandLandmarkKind site, Vector3 p, float yaw, float radius, float height, bool small = false)
        {
            map.Landmarks.Add(new IslandLandmark { Kind = kind, Site = site, Position = p, Yaw = yaw, Radius = radius, Height = height, Small = small });
        }
    }
}
