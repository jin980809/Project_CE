using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 레벨 요청서 L01의 필수 구조물을 섬에 넣습니다. 시작 캠프를 고른 뒤, 나무·바위를 뿌리기 전에 부릅니다.
    /// 무작위로 만들고 검사만 하면 조건이 늘수록 통과하는 시드가 줄어들기 때문에, 자리를 먼저 찾고 필요하면 지형을 깎거나 올려서 넣습니다.
    /// 자리를 끝내 못 찾으면 LandmarkErrors에 적고, IslandValidator가 그 시드를 떨어뜨립니다.
    /// 배치 거리·크기는 요청서에서 미정인 값이라 아래 상수에 임시값으로 둡니다(기획 확정 후 조정).
    /// </summary>
    public static class IslandLandmarks
    {
        // ---- 임시값 (요청서 3장 "미정") ----
        public const float StartZoneRadius = 30f;
        public const float StartPondMaxDistance = 60f;
        public const float PondRadius = 6f;
        public const float PlateauRadius = 18f;
        public const float PlateauCliff = 7f;
        public const float CaveRadius = 11f;
        public const float CaveDepth = 6f;
        public const float DenRadius = 25f;
        public const float BigTreeHeight = 16f;
        public const int CluesPerFuel = 3;
        public const float ClueSpacing = 18f;
        public const int MaxSmallIslandFuel = 3;

        /// <summary>절벽·동굴 벽은 Terrain만으로는 막을 수 없어(지금 이동은 Terrain 경사와 상관없이 올라감) 충돌 벽을 세웁니다. 그 벽 하나.</summary>
        public struct Wall
        {
            public Vector2 Center;
            public float Radius;
            public float Bottom, Top;
            /// <summary>입구 방향(라디안, +X에서 +Z 쪽으로)과 입구 반폭(m).</summary>
            public float GapAngle, GapHalfWidth;
        }

        // 벽(원) 두께 쪽으로 걷지 못하는 띠 폭, m. 경로 격자(4m)보다 넓어야 대각선으로 빠지지 않습니다.
        private const float WallBand = 2.5f;

        public static void Place(IslandMap map)
        {
            var f = map.Field;
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("landmarks")));
            var sites = new List<Vector3>(); // xz = 위치, y(재사용) = 차지 반지름
            var camp = new Vector2(map.CampPosition.x, map.CampPosition.z);
            sites.Add(new Vector3(camp.x, StartZoneRadius, camp.y));

            PlaceStartZone(map, rng, sites);
            PlacePlateau(map, rng, sites);
            PlaceCave(map, rng, sites);
            PlacePond(map, rng, sites, outsideStart: true);
            PlaceDen(map, rng, sites, IslandLandmarkKind.WolfDen, 180f, 450f);
            PlaceDen(map, rng, sites, IslandLandmarkKind.BoarDen, 100f, 380f);
            PlaceBigTree(map, rng, sites);
            PlaceSmallIslandFuel(map);
            PlaceClues(map, rng);
        }

        // ---------------- 시작 구역 (L01-04~09) ----------------

        private static void PlaceStartZone(IslandMap map, DeterministicRandom rng, List<Vector3> sites)
        {
            var f = map.Field;
            float yaw = map.CampYaw * Mathf.Deg2Rad;
            var toSea = new Vector2((float)Math.Sin(yaw), (float)Math.Cos(yaw));
            var side = new Vector2(toSea.y, -toSea.x);
            var camp = new Vector2(map.CampPosition.x, map.CampPosition.z);

            // 거점 터: 캠프에서 섬 안쪽으로. 16m x 16m가 들어가게 반지름 12m를 평평하게 합니다.
            // 섬 안쪽이 좁으면 옆으로 돌려 가며 찾습니다.
            var baseSite = camp - toSea * 18f;
            bool baseOk = false;
            foreach (float turn in new[] { 0f, 45f, -45f, 90f, -90f })
            {
                float a = turn * Mathf.Deg2Rad;
                var inland = -toSea;
                var dir = new Vector2(inland.x * (float)Math.Cos(a) - inland.y * (float)Math.Sin(a), inland.x * (float)Math.Sin(a) + inland.y * (float)Math.Cos(a));
                var at = camp + dir * 18f;
                if (f.SampleCoast(at.x, at.y) <= 6f) continue;
                baseSite = at;
                baseOk = true;
                break;
            }
            float baseY = Math.Max(f.SampleHeight(baseSite.x, baseSite.y), 0.9f);
            if (baseOk)
            {
                IslandMapGenerator.Flatten(f, baseSite.x, baseSite.y, baseY, 12f, 18f);
                Add(map, IslandLandmarkKind.BaseSite, IslandLandmarkKind.BaseSite, baseSite, map.CampYaw, 8f, 0f);
                sites.Add(new Vector3(baseSite.x, 24f, baseSite.y));
            }
            else map.LandmarkErrors.Add("거점 터: 캠프 안쪽에 평지를 만들 땅이 없음");

            // 비행기: 캠프에서 바다 쪽으로 가다 물이 0.6m 넘게 깊어지는 곳에 띄웁니다.
            bool plane = false;
            for (float d = 2f; d < 90f; d += 1f)
            {
                var p = camp + toSea * d;
                if (f.SampleHeight(p.x, p.y) > -0.6f) continue;
                var at = p + toSea * 4f;
                AddAt(map, IslandLandmarkKind.Plane, IslandLandmarkKind.BaseSite, new Vector3(at.x, 0f, at.y), map.CampYaw + 90f, 6f, 0f);
                // 기장: 비행기 옆 물가 모래 위.
                var pilot = camp + toSea * Math.Max(2f, d - 3f) + side * 5f;
                pilot = OnLand(f, pilot, -toSea);
                Add(map, IslandLandmarkKind.Pilot, IslandLandmarkKind.BaseSite, pilot, map.CampYaw + 180f, 1f, 0f);
                plane = true;
                break;
            }
            if (!plane) map.LandmarkErrors.Add("비행기: 캠프 앞바다에 띄울 물이 없음");

            // 화물 잔해와 첫 연료통(미량): 캠프 옆.
            var cargo = OnLand(f, camp - side * 9f + toSea * 1f, -toSea);
            Add(map, IslandLandmarkKind.Cargo, IslandLandmarkKind.BaseSite, cargo, map.CampYaw + rng.Range(-30f, 30f), 2f, 0f);
            var fuel = OnLand(f, cargo - side * 2f, -toSea);
            Add(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.BaseSite, fuel, rng.Range(0f, 360f), 0.5f, 0f, small: true);

            // 민물 수원: 시작 위치에서 60m 안.
            PlacePond(map, rng, sites, outsideStart: false);
        }

        private static Vector2 OnLand(IslandHeightField f, Vector2 p, Vector2 inland)
        {
            for (int i = 0; i < 40 && f.SampleHeight(p.x, p.y) < 0.4f; i++) p += inland;
            return p;
        }

        // ---------------- 연못 (L01-09, L01-13) ----------------

        private static void PlacePond(IslandMap map, DeterministicRandom rng, List<Vector3> sites, bool outsideStart)
        {
            var f = map.Field;
            float min = outsideStart ? 150f : 22f, max = outsideStart ? 420f : StartPondMaxDistance;
            // 1차는 넉넉한 땅, 2차는 낮은 땅도 허용하고 연못을 얕게 팝니다(바닥이 해수면 위에 남게).
            float minY = 2.5f;
            bool Ok(float x, float z)
            {
                if (f.SampleRegion(x, z) != 1 || f.SampleCoast(x, z) < PondRadius + 6f) return false;
                float y = f.SampleHeight(x, z);
                if (y < minY || y > 40f) return false;
                return Relief(f, x, z, PondRadius + 3f, out _) < 5f;
            }
            bool found = FindSite(map, rng, sites, min, max, outsideStart ? 12f : 3f, PondRadius + 8f, Ok, out var p);
            if (!found)
            {
                minY = 1.3f;
                found = FindSite(map, rng, sites, min, max, outsideStart ? 12f : 3f, PondRadius + 8f, Ok, out p);
            }
            if (!found)
            {
                map.LandmarkErrors.Add(outsideStart ? "수원: 시작 위치 밖에 연못 자리가 없음" : "민물 수원: 시작 위치 근처에 연못 자리가 없음");
                return;
            }
            float ground = MinGround(f, p.x, p.y, PondRadius + 2f);
            float surface = ground - 0.25f;
            float depth = Math.Max(0.4f, Math.Min(1.2f, surface - 0.65f));
            Stamp(f, p.x, p.y, PondRadius + 4f, (d, h) =>
            {
                if (d < PondRadius)
                {
                    float t = d / PondRadius;
                    return surface - 0.15f - depth * (1f - t * t);
                }
                // 물가 4m는 수면보다 조금 높은 둑으로 이어 붙입니다.
                float s = IslandShapeBuilder.Smooth((d - PondRadius) / 4f);
                return (surface + 0.25f) + (h - (surface + 0.25f)) * s;
            });
            AddAt(map, IslandLandmarkKind.Pond, outsideStart ? IslandLandmarkKind.Pond : IslandLandmarkKind.BaseSite,
                new Vector3(p.x, surface, p.y), 0f, PondRadius, 0f);
            sites.Add(new Vector3(p.x, PondRadius + 8f, p.y));
        }

        // ---------------- 고원과 절벽 (L01-11, L01-12) ----------------

        private static void PlacePlateau(IslandMap map, DeterministicRandom rng, List<Vector3> sites)
        {
            var f = map.Field;
            const float R = PlateauRadius;
            bool Ok(float x, float z)
            {
                if (f.SampleRegion(x, z) != 1 || f.SampleCoast(x, z) < R + 30f) return false;
                return Relief(f, x, z, R + 4f, out float low) < 10f && low > 2f;
            }
            if (!FindSite(map, rng, sites, 120f, 380f, 16f, R + 25f, Ok, out var p))
            {
                map.LandmarkErrors.Add("고원·절벽: 자리가 없음");
                return;
            }
            float low = MinGround(f, p.x, p.y, R + 4f);
            float top = MaxGround(f, p.x, p.y, R) + PlateauCliff;
            // 윗면은 평평하게, 둘레는 3:1(약 70도) 비탈로 내려 원래 지면과 만납니다.
            Stamp(f, p.x, p.y, R + (top - low) / 3f + 2f, (d, h) => Math.Max(h, top - Math.Max(0f, d - R) * 3f));
            float ladder = Angle(p, new Vector2(map.CampPosition.x, map.CampPosition.z));
            AddAt(map, IslandLandmarkKind.Plateau, IslandLandmarkKind.Plateau, new Vector3(p.x, top, p.y), ladder * Mathf.Rad2Deg, R, top - low);
            // 사다리: 캠프 쪽 절벽에 하나. 절벽 아래 발 디딤 자리부터 윗면까지.
            var dir = new Vector2((float)Math.Cos(ladder), (float)Math.Sin(ladder));
            var foot = p + dir * (R + (top - low) / 3f + 1f);
            float footY = f.SampleHeight(foot.x, foot.y);
            // 사다리 Yaw는 Unity 방향(+Z 기준)으로, 발에서 절벽 쪽을 봅니다.
            AddAt(map, IslandLandmarkKind.Ladder, IslandLandmarkKind.Plateau, new Vector3(foot.x, footY, foot.y),
                (float)(Math.Atan2(-dir.x, -dir.y) * (180.0 / Math.PI)), 1f, top - footY);
            Add(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.Plateau, p - dir * (R * 0.4f), 0f, 0.5f, 0f);
            sites.Add(new Vector3(p.x, R + 25f, p.y));
        }

        // ---------------- 동굴 (L01-10) ----------------

        private static void PlaceCave(IslandMap map, DeterministicRandom rng, List<Vector3> sites)
        {
            var f = map.Field;
            const float R = CaveRadius;
            const float Ramp = 16f;
            bool Ok(float x, float z)
            {
                if (f.SampleRegion(x, z) != 1 || f.SampleCoast(x, z) < R + Ramp + 15f) return false;
                // 바닥이 해수면보다 1.5m 넘게 높아야 바닷물로 보이지 않습니다.
                return Relief(f, x, z, R + 3f, out float low) < 8f && low - CaveDepth > 1.5f;
            }
            if (!FindSite(map, rng, sites, 140f, 420f, 16f, R + Ramp + 15f, Ok, out var p))
            {
                map.LandmarkErrors.Add("동굴: 자리가 없음");
                return;
            }
            float rim = MinGround(f, p.x, p.y, R + 3f);
            float floor = rim - CaveDepth;
            float entrance = Angle(p, new Vector2(map.CampPosition.x, map.CampPosition.z));
            var dir = new Vector2((float)Math.Cos(entrance), (float)Math.Sin(entrance));
            float rampStart = R * 0.5f, rampEnd = R + Ramp;
            Stamp(f, p.x, p.y, rampEnd + 3f, (d, h) =>
            {
                // 함몰지: 바닥 평평, 벽은 3:1로 원래 지면까지.
                float y = Math.Min(h, floor + Math.Max(0f, d - R) * 3f);
                return y;
            });
            // 입구 경사로: 폭 5m, 캠프 쪽으로 바닥에서 지면까지.
            Stamp(f, p.x, p.y, rampEnd + 3f, (x, z, h) =>
            {
                var v = new Vector2(x - p.x, z - p.y);
                float along = Vector2.Dot(v, dir);
                float lateral = Math.Abs(v.x * dir.y - v.y * dir.x);
                if (along < 0f || lateral > 2.5f + 2f) return h;
                float rampY = floor + Math.Max(0f, along - rampStart) * (CaveDepth + 1f) / (rampEnd - rampStart);
                // 경사로 옆 2m는 벽으로 이어지게 비탈을 줍니다.
                rampY += Math.Max(0f, lateral - 2.5f) * 3f;
                return Math.Min(h, rampY);
            });
            AddAt(map, IslandLandmarkKind.Cave, IslandLandmarkKind.Cave, new Vector3(p.x, floor, p.y), entrance * Mathf.Rad2Deg, R, CaveDepth);
            Add(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.Cave, p - dir * (R * 0.4f), 0f, 0.5f, 0f);
            sites.Add(new Vector3(p.x, R + Ramp + 15f, p.y));
        }

        // ---------------- 서식지 (L01-14, L01-15) ----------------

        private static void PlaceDen(IslandMap map, DeterministicRandom rng, List<Vector3> sites, IslandLandmarkKind kind, float min, float max)
        {
            var f = map.Field;
            // 지금 동물 서식지 규칙(해안 35m 이상, 경사 25도 이하)과 같은 곳에 둡니다.
            bool Ok(float x, float z) =>
                f.SampleRegion(x, z) == 1 && f.SampleCoast(x, z) >= 35f && f.SampleSlope(x, z) <= 25f && f.SampleHeight(x, z) > 1f;
            if (!FindSite(map, rng, sites, min, max, 16f, DenRadius + 40f, Ok, out var p))
            {
                map.LandmarkErrors.Add((kind == IslandLandmarkKind.WolfDen ? "늑대" : "멧돼지") + " 서식지: 자리가 없음");
                return;
            }
            Add(map, kind, kind, p, rng.Range(0f, 360f), DenRadius, 0f);
            Add(map, IslandLandmarkKind.FuelCan, kind, p + new Vector2(1.5f, 0f), 0f, 0.5f, 0f);
            sites.Add(new Vector3(p.x, DenRadius + 40f, p.y));
        }

        // ---------------- 큰 나무 (L01-16) ----------------

        private static void PlaceBigTree(IslandMap map, DeterministicRandom rng, List<Vector3> sites)
        {
            var f = map.Field;
            bool Ok(float x, float z) =>
                f.SampleRegion(x, z) == 1 && f.SampleCoast(x, z) >= 20f && f.SampleSlope(x, z) <= 15f && f.SampleHeight(x, z) > 1f;
            if (!FindSite(map, rng, sites, 60f, 260f, 8f, 20f, Ok, out var p))
            {
                map.LandmarkErrors.Add("큰 나무: 자리가 없음");
                return;
            }
            Add(map, IslandLandmarkKind.BigTree, IslandLandmarkKind.BigTree, p, rng.Range(0f, 360f), 1.5f, BigTreeHeight);
            // 연료통은 나무 꼭대기에 둡니다.
            float y = f.SampleHeight(p.x, p.y) + BigTreeHeight;
            AddAt(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.BigTree, new Vector3(p.x, y, p.y), 0f, 0.5f, 0f);
            sites.Add(new Vector3(p.x, 20f, p.y));
        }

        // ---------------- 작은 섬의 미량 연료통 (L01-03) ----------------

        private static void PlaceSmallIslandFuel(IslandMap map)
        {
            var f = map.Field;
            int n = f.Resolution;
            // 섬 번호 2부터(크기순). 각 섬에서 해안에서 가장 먼 칸에 둡니다.
            var best = new Dictionary<int, int>();
            for (int i = 0; i < f.Region.Length; i++)
            {
                int r = f.Region[i];
                if (r < 2 || r > MaxSmallIslandFuel + 1) continue;
                if (!best.TryGetValue(r, out int b) || f.Coast[i] > f.Coast[b]) best[r] = i;
            }
            for (int r = 2; r <= MaxSmallIslandFuel + 1; r++)
            {
                if (!best.TryGetValue(r, out int i) || f.Coast[i] < 4f || f.Heights[i] < 0.4f) continue;
                var w = f.CellToWorld(i % n, i / n);
                AddAt(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.FuelCan, w, 0f, 0.5f, 0f, small: true);
            }
        }

        // ---------------- 단서 화물 잔해 (L01-17) ----------------

        /// <summary>시작 구역에서 각 연료통까지 걸어가는 길을 찾고, 연료통 쪽 끝에서부터 길을 따라 잔해를 놓습니다.</summary>
        private static void PlaceClues(IslandMap map, DeterministicRandom rng)
        {
            var f = map.Field;
            var grid = new IslandWalkGrid(f, Walls(map), sealLadders: false);
            var camp = new Vector2(map.CampPosition.x, map.CampPosition.z);
            grid.Flood(camp);
            var fuels = new List<IslandLandmark>();
            foreach (var l in map.Landmarks)
                if (l.Kind == IslandLandmarkKind.FuelCan && l.Site != IslandLandmarkKind.BaseSite) fuels.Add(l);
            var path = new List<Vector2>();
            foreach (var fuel in fuels)
            {
                var target = new Vector2(fuel.Position.x, fuel.Position.z);
                if (fuel.Site == IslandLandmarkKind.FuelCan)
                {
                    // 작은 섬: 걸어서 못 가므로 통 둘레에 두 개만 둡니다.
                    for (int k = 0; k < 2; k++)
                    {
                        float a = rng.Range(0f, 6.2832f);
                        var c = target + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * 4f;
                        if (f.SampleHeight(c.x, c.y) > 0.2f) AddClue(map, c, target);
                    }
                    continue;
                }
                if (!grid.PathTo(target, path)) continue; // 검증에서 "걸어서 못 감"으로 떨어집니다.
                // path[0] = 연료통 쪽. 누적 거리가 ClueSpacing의 배수를 넘을 때마다 하나씩.
                float walked = 0f, next = ClueSpacing * 0.6f;
                int placed = 0;
                for (int i = 1; i < path.Count && placed < CluesPerFuel; i++)
                {
                    walked += Vector2.Distance(path[i - 1], path[i]);
                    if (walked < next) continue;
                    var jitter = new Vector2(rng.Range(-1.5f, 1.5f), rng.Range(-1.5f, 1.5f));
                    var at = path[i] + jitter;
                    if (f.SampleHeight(at.x, at.y) <= 0.2f) at = path[i];
                    AddClue(map, at, path[Math.Max(0, i - 2)]);
                    placed++;
                    next += ClueSpacing;
                }
            }
        }

        private static void AddClue(IslandMap map, Vector2 at, Vector2 toward)
        {
            var d = toward - at;
            float yaw = d.sqrMagnitude > 1e-4f ? (float)(Math.Atan2(d.x, d.y) * (180.0 / Math.PI)) : 0f;
            Add(map, IslandLandmarkKind.ClueCargo, IslandLandmarkKind.ClueCargo, at, yaw, 1f, 0f);
        }

        // ---------------- 벽 ----------------

        /// <summary>고원 절벽과 동굴 벽. 고원은 사다리 자리, 동굴은 경사로 자리가 비어 있습니다.</summary>
        public static List<Wall> Walls(IslandMap map)
        {
            var walls = new List<Wall>();
            foreach (var l in map.Landmarks)
            {
                if (l.Kind == IslandLandmarkKind.Plateau)
                {
                    float low = l.Position.y - l.Height;
                    walls.Add(new Wall
                    {
                        Center = new Vector2(l.Position.x, l.Position.z),
                        Radius = l.Radius + 1.2f,
                        Bottom = low - 1f,
                        Top = l.Position.y + 1.2f,
                        GapAngle = l.Yaw * Mathf.Deg2Rad,
                        GapHalfWidth = 1.5f,
                    });
                }
                else if (l.Kind == IslandLandmarkKind.Cave)
                {
                    walls.Add(new Wall
                    {
                        Center = new Vector2(l.Position.x, l.Position.z),
                        Radius = l.Radius + 1f,
                        Bottom = l.Position.y - 0.5f,
                        Top = l.Position.y + l.Height + 1.5f,
                        GapAngle = l.Yaw * Mathf.Deg2Rad,
                        GapHalfWidth = 2.5f,
                    });
                }
            }
            return walls;
        }

        /// <summary>점이 벽 띠 안에 있고 입구가 아니면 true.</summary>
        public static bool InWall(in Wall w, Vector2 p, float band, bool sealGap, float gapSlack = 0f)
        {
            var v = p - w.Center;
            float d = v.magnitude;
            if (Math.Abs(d - w.Radius) > band) return false;
            if (sealGap) return true;
            var dir = new Vector2((float)Math.Cos(w.GapAngle), (float)Math.Sin(w.GapAngle));
            float along = Vector2.Dot(v, dir);
            float lateral = Math.Abs(v.x * dir.y - v.y * dir.x);
            return !(along > 0f && lateral < w.GapHalfWidth + gapSlack);
        }

        public static float Band => WallBand;

        // ---------------- 자리 찾기 ----------------

        /// <summary>캠프에서 min~max m 떨어진 곳을 step 간격으로 훑어 조건에 맞는 자리 중 하나를 시드로 고릅니다.</summary>
        private static bool FindSite(IslandMap map, DeterministicRandom rng, List<Vector3> sites, float min, float max, float step, float clearance,
            Func<float, float, bool> ok, out Vector2 pick)
        {
            var f = map.Field;
            var camp = new Vector2(map.CampPosition.x, map.CampPosition.z);
            var found = new List<Vector2>();
            int r = (int)Math.Ceiling(max / step);
            for (int j = -r; j <= r; j++)
                for (int i = -r; i <= r; i++)
                {
                    var p = camp + new Vector2(i * step, j * step);
                    float d = Vector2.Distance(p, camp);
                    if (d < min || d > max || !f.Contains(p.x, p.y)) continue;
                    bool clear = true;
                    foreach (var s in sites)
                    {
                        float need = Math.Max(s.y, clearance);
                        if ((new Vector2(s.x, s.z) - p).sqrMagnitude < need * need) { clear = false; break; }
                    }
                    if (clear && ok(p.x, p.y)) found.Add(p);
                }
            pick = default;
            // 칸 순서는 시드와 무관하게 같고 고르는 난수만 시드에서 나오므로 결정적입니다.
            int index = rng.Range(0, Math.Max(1, found.Count));
            if (found.Count == 0) return false;
            pick = found[Math.Min(index, found.Count - 1)];
            return true;
        }

        private static float Angle(Vector2 from, Vector2 to) => (float)Math.Atan2(to.y - from.y, to.x - from.x);

        private static float Relief(IslandHeightField f, float x, float z, float radius, out float low)
        {
            low = float.MaxValue;
            float high = float.MinValue;
            for (int k = 0; k <= 12; k++)
            {
                float a = k * 0.5236f, r = k == 12 ? 0f : radius;
                float y = f.SampleHeight(x + (float)Math.Cos(a) * r, z + (float)Math.Sin(a) * r);
                low = Math.Min(low, y);
                high = Math.Max(high, y);
            }
            return high - low;
        }

        private static float MinGround(IslandHeightField f, float x, float z, float radius)
        {
            Relief(f, x, z, radius, out float outer);
            Relief(f, x, z, radius * 0.5f, out float inner);
            return Math.Min(outer, inner);
        }

        private static float MaxGround(IslandHeightField f, float x, float z, float radius)
        {
            float high = float.MinValue;
            for (int k = 0; k <= 12; k++)
            {
                float a = k * 0.5236f, r = k == 12 ? 0f : radius;
                high = Math.Max(high, f.SampleHeight(x + (float)Math.Cos(a) * r, z + (float)Math.Sin(a) * r));
                high = Math.Max(high, f.SampleHeight(x + (float)Math.Cos(a) * r * 0.5f, z + (float)Math.Sin(a) * r * 0.5f));
            }
            return high;
        }

        /// <summary>반지름 안의 땅 칸 높이를 바꿉니다. shape(거리, 원래 높이) → 새 높이.</summary>
        private static void Stamp(IslandHeightField f, float cx, float cz, float radius, Func<float, float, float> shape) =>
            Stamp(f, cx, cz, radius, (x, z, h) =>
            {
                float dx = x - cx, dz = z - cz;
                return shape((float)Math.Sqrt(dx * dx + dz * dz), h);
            }, true);

        private static void Stamp(IslandHeightField f, float cx, float cz, float radius, Func<float, float, float, float> shape, bool circle = true)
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
                    float dx = wx - cx, dz = wz - cz;
                    if (circle && dx * dx + dz * dz > radius * radius) continue;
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

    /// <summary>
    /// 걸어서 갈 수 있는지 보는 4m 격자. 땅(해수면 위)이고 절벽·동굴 벽이 아니면 걸을 수 있습니다.
    /// 지금 이동은 Terrain 경사와 상관없이 오를 수 있으므로 경사는 보지 않습니다.
    /// </summary>
    public sealed class IslandWalkGrid
    {
        public const float Step = 4f;
        private readonly IslandHeightField _f;
        private readonly int _n;
        private readonly bool[] _walk;
        private readonly int[] _from;

        public IslandWalkGrid(IslandHeightField f, List<IslandLandmarks.Wall> walls, bool sealLadders)
        {
            _f = f;
            _n = (int)Math.Ceiling(f.Size / Step) + 1;
            _walk = new bool[_n * _n];
            _from = new int[_n * _n];
            for (int j = 0; j < _n; j++)
                for (int i = 0; i < _n; i++)
                {
                    var p = Cell(i, j);
                    bool ok = f.Contains(p.x, p.y) && f.SampleHeight(p.x, p.y) > 0.05f;
                    if (ok)
                        foreach (var w in walls)
                            // 4m 칸 중심이 입구(폭 3~5m) 안에 들어오지 않을 수 있어 입구를 반 칸만큼 넓게 봅니다.
                            if (IslandLandmarks.InWall(w, p, IslandLandmarks.Band, sealLadders, Step * 0.55f)) { ok = false; break; }
                    _walk[j * _n + i] = ok;
                }
        }

        private Vector2 Cell(int i, int j) => new Vector2(_f.Origin + i * Step, _f.Origin + j * Step);

        private int Nearest(Vector2 p)
        {
            int i = Mathf.Clamp((int)Math.Round((p.x - _f.Origin) / Step), 0, _n - 1);
            int j = Mathf.Clamp((int)Math.Round((p.y - _f.Origin) / Step), 0, _n - 1);
            int k = j * _n + i;
            if (_walk[k]) return k;
            // 목표가 벽 띠나 물가에 걸치면 바로 옆 걸을 수 있는 칸을 씁니다.
            for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++)
                {
                    int ii = i + di, jj = j + dj;
                    if (ii < 0 || jj < 0 || ii >= _n || jj >= _n) continue;
                    if (_walk[jj * _n + ii]) return jj * _n + ii;
                }
            return k;
        }

        /// <summary>start에서 4방향으로 퍼져 나갑니다. 이후 Reachable·PathTo가 이 결과를 씁니다.</summary>
        public void Flood(Vector2 start)
        {
            for (int k = 0; k < _from.Length; k++) _from[k] = -2;
            int s = Nearest(start);
            if (!_walk[s]) return;
            var queue = new Queue<int>();
            _from[s] = -1;
            queue.Enqueue(s);
            while (queue.Count > 0)
            {
                int k = queue.Dequeue();
                int i = k % _n, j = k / _n;
                Visit(i + 1, j); Visit(i - 1, j); Visit(i, j + 1); Visit(i, j - 1);

                void Visit(int ii, int jj)
                {
                    if (ii < 0 || jj < 0 || ii >= _n || jj >= _n) return;
                    int q = jj * _n + ii;
                    if (!_walk[q] || _from[q] != -2) return;
                    _from[q] = k;
                    queue.Enqueue(q);
                }
            }
        }

        public bool Reachable(Vector2 p) => _from[Nearest(p)] != -2;

        /// <summary>목표에서 출발점까지 거꾸로 이은 길(목표 쪽이 0번).</summary>
        public bool PathTo(Vector2 target, List<Vector2> path)
        {
            path.Clear();
            int k = Nearest(target);
            if (_from[k] == -2) return false;
            for (; k >= 0; k = _from[k]) path.Add(Cell(k % _n, k / _n));
            return true;
        }
    }
}
