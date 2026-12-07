using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 레벨 요청서 L01의 필수 구조물을 섬에 넣습니다.
    /// 무작위로 만들고 검사만 하면 조건이 늘수록 통과하는 시드가 줄어들기 때문에, 자리를 먼저 찾고 필요하면 지형을 다듬어서 넣습니다.
    /// 지형은 원·직선이 보이지 않게 노이즈로 모양을 흔들고 가장자리를 넓게 섞습니다.
    /// 자리를 끝내 못 찾으면 LandmarkErrors에 적고, IslandValidator가 그 시드를 떨어뜨립니다.
    /// 배치 거리·크기는 요청서에서 미정인 값이라 아래 상수에 임시값으로 둡니다(기획 확정 후 조정).
    /// </summary>
    public static class IslandLandmarks
    {
        // ---- 임시값 (요청서 3장 "미정") ----
        public const float StartZoneRadius = 30f;
        public const float StartPondMaxDistance = 60f;
        public const float PondRadius = 7f;
        public const float PlateauRadius = 45f;
        public const float PlateauRise = 10f;
        public const float CaveLength = 9f;
        public const int CluesPerFuel = 3;
        public const float ClueSpacing = 18f;
        public const int MinSmallIslands = 2;
        public const int MaxSmallIslandFuel = 3;
        /// <summary>작은 섬으로 치는 최소 크기: 해안에서 가장 먼 곳이 이만큼(m) 떨어져 있어야 합니다.</summary>
        public const float SmallIslandMinCoast = 5f;

        /// <summary>나무·바위를 뿌리기 전: 시작 구역, 고원, 동굴 입구, 연못, 큰 나무.</summary>
        public static void PlaceBeforeScatter(IslandMap map)
        {
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("landmarks")));
            var sites = new List<Vector3>(); // xz = 위치, y(재사용) = 차지 반지름
            var camp = new Vector2(map.CampPosition.x, map.CampPosition.z);
            sites.Add(new Vector3(camp.x, StartZoneRadius, camp.y));

            PlaceStartZone(map, rng, sites);
            PlacePlateau(map, rng, sites);
            PlaceCave(map, rng, sites);
            PlacePond(map, rng, sites, outsideStart: true);
            PlaceBigTree(map, rng, sites);
        }

        /// <summary>나무·바위를 뿌린 뒤: 돌산 위 연료통(돌산은 뿌리기 단계에서 생김), 작은 섬 연료통, 단서 잔해.</summary>
        public static void PlaceAfterScatter(IslandMap map)
        {
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("landmarks-after")));
            PlaceCliffTop(map, rng);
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

            // 거점 터: 캠프에서 섬 안쪽으로. 16m x 16m가 들어가게 반지름 12m를 평평하게 하고 바깥 8m는 원래 지면과 섞습니다.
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
            if (baseOk)
            {
                float baseY = Math.Max(f.SampleHeight(baseSite.x, baseSite.y), 0.9f);
                IslandMapGenerator.Flatten(f, baseSite.x, baseSite.y, baseY, 12f, 20f);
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
                AddAt(map, IslandLandmarkKind.Plane, IslandLandmarkKind.BaseSite, new Vector3(at.x, 0f, at.y), map.CampYaw + rng.Range(70f, 110f), 6f, 0f);
                // 기장: 비행기 옆 물가 모래 위.
                var pilot = OnLand(f, camp + toSea * Math.Max(2f, d - 3f) + side * 5f, -toSea);
                Add(map, IslandLandmarkKind.Pilot, IslandLandmarkKind.BaseSite, pilot, map.CampYaw + 180f + rng.Range(-30f, 30f), 1f, 0f);
                plane = true;
                break;
            }
            if (!plane) map.LandmarkErrors.Add("비행기: 캠프 앞바다에 띄울 물이 없음");

            // 화물 잔해와 첫 연료통(미량): 캠프 옆에 흩어진 모양으로.
            var cargo = OnLand(f, camp - side * rng.Range(7f, 11f) + toSea * rng.Range(-1f, 2f), -toSea);
            Add(map, IslandLandmarkKind.Cargo, IslandLandmarkKind.BaseSite, cargo, rng.Range(0f, 360f), 2f, 0f);
            float fa = rng.Range(0f, 6.2832f);
            var fuel = OnLand(f, cargo + new Vector2((float)Math.Cos(fa), (float)Math.Sin(fa)) * 2.2f, -toSea);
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
                if (f.SampleRegion(x, z) != 1 || f.SampleCoast(x, z) < PondRadius + 8f) return false;
                float y = f.SampleHeight(x, z);
                if (y < minY || y > 40f) return false;
                return Relief(f, x, z, PondRadius + 3f, out _) < 5f;
            }
            bool found = FindSite(map, rng, sites, min, max, outsideStart ? 12f : 3f, PondRadius + 10f, Ok, out var p);
            if (!found)
            {
                minY = 1.3f;
                found = FindSite(map, rng, sites, min, max, outsideStart ? 12f : 3f, PondRadius + 10f, Ok, out p);
            }
            if (!found)
            {
                map.LandmarkErrors.Add(outsideStart ? "수원: 시작 위치 밖에 연못 자리가 없음" : "민물 수원: 시작 위치 근처에 연못 자리가 없음");
                return;
            }
            float ground = MinGround(f, p.x, p.y, PondRadius + 2f);
            float surface = ground - 0.25f;
            float depth = Math.Max(0.4f, Math.Min(1.2f, surface - 0.65f));
            ulong shapeSeed = SeedHash.Combine(map.Seed, SeedHash.Id("pond"), (ulong)map.Landmarks.Count);
            float stretch = rng.Range(0.75f, 1.25f), turn = rng.Range(0f, 3.1416f);
            const float Bank = 7f;
            // 물가선이 원이 되지 않게 각도마다 반지름을 노이즈로 흔들고 한쪽으로 늘입니다.
            Stamp(f, p.x, p.y, PondRadius * 1.6f + Bank, (x, z, h) =>
            {
                float r = ShapeRadius(shapeSeed, x - p.x, z - p.y, PondRadius, 0.35f, stretch, turn, out float d);
                if (d < r)
                {
                    float t = d / r;
                    return Math.Min(h, surface - 0.15f - depth * (1f - t * t));
                }
                // 물가 둑: 수면보다 조금 높게 시작해 Bank m에 걸쳐 원래 지면으로 돌아갑니다.
                float s = IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((d - r) / Bank));
                float bank = surface + 0.25f;
                return bank + (h - bank) * s;
            });
            AddAt(map, IslandLandmarkKind.Pond, outsideStart ? IslandLandmarkKind.Pond : IslandLandmarkKind.BaseSite,
                new Vector3(p.x, surface, p.y), 0f, PondRadius * 1.4f, 0f);
            sites.Add(new Vector3(p.x, PondRadius + 12f, p.y));
        }

        // ---------------- 고원 (L01-12) ----------------

        /// <summary>
        /// 주변보다 높고 윗면이 완만한 넓은 땅. 가장자리는 25~35m에 걸쳐 원래 지면과 섞어 산자락처럼 보이게 합니다.
        /// 윗면에도 원래 기복을 조금 남겨 칼로 자른 듯한 평면이 되지 않게 합니다.
        /// </summary>
        private static void PlacePlateau(IslandMap map, DeterministicRandom rng, List<Vector3> sites)
        {
            var f = map.Field;
            const float R = PlateauRadius;
            bool Ok(float x, float z)
            {
                if (f.SampleRegion(x, z) != 1 || f.SampleCoast(x, z) < R + 40f) return false;
                return Relief(f, x, z, R, out float low) < 16f && low > 1.5f;
            }
            if (!FindSite(map, rng, sites, 110f, 420f, 20f, R + 40f, Ok, out var p))
            {
                map.LandmarkErrors.Add("고원: 자리가 없음");
                return;
            }
            float top = MaxGround(f, p.x, p.y, R * 0.6f) + PlateauRise * rng.Range(0.8f, 1.2f);
            ulong shapeSeed = SeedHash.Combine(map.Seed, SeedHash.Id("plateau"));
            ulong bumpSeed = SeedHash.Combine(map.Seed, SeedHash.Id("plateau-bump"));
            float stretch = rng.Range(0.7f, 1.3f), turn = rng.Range(0f, 3.1416f);
            float edge = rng.Range(25f, 35f);
            float low0 = MinGround(f, p.x, p.y, R + edge);
            Stamp(f, p.x, p.y, R * 1.6f + edge, (x, z, h) =>
            {
                float r = ShapeRadius(shapeSeed, x - p.x, z - p.y, R, 0.3f, stretch, turn, out float d);
                // 1 = 윗면, 0 = 원래 지면. 가장자리를 S자로 섞어 비탈이 산자락처럼 되게 합니다.
                float m = 1f - IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((d - r) / edge));
                if (m <= 0f) return h;
                float bump = 1.5f * ValueNoise.Fbm(bumpSeed, x / 40f, z / 40f, 3);
                float plateau = top + bump + (h - top) * 0.25f;
                return Math.Max(h, h + (plateau - h) * m);
            });
            AddAt(map, IslandLandmarkKind.Plateau, IslandLandmarkKind.Plateau, new Vector3(p.x, top, p.y), 0f, R, top - low0);
            sites.Add(new Vector3(p.x, R + 40f, p.y));
        }

        // ---------------- 동굴 입구 (L01-10) ----------------

        /// <summary>
        /// 언덕 비탈을 파고 들어가는 동굴 입구. 비탈 위쪽(오르막) 방향으로 좁은 골을 내고, 끝에 연료통을 둡니다.
        /// 입구 둘레는 그릴 때 바위 프리팹으로 덮습니다(동굴 입구 모델이 나오면 교체).
        /// </summary>
        private static void PlaceCave(IslandMap map, DeterministicRandom rng, List<Vector3> sites)
        {
            var f = map.Field;
            bool Ok(float x, float z)
            {
                if (f.SampleRegion(x, z) != 1 || f.SampleCoast(x, z) < 20f) return false;
                float y = f.SampleHeight(x, z);
                if (y < 2f) return false;
                // 언덕 비탈: 오르막 쪽으로 CaveLength m 가면 3m 넘게 높아지는 곳.
                var up = Uphill(f, x, z);
                float rise = f.SampleHeight(x + up.x * CaveLength, z + up.y * CaveLength) - y;
                return rise > 3f && f.SampleSlope(x, z) < 45f;
            }
            if (!FindSite(map, rng, sites, 100f, 500f, 6f, 30f, Ok, out var p))
            {
                map.LandmarkErrors.Add("동굴: 입구를 낼 비탈이 없음");
                return;
            }
            var dir = Uphill(f, p.x, p.y);
            float mouthY = f.SampleHeight(p.x, p.y);
            float depth = f.SampleHeight(p.x + dir.x * CaveLength, p.y + dir.y * CaveLength) - mouthY;
            ulong wobble = SeedHash.Combine(map.Seed, SeedHash.Id("cave"));
            Stamp(f, p.x, p.y, CaveLength + 8f, (x, z, h) =>
            {
                var v = new Vector2(x - p.x, z - p.y);
                float along = Vector2.Dot(v, dir);
                float lateral = Math.Abs(v.x * dir.y - v.y * dir.x);
                if (along < -3f || along > CaveLength + 1f) return h;
                // 골 폭을 조금씩 흔들어 곧은 홈이 되지 않게 합니다.
                // 입구 모델을 1.8배(폭 약 9~10m)로 놓으므로 골도 그만큼 넓혀 벽에 파묻히지 않게 합니다.
                float half = 3.8f + 0.6f * ValueNoise.Fbm(wobble, along / 4f, 0f, 2);
                float floor = mouthY + Math.Max(0f, along) * 0.12f;
                float target = floor + Math.Max(0f, lateral - half) * 1.6f;
                // 입구 앞쪽은 얕게 섞습니다.
                float fade = IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((along + 3f) / 3f));
                return Math.Min(h, h + (target - h) * fade);
            });
            float yawDeg = (float)(Math.Atan2(dir.x, dir.y) * (180.0 / Math.PI));
            AddAt(map, IslandLandmarkKind.Cave, IslandLandmarkKind.Cave, new Vector3(p.x, mouthY, p.y), yawDeg, CaveLength, depth);
            // 연료통은 입구 바로 앞 바깥에 둡니다(입구 안쪽은 검은 막으로 가려 보이지 않음).
            Add(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.Cave, p + dir * (CaveLength - 5.5f), 0f, 0.5f, 0f);
            sites.Add(new Vector3(p.x, 30f, p.y));
        }

        private static Vector2 Uphill(IslandHeightField f, float x, float z)
        {
            const float D = 4f;
            var g = new Vector2(f.SampleHeight(x + D, z) - f.SampleHeight(x - D, z), f.SampleHeight(x, z + D) - f.SampleHeight(x, z - D));
            if (g.sqrMagnitude < 1e-6f) return new Vector2(0f, 1f);
            g.Normalize();
            return g;
        }

        // ---------------- 절벽 위 연료통 (L01-11) ----------------

        /// <summary>
        /// 절벽은 따로 만들지 않고 생성된 돌산 하나를 고릅니다. 연료통은 돌산 꼭대기(그릴 때 레이캐스트로 높이를 찾음),
        /// 사다리 자리는 캠프 쪽 돌산 발치입니다. 사다리 모델·오르기 조작이 나오면 그 자리에 붙입니다.
        /// </summary>
        private static void PlaceCliffTop(IslandMap map, DeterministicRandom rng)
        {
            var f = map.Field;
            var camp = new Vector2(map.CampPosition.x, map.CampPosition.z);
            var found = new List<int>();
            for (int i = 0; i < map.Formations.Count; i++)
            {
                var c = map.Formations[i].Center;
                if (f.SampleRegion(c.x, c.z) != 1 || f.SampleCoast(c.x, c.z) < 10f) continue;
                float d = Vector2.Distance(new Vector2(c.x, c.z), camp);
                if (d < 80f || d > 480f) continue;
                found.Add(i);
            }
            if (found.Count == 0)
            {
                map.LandmarkErrors.Add("절벽: 본섬 땅 위에 돌산이 없음");
                return;
            }
            var formation = map.Formations[found[rng.Range(0, found.Count)]];
            var center = new Vector2(formation.Center.x, formation.Center.z);
            AddAt(map, IslandLandmarkKind.CliffTop, IslandLandmarkKind.CliffTop, formation.Center, 0f, formation.Radius, 0f);
            AddAt(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.CliffTop, formation.Center, 0f, 0.5f, 0f);
            var toCamp = camp - center;
            if (toCamp.sqrMagnitude < 1e-4f) toCamp = new Vector2(0f, -1f);
            toCamp.Normalize();
            var foot = center + toCamp * (formation.Radius * 0.75f);
            float yaw = (float)(Math.Atan2(-toCamp.x, -toCamp.y) * (180.0 / Math.PI));
            Add(map, IslandLandmarkKind.Ladder, IslandLandmarkKind.CliffTop, foot, yaw, 1f, 0f);
        }

        // ---------------- 작은 섬의 미량 연료통 (L01-03) ----------------

        private static void PlaceSmallIslandFuel(IslandMap map)
        {
            var f = map.Field;
            int n = f.Resolution;
            int placed = 0;
            foreach (var kv in SmallIslandCenters(f))
            {
                if (placed >= MaxSmallIslandFuel) break;
                int i = kv.Value;
                if (f.Heights[i] < 0.4f) continue;
                AddAt(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.FuelCan, f.CellToWorld(i % n, i / n), 0f, 0.5f, 0f, small: true);
                placed++;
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
            Add(map, IslandLandmarkKind.BigTree, IslandLandmarkKind.BigTree, p, rng.Range(0f, 360f), 3f, 0f);
            // 연료통 높이는 나무 모델 꼭대기에 맞춰 그릴 때 정합니다.
            Add(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.BigTree, p, 0f, 0.5f, 0f);
            sites.Add(new Vector3(p.x, 20f, p.y));
        }

        // ---------------- 단서 화물 잔해 (L01-17) ----------------

        /// <summary>시작 구역에서 각 연료통까지 걸어가는 길을 찾고, 연료통 쪽 끝에서부터 길을 따라 잔해를 놓습니다.</summary>
        private static void PlaceClues(IslandMap map, DeterministicRandom rng)
        {
            var f = map.Field;
            var grid = new IslandWalkGrid(f);
            var camp = new Vector2(map.CampPosition.x, map.CampPosition.z);
            grid.Flood(camp);
            var path = new List<Vector2>();
            foreach (var fuel in new List<IslandLandmark>(map.Landmarks))
            {
                if (fuel.Kind != IslandLandmarkKind.FuelCan || fuel.Site == IslandLandmarkKind.BaseSite) continue;
                var target = WalkTarget(map, fuel);
                if (fuel.Site == IslandLandmarkKind.FuelCan)
                {
                    // 작은 섬: 걸어서 못 가므로 통 둘레에 두 개만 둡니다.
                    for (int k = 0; k < 2; k++)
                    {
                        float a = rng.Range(0f, 6.2832f);
                        var c = target + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * rng.Range(3f, 5f);
                        if (f.SampleHeight(c.x, c.y) > 0.2f) AddClue(map, c, target);
                    }
                    continue;
                }
                if (!grid.PathTo(target, path)) continue; // 검증에서 "걸어서 못 감"으로 떨어집니다.
                // path[0] = 연료통 쪽. 누적 거리가 ClueSpacing을 넘을 때마다 하나씩, 길에서 조금씩 비켜 놓습니다.
                float walked = 0f, next = ClueSpacing * 0.6f;
                int placed = 0;
                for (int i = 1; i < path.Count && placed < CluesPerFuel; i++)
                {
                    walked += Vector2.Distance(path[i - 1], path[i]);
                    if (walked < next) continue;
                    var at = path[i] + new Vector2(rng.Range(-2.5f, 2.5f), rng.Range(-2.5f, 2.5f));
                    if (f.SampleHeight(at.x, at.y) <= 0.2f) at = path[i];
                    AddClue(map, at, path[Math.Max(0, i - 2)]);
                    placed++;
                    next += ClueSpacing * rng.Range(0.8f, 1.2f);
                }
            }
        }

        /// <summary>걸어서 닿아야 하는 지점. 돌산 위 연료통은 사다리 자리(돌산 발치)입니다.</summary>
        public static Vector2 WalkTarget(IslandMap map, in IslandLandmark fuel)
        {
            if (fuel.Site == IslandLandmarkKind.CliffTop)
                foreach (var l in map.Landmarks)
                    if (l.Kind == IslandLandmarkKind.Ladder) return new Vector2(l.Position.x, l.Position.z);
            return new Vector2(fuel.Position.x, fuel.Position.z);
        }

        private static void AddClue(IslandMap map, Vector2 at, Vector2 toward)
        {
            var d = toward - at;
            float yaw = d.sqrMagnitude > 1e-4f ? (float)(Math.Atan2(d.x, d.y) * (180.0 / Math.PI)) : 0f;
            Add(map, IslandLandmarkKind.ClueCargo, IslandLandmarkKind.ClueCargo, at, yaw, 1f, 0f);
        }

        // ---------------- 자리 찾기·지형 다듬기 ----------------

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

        /// <summary>
        /// 노이즈로 흔든 타원 반지름. 각도마다 반지름이 ±wobble만큼 바뀌고 turn 방향으로 stretch배 늘어납니다.
        /// distance는 (dx, dz)까지의 거리입니다.
        /// </summary>
        private static float ShapeRadius(ulong seed, float dx, float dz, float radius, float wobble, float stretch, float turn, out float distance)
        {
            distance = (float)Math.Sqrt(dx * dx + dz * dz);
            if (distance < 1e-4f) return radius;
            float c = (float)Math.Cos(turn), s = (float)Math.Sin(turn);
            float u = (dx * c + dz * s) / distance, v = (-dx * s + dz * c) / distance;
            // 늘인 타원: 방향 (u, v)에서의 반지름.
            float ellipse = 1f / (float)Math.Sqrt(u * u / (stretch * stretch) + v * v * stretch * stretch);
            float n = ValueNoise.Fbm(seed, u * 1.7f + 10f, v * 1.7f + 10f, 3);
            return radius * ellipse * (1f + wobble * n);
        }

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

    /// <summary>
    /// 걸어서 갈 수 있는지 보는 4m 격자. 땅(해수면 위)이면 걸을 수 있습니다.
    /// 지금 이동은 Terrain 경사와 상관없이 오를 수 있으므로 경사는 보지 않습니다.
    /// </summary>
    public sealed class IslandWalkGrid
    {
        public const float Step = 4f;
        private readonly IslandHeightField _f;
        private readonly int _n;
        private readonly bool[] _walk;
        private readonly int[] _from;

        public IslandWalkGrid(IslandHeightField f)
        {
            _f = f;
            _n = (int)Math.Ceiling(f.Size / Step) + 1;
            _walk = new bool[_n * _n];
            _from = new int[_n * _n];
            for (int j = 0; j < _n; j++)
                for (int i = 0; i < _n; i++)
                {
                    var p = Cell(i, j);
                    _walk[j * _n + i] = f.Contains(p.x, p.y) && f.SampleHeight(p.x, p.y) > 0.05f;
                }
        }

        private Vector2 Cell(int i, int j) => new Vector2(_f.Origin + i * Step, _f.Origin + j * Step);

        private int Nearest(Vector2 p)
        {
            int i = Mathf.Clamp((int)Math.Round((p.x - _f.Origin) / Step), 0, _n - 1);
            int j = Mathf.Clamp((int)Math.Round((p.y - _f.Origin) / Step), 0, _n - 1);
            int k = j * _n + i;
            if (_walk[k]) return k;
            // 목표가 물가에 걸치면 바로 옆 걸을 수 있는 칸을 씁니다.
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
