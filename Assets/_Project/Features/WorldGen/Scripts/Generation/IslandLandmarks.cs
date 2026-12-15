using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 레벨 요청서 L01의 필수 구조물을 기준 섬 배치 L02의 순서·거리대대로 섬에 넣습니다.
    /// 1) 시작 안전 위치(남쪽 해변): 비행기·기장·거점 터(빈 평지)·수원. 12-10부터 시작 구역에는 비행기·기장 말고 아무것도 두지 않습니다.
    /// 2) 시작 위치에서 걷는 길의 길이를 재서 거리대로 나눔(직선 거리가 아님)
    /// 3) 근거리 큰 나무 → 중거리 동굴(고인돌)·멧돼지 서식지·늑대 서식지(가운데 뼈 굴, 서로 다른 방향) → 원거리 절벽 고원(모델)
    /// 4) 수원(서식지 안에 하나씩, 나머지는 빈 곳에 흩어) → 미량 연료통(해안·걸어 건너는 작은 섬) → 화물 잔해
    /// 걷는 길이 1,000m를 넘는 곳에는 두지 않습니다.
    /// 무작위로 만들고 검사만 하면 조건이 늘수록 통과하는 시드가 줄어들기 때문에, 자리를 먼저 찾고 필요하면 지형을 다듬어서 넣습니다.
    /// 지형은 원·직선이 보이지 않게 노이즈로 모양을 흔들고 가장자리를 넓게 섞습니다.
    /// 자리를 끝내 못 찾으면 LandmarkErrors에 적고, IslandValidator가 그 시드를 떨어뜨립니다.
    /// </summary>
    public static class IslandLandmarks
    {
        // ---- 시작 구역·수원 ----
        public const float StartZoneRadius = 30f;
        public const float StartPondMaxDistance = 60f;
        public const float PondRadius = 10f;
        public const float LakeRadius = 75f;
        internal static float ShoreWobble(float radius) => radius >= LakeRadius ? .20f : .35f;
        private const float PreferredGround = 3.95f;
        /// <summary>시작 위치 밖 수원 중 서식지 밖 빈 곳에 두는 수(서식지 안 2곳과 합쳐 6곳, L02).</summary>
        public const int GapPonds = 4;

        // ---- 거리대: 시작 위치에서 걷는 길의 길이(m, L02) ----
        public const float NearMin = 250f, NearMax = 450f;
        public const float MidMin = 450f, MidMax = 750f;
        public const float FarMin = 750f, FarMax = 1000f;
        /// <summary>중거리 구조물(동굴·서식지 둘)이 시작 위치에서 봤을 때 벌어져야 하는 각도(도).</summary>
        public const float MidSpreadDegrees = 60f;

        // ---- 구조물 크기 ----
        /// <summary>동굴 입구 모델(15m x 11m)이 차지하는 반지름.</summary>
        public const float CaveRadius = 9f;
        /// <summary>연료통을 동굴 입구 앞 몇 m에 둘지(입구 안쪽은 검게 막혀 있음).</summary>
        public const float CaveFuelAhead = 8f;
        /// <summary>동굴 모델(고인돌, 입구 기준 한쪽으로 14.5m 뻗음) 밑을 고르게 펴는 반지름(m). 나무도 이 안(+5m)에는 두지 않습니다.</summary>
        public const float CavePad = 13f;
        public const float HabitatRadius = 65f;
        /// <summary>늑대 서식지 가운데 뼈 굴 모델(15m x 11m) 밑을 고르게 펴는 반지름과, 연료통을 입구 앞 몇 m에 둘지.</summary>
        public const float WolfDenPad = 9f;
        public const float WolfDenFuelAhead = 5.5f;
        /// <summary>뼈 굴 둘레에서 나무·연못을 비우는 반지름(m).</summary>
        public const float WolfDenClear = 14f;

        // ---- 절벽 고원 모델(CE_CliffPlateau, 12-10 사용자 모델, 배율 1) ----
        // 모델 기준(Unity): 바닥 가운데가 원점, 긴 쪽이 X(반 길이 25m), 짧은 쪽이 Z(반 폭 15.3m).
        // 아래층 윗면 약 7.4m, 위층(한쪽으로 치우친 긴 바위) 약 14~16m. 둘레는 거의 수직 바위벽.
        public const float PlateauHalfLength = 25f, PlateauHalfWidth = 15.3f;
        /// <summary>모델 밑동이 땅에 묻히게 내리는 깊이(m). 벽 밑 울퉁불퉁한 치마가 땅 밑으로 들어갑니다.</summary>
        public const float PlateauSink = 0.8f;
        /// <summary>아래층 윗면 높이(모델 원점 기준, m).</summary>
        public const float PlateauLowerTop = 7.4f;
        /// <summary>사다리를 거는 아래층 가장자리(모델 기준 X, Z)와 벽 밑이 끝나는 Z. 앞(+Z) 쪽 벽, 위층에서 먼 오른쪽(-X).</summary>
        public const float PlateauLadderX = -16f, PlateauLadderEdgeZ = 11.8f, PlateauWallFootZ = 12.6f;
        /// <summary>연료통 자리: 아래층 넓은 곳(모델 기준 X, Z). 높이는 그릴 때 모델 윗면에 맞춥니다.</summary>
        public const float PlateauCanX = -16f, PlateauCanZ = 0f;
        /// <summary>예전 지형 절벽에서 쓰던 값(사다리 자리 높이 한도 등).</summary>
        public const float CliffWidth = 3f;
        public const float LadderMaxRise = 11.5f;

        // ---- 미량 연료통·잔해 ----
        public const int TraceCans = 5;
        /// <summary>미량 연료통 중 작은 섬에 두는 최대 수(걸어서 건널 수 있는 섬만).</summary>
        public const int MaxIslandTraceCans = 2;
        public const float TraceApart = 110f;
        public const int CluesPerFuel = 3;
        public const float ClueSpacing = 18f;
        public const int MinSmallIslands = 2;
        /// <summary>작은 섬으로 치는 최소 크기: 해안에서 가장 먼 곳이 이만큼(m) 떨어져 있어야 합니다.</summary>
        public const float SmallIslandMinCoast = 5f;

        /// <summary>나무·바위를 뿌리기 전: 시작 구역, 큰 나무, 동굴, 서식지 둘, 절벽 고원, 수원.</summary>
        public static void PlaceBeforeScatter(IslandMap map)
        {
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("landmarks")));
            var sites = new List<Vector3>(); // xz = 위치, y(재사용) = 차지 반지름
            var camp = new Vector2(map.CampPosition.x, map.CampPosition.z);
            sites.Add(new Vector3(camp.x, StartZoneRadius, camp.y));

            PlaceStartZone(map, rng, sites);
            var walk = new IslandWalkDistance(map.Field, camp, IslandWalkDistance.LandOnly);
            PlaceBigTree(map, rng, sites, walk);
            var mid = new List<Vector2>();
            PlaceCave(map, rng, sites, walk, mid);
            PlaceHabitat(map, rng, sites, walk, mid, IslandLandmarkKind.BoarHabitat);
            PlaceHabitat(map, rng, sites, walk, mid, IslandLandmarkKind.WolfHabitat);
            PlaceCliffPlateau(map, rng, sites, walk);
            PlaceGapPonds(map, rng, sites, walk);
        }

        /// <summary>나무·바위를 뿌린 뒤: 미량 연료통(바위·나무를 피해 둠), 화물 잔해.</summary>
        public static void PlaceAfterScatter(IslandMap map)
        {
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("landmarks-after")));
            PlaceTraceFuel(map, rng);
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

            // 12-10 사용자: 시작 구역에는 비행기·기장 말고 아무것도 두지 않는다(화물 잔해·첫 연료통·캠프 소품 없음).
            // 뒤 단계 난수가 바뀌지 않게 예전에 화물·통 자리에 쓰던 난수 4개는 그대로 뽑아 버린다.
            rng.Range(7f, 11f); rng.Range(-1f, 2f); rng.Range(0f, 360f); rng.Range(0f, 6.2832f); rng.Range(0f, 360f);

            // 민물 수원: 시작 위치에서 60m 안(직선).
            if (FindPond(map, rng, sites, null, 22f, StartPondMaxDistance, 3f, out var pond)) StampPond(map, rng, sites, pond, IslandLandmarkKind.BaseSite);
            else map.LandmarkErrors.Add("민물 수원: 시작 위치 근처에 연못 자리가 없음");
        }

        private static Vector2 OnLand(IslandHeightField f, Vector2 p, Vector2 inland)
        {
            for (int i = 0; i < 40 && f.SampleHeight(p.x, p.y) < 0.4f; i++) p += inland;
            return p;
        }


        // ---------------- 연못 (L01-09, L01-13) ----------------

        /// <summary>연못 자리: 1차는 넉넉한 땅, 2차는 낮은 땅도 허용하고 연못을 얕게 팝니다(바닥이 해수면 위에 남게).</summary>
        private static bool PondOk(IslandHeightField f, float x, float z, float minY)
        {
            if (f.SampleRegion(x, z) != 1 || f.SampleCoast(x, z) < PondRadius + 8f) return false;
            float y = f.SampleHeight(x, z);
            if (y < minY || y > 40f) return false;
            return Relief(f, x, z, PondRadius + 3f, out float low) < 5f && low >= minY;
        }

        private static bool FindPond(IslandMap map, DeterministicRandom rng, List<Vector3> sites, IslandWalkDistance walk, float min, float max, float step, out Vector2 p)
        {
            var f = map.Field;
            return FindSite(map, rng, sites, walk, min, max, step, PondRadius + 10f, (x, z) => PondOk(f, x, z, PreferredGround), out p)
                || FindSite(map, rng, sites, walk, min, max, step, PondRadius + 10f, (x, z) => PondOk(f, x, z, 1.3f), out p,
                    score: q => MinGround(f, q.x, q.y, PondRadius + 2f));
        }

        /// <summary>p에 연못을 파고 수원으로 적습니다. site는 연못이 속한 곳(시작 구역, 서식지, 그 밖 = Pond).</summary>
        private static void StampPond(IslandMap map, DeterministicRandom rng, List<Vector3> sites, Vector2 p, IslandLandmarkKind site,
            float radius = PondRadius)
        {
            var f = map.Field;
            ulong shapeSeed = SeedHash.Combine(map.Seed, SeedHash.Id("pond"), (ulong)map.Landmarks.Count);
            bool lake = radius >= LakeRadius;
            float stretch = lake ? rng.Range(.96f, 1.04f) : rng.Range(.75f, 1.25f);
            float turn = rng.Range(0f, 3.1416f);
            float wobble = ShoreWobble(radius);
            // 물가의 낮은 쪽을 기준으로 파내고, 해수면 위에 바닥을 남긴다.
            float ground = MinGround(f, p.x, p.y, radius + 2f);
            int samples = lake ? 512 : 64;
            for (int i = 0; i < samples; i++)
            {
                float angle = i * (2f * Mathf.PI / samples);
                float dx = (float)Math.Cos(angle), dz = (float)Math.Sin(angle);
                float r = ShapeRadius(shapeSeed, dx, dz, radius, wobble, stretch, turn, out _) + f.Cell;
                ground = Math.Min(ground, f.SampleHeight(p.x + dx * r, p.y + dz * r));
                if (lake)
                    for (float t = 3f; t < r; t += 3f)
                        ground = Math.Min(ground, f.SampleHeight(p.x + dx * t, p.y + dz * t));
            }
            float surface = ground - .2f;
            float depth = Math.Min(3.85f, surface - .45f);
            float bankWidth = lake ? 22f : 7f;
            map.Ponds.Add((p, shapeSeed, stretch, turn, radius));
            // 물가선이 원이 되지 않게 각도마다 반지름을 노이즈로 흔들고 한쪽으로 늘입니다.
            Stamp(f, p.x, p.y, radius * (lake ? 1.26f : 1.6f) + bankWidth, (x, z, h) =>
            {
                float r = ShapeRadius(shapeSeed, x - p.x, z - p.y, radius, wobble, stretch, turn, out float d);
                if (d >= r + bankWidth) return h;
                if (d < r)
                {
                    float t = d / r;
                    float basin = 1f - IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((t - .16f) / .84f));
                    if (lake)
                    {
                        // 완만한 모래톱과 깊은 구간이 번갈아 나오도록 물가 폭을 바꾼다.
                        float shelf = 19f + 9f * ValueNoise.Fbm(shapeSeed, x * .035f, z * .035f, 2);
                        basin = IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((r - d) / shelf));
                    }
                    float silt = .12f * ValueNoise.Fbm(shapeSeed, x * .55f, z * .55f, 2);
                    return Math.Min(h, surface - .12f - (depth - .12f + silt) * basin);
                }
                // 물가 둑: 수면보다 조금 높게 시작해 Bank m에 걸쳐 원래 지면으로 돌아갑니다.
                float s = IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((d - r) / bankWidth));
                return Math.Min(h, ground + (h - ground) * s);
            });
            AddAt(map, IslandLandmarkKind.Pond, site, new Vector3(p.x, surface, p.y), 0f, lake ? radius : radius * 1.4f, 0f);
            sites.Add(new Vector3(p.x, lake ? 136f : radius + 12f, p.y));
        }

        private static bool PlaceLake(IslandMap map, DeterministicRandom rng, List<Vector3> sites, IslandWalkDistance walk)
        {
            var f = map.Field;
            float best = float.MaxValue;
            Vector2 pick = default;
            // 최대 물가 반경 94m와 경사 전환부 22m를 확보한 뒤 기존 구조물의 여유 거리도 보존한다.
            const float reach = 117f;
            for (float z = f.Origin + reach; z < -f.Origin - reach; z += 12f)
            for (float x = f.Origin + reach; x < -f.Origin - reach; x += 12f)
            {
                if (f.SampleRegion(x,z) != 1 || f.SampleCoast(x,z) < 104f) continue;
                var p = new Vector2(x,z);
                float distance = walk.At(p);
                if (distance > FarMax || distance >= best) continue;
                bool blocked = false;
                foreach (var site in sites)
                    if (Vector2.Distance(p, new Vector2(site.x, site.z)) < reach + site.y) { blocked = true; break; }
                if (blocked) continue;
                float relief = Relief(f, x, z, 92f, out float low);
                float inner = Relief(f, x, z, 52f, out float middle);
                if (Math.Min(low, middle) < PreferredGround) continue;
                float score = distance + 24f * Math.Max(relief, inner);
                if (score >= best) continue;
                best = score;
                pick = p;
            }
            if (best == float.MaxValue) return false;
            StampPond(map, rng, sites, pick, IslandLandmarkKind.Pond, LakeRadius);
            return true;
        }

        /// <summary>
        /// 서식지 밖 빈 곳의 수원 GapPonds곳. 이미 놓은 구조물·수원에서 가장 먼 자리부터 골라 섬 전체에 흩어지게 합니다(L02 5장).
        /// </summary>
        private static void PlaceGapPonds(IslandMap map, DeterministicRandom rng, List<Vector3> sites, IslandWalkDistance walk)
        {
            var f = map.Field;
            const float Step = 8f;
            var candidates = new List<Vector2>();
            int cells = (int)Math.Ceiling(f.Size / Step);
            for (int pass = 0; pass < 2 && candidates.Count == 0; pass++)
            {
                float minY = pass == 0 ? PreferredGround : 1.3f;
                for (int j = 0; j < cells; j++)
                    for (int i = 0; i < cells; i++)
                    {
                        var p = new Vector2(f.Origin + (i + 0.5f) * Step, f.Origin + (j + 0.5f) * Step);
                        if (!f.Contains(p.x, p.y)) continue;
                        float d = walk.At(p);
                        if (d < 120f || d > FarMax) continue;
                        if (PondOk(f, p.x, p.y, minY)) candidates.Add(p);
                    }
            }
            int placed = PlaceLake(map, rng, sites, walk) ? 1 : 0;
            for (int n = placed; n < GapPonds; n++)
            {
                int best = -1;
                float bestScore = float.MinValue;
                for (int c = 0; c < candidates.Count; c++)
                {
                    var p = candidates[c];
                    float near = float.MaxValue;
                    bool blocked = false;
                    foreach (var s in sites)
                    {
                        float gap = Vector2.Distance(new Vector2(s.x, s.z), p);
                        if (gap < Math.Max(s.y, PondRadius + 10f)) { blocked = true; break; }
                        near = Math.Min(near, gap - s.y);
                    }
                    if (blocked) continue;
                    // 같은 시드면 같은 결과가 나오도록 칸마다 정해진 흔들림만 섞습니다.
                    float score = near * (0.85f + 0.15f * Hash01(map.Seed, c));
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = c;
                    }
                }
                if (best < 0) break;
                StampPond(map, rng, sites, candidates[best], IslandLandmarkKind.Pond);
                placed++;
            }
            if (placed < GapPonds) map.LandmarkErrors.Add($"수원: 빈 곳 연못 {placed}곳 < {GapPonds}곳");
        }

        private static float Hash01(ulong seed, int i) => (SeedHash.Combine(seed, SeedHash.Id("gap-pond"), (ulong)i) % 10000UL) / 10000f;

        // ---------------- 큰 나무 (L01-16, L02 근거리) ----------------

        /// <summary>근거리(걷는 길 250~450m)의 완만한 땅. 연료통은 나무 꼭대기 발판 위(그릴 때 모델 높이에 맞춤), 사다리로 오릅니다.</summary>
        private static void PlaceBigTree(IslandMap map, DeterministicRandom rng, List<Vector3> sites, IslandWalkDistance walk)
        {
            var f = map.Field;
            bool Ok(float x, float z) =>
                f.SampleRegion(x, z) == 1 && f.SampleCoast(x, z) >= 20f && f.SampleSlope(x, z) <= 12f && f.SampleHeight(x, z) > 1f
                && Relief(f, x, z, 10f, out _) < 2f;
            if (!FindSite(map, rng, sites, walk, NearMin, NearMax, 6f, 28f, Ok, out var p))
            {
                map.LandmarkErrors.Add("큰 나무: 근거리에 자리가 없음");
                return;
            }
            Add(map, IslandLandmarkKind.BigTree, IslandLandmarkKind.BigTree, p, rng.Range(0f, 360f), 3f, 0f);
            Add(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.BigTree, p, 0f, 0.5f, 0f);
            sites.Add(new Vector3(p.x, 28f, p.y));
        }

        // ---------------- 동굴 입구 (L01-10, L02 중거리) ----------------

        /// <summary>
        /// 고른 땅에 바위 굴 입구 모델을 세웁니다. 입구(모델 앞)는 시작 위치 쪽을 보고, 뒤쪽은 지형을 둔덕처럼 올려 언덕에 묻힌 것처럼 보이게 합니다.
        /// 연료통은 입구 앞에 둡니다(입구 안쪽은 검게 막음).
        /// </summary>
        private static void PlaceCave(IslandMap map, DeterministicRandom rng, List<Vector3> sites, IslandWalkDistance walk, List<Vector2> mid)
        {
            var f = map.Field;
            var camp = new Vector2(map.CampPosition.x, map.CampPosition.z);
            bool Ok(float x, float z)
            {
                if (f.SampleRegion(x, z) != 1 || f.SampleCoast(x, z) < 25f) return false;
                float y = f.SampleHeight(x, z);
                return y >= 1.5f && y < 45f && f.SampleSlope(x, z) < 14f && Relief(f, x, z, CaveRadius, out _) < 3f;
            }
            if (!FindMid(map, rng, sites, walk, mid, 6f, 30f, Ok, out var p))
            {
                map.LandmarkErrors.Add("동굴: 중거리에 자리가 없음");
                return;
            }
            var front = camp - p;
            if (front.sqrMagnitude < 1e-4f) front = new Vector2(0f, -1f);
            front.Normalize();
            float y0 = f.SampleHeight(p.x, p.y);
            var back = p - front * 8f;
            Stamp(f, p.x, p.y, 30f, (x, z, h) =>
            {
                var v = new Vector2(x - p.x, z - p.y);
                // 모델 밑을 고르게: CavePad 안은 y0, 7m 더 가며 원래 지면과 섞습니다.
                float pad = 1f - IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((v.magnitude - CavePad) / 7f));
                float g = h + (y0 - h) * pad;
                // 뒤쪽 둔덕: 입구 뒤 8m를 가운데로 높이 3m, 입구 앞쪽으로는 올리지 않습니다.
                float md = Vector2.Distance(new Vector2(x, z), back);
                float mound = 3f * (1f - IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate(md / 10f)));
                float along = Vector2.Dot(v, front);
                float behind = IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((-along + 2f) / 5f));
                return g + mound * behind;
            });
            float yawDeg = Bearing(front);
            AddAt(map, IslandLandmarkKind.Cave, IslandLandmarkKind.Cave, new Vector3(p.x, y0, p.y), yawDeg, CavePad, 0f);
            Add(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.Cave, p + front * CaveFuelAhead, 0f, 0.5f, 0f);
            sites.Add(new Vector3(p.x, 30f, p.y));
            mid.Add(p);
        }

        /// <summary>중거리에서, 이미 놓은 중거리 구조물과 방향이 벌어진 자리. 못 찾으면 각도를 줄여 한 번 더 찾습니다.</summary>
        private static bool FindMid(IslandMap map, DeterministicRandom rng, List<Vector3> sites, IslandWalkDistance walk, List<Vector2> mid,
            float step, float clearance, Func<float, float, bool> ok, out Vector2 p)
        {
            return FindSite(map, rng, sites, walk, MidMin, MidMax, step, clearance, ok, out p, q => Apart(map, mid, q, MidSpreadDegrees))
                || FindSite(map, rng, sites, walk, MidMin, MidMax, step, clearance, ok, out p, q => Apart(map, mid, q, MidSpreadDegrees * 0.6f));
        }

        // ---------------- 멧돼지·늑대 서식지 (L01-14·15, L02 중거리) ----------------

        /// <summary>
        /// 반지름 HabitatRadius의 구역. 가운데 근처에 연료통(16L), 안쪽에 수원 하나를 둡니다. 동물은 사냥 쪽이 구역(IWildlifeHabitat.Zones)을 보고 냅니다.
        /// </summary>
        private static void PlaceHabitat(IslandMap map, DeterministicRandom rng, List<Vector3> sites, IslandWalkDistance walk, List<Vector2> mid, IslandLandmarkKind kind)
        {
            var f = map.Field;
            string name = kind == IslandLandmarkKind.BoarHabitat ? "멧돼지 서식지" : "늑대 서식지";
            bool Ok(float x, float z)
            {
                if (f.SampleRegion(x, z) != 1 || f.SampleCoast(x, z) < 45f) return false;
                float y = f.SampleHeight(x, z);
                return y > 1.5f && y < 45f && f.SampleSlope(x, z) < 20f && Relief(f, x, z, 40f, out _) < 14f;
            }
            // 12-11 사용자 "늑대 서식지 어디 갔음?": 조건이 까다로워 섬 모양에 따라 절반 가까이 빠졌다.
            // 서식지는 꼭 있어야 하므로 조건을 단계적으로 풀어서라도 둔다(땅 조건 → 거리대 → 섬 어디든).
            bool Relaxed(float x, float z)
            {
                if (f.SampleRegion(x, z) != 1 || f.SampleCoast(x, z) < 28f) return false;
                float y = f.SampleHeight(x, z);
                return y > 1.2f && y < 60f && f.SampleSlope(x, z) < 28f && Relief(f, x, z, 30f, out _) < 20f;
            }
            bool Anywhere(float x, float z) => f.SampleRegion(x, z) == 1 && f.SampleCoast(x, z) >= 15f && f.SampleHeight(x, z) > 1f;
            if (!FindMid(map, rng, sites, walk, mid, 10f, HabitatRadius + 5f, Ok, out var p)
                && !FindMid(map, rng, sites, walk, mid, 10f, HabitatRadius + 5f, Relaxed, out p)
                && !FindSite(map, rng, sites, walk, MidMin - 150f, MidMax + 200f, 10f, HabitatRadius * 0.7f, Relaxed, out p, q => Apart(map, mid, q, MidSpreadDegrees * 0.4f))
                && !FindSite(map, rng, sites, walk, 150f, 1e9f, 8f, 40f, Relaxed, out p)
                && !FindSite(map, rng, sites, walk, 120f, 1e9f, 8f, 30f, Anywhere, out p))
            {
                map.LandmarkErrors.Add(name + ": 섬에 자리가 없음");
                return;
            }
            AddAt(map, kind, kind, new Vector3(p.x, f.SampleHeight(p.x, p.y), p.y), 0f, HabitatRadius, 0f);
            mid.Add(p);

            // 연료통: 가운데에서 조금 비켜 둡니다. 늑대 서식지는 가운데 뼈 굴 입구 앞에 둡니다.
            var fuel = p;
            for (int k = 0; k < 12; k++)
            {
                float a = rng.Range(0f, 6.2832f), r = rng.Range(4f, 14f);
                var q = p + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * r;
                if (f.SampleRegion(q.x, q.y) == 1 && f.SampleCoast(q.x, q.y) > 10f && f.SampleSlope(q.x, q.y) < 25f)
                {
                    fuel = q;
                    break;
                }
            }
            var inside = new List<Vector3>();
            if (kind == IslandLandmarkKind.WolfHabitat)
            {
                fuel = PlaceWolfDen(map, p);
                inside.Add(new Vector3(p.x, WolfDenClear, p.y));
            }
            Add(map, IslandLandmarkKind.FuelCan, kind, fuel, 0f, 0.5f, 0f);

            // 서식지 안 수원: 가운데에서 22~45m, 연료통·뼈 굴과 겹치지 않게.
            inside.Add(new Vector3(fuel.x, 16f, fuel.y));
            foreach (var s in sites) inside.Add(s);
            var pondSpots = new List<Vector2>();
            for (int pass = 0; pass < 2 && pondSpots.Count == 0; pass++)
            {
                float minY = pass == 0 ? PreferredGround : 1.3f;
                for (float dz = -45f; dz <= 45f; dz += 4f)
                    for (float dx = -45f; dx <= 45f; dx += 4f)
                    {
                        float d = (float)Math.Sqrt(dx * dx + dz * dz);
                        if (d < 22f || d > 45f) continue;
                        var q = new Vector2(p.x + dx, p.y + dz);
                        if (f.Contains(q.x, q.y) && Clear(inside, q, PondRadius + 10f) && PondOk(f, q.x, q.y, minY)) pondSpots.Add(q);
                    }
            }
            if (pondSpots.Count > 0) StampPond(map, rng, sites, pondSpots[rng.Range(0, pondSpots.Count)], kind);
            else map.LandmarkErrors.Add(name + ": 안에 연못 자리가 없음");
            sites.Add(new Vector3(p.x, HabitatRadius + 5f, p.y));
        }

        /// <summary>
        /// 늑대 서식지 가운데에 뼈·발톱 자국이 있는 낮은 바위 굴(예전 동굴 입구 모델)을 세웁니다(12-10 사용자: "보내준 사진이 늑대 서식지").
        /// 입구는 시작 위치 쪽을 보고, 뒤쪽 지형을 둔덕처럼 올려 언덕에 묻힌 것처럼 보이게 합니다. 연료통 자리(입구 앞)를 돌려줍니다.
        /// </summary>
        private static Vector2 PlaceWolfDen(IslandMap map, Vector2 p)
        {
            var f = map.Field;
            var camp = new Vector2(map.CampPosition.x, map.CampPosition.z);
            var front = camp - p;
            if (front.sqrMagnitude < 1e-4f) front = new Vector2(0f, -1f);
            front.Normalize();
            float y0 = f.SampleHeight(p.x, p.y);
            var back = p - front * 6f;
            Stamp(f, p.x, p.y, 24f, (x, z, h) =>
            {
                var v = new Vector2(x - p.x, z - p.y);
                // 모델 밑을 고르게: WolfDenPad 안은 y0, 7m 더 가며 원래 지면과 섞습니다.
                float pad = 1f - IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((v.magnitude - WolfDenPad) / 7f));
                float g = h + (y0 - h) * pad;
                // 뒤쪽 둔덕: 입구 뒤 6m를 가운데로 높이 2.5m, 입구 앞쪽으로는 올리지 않습니다.
                float md = Vector2.Distance(new Vector2(x, z), back);
                float mound = 2.5f * (1f - IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate(md / 9f)));
                float along = Vector2.Dot(v, front);
                float behind = IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((-along + 2f) / 5f));
                return g + mound * behind;
            });
            AddAt(map, IslandLandmarkKind.WolfDen, IslandLandmarkKind.WolfHabitat, new Vector3(p.x, y0, p.y), Bearing(front), WolfDenPad, 0f);
            return p + front * WolfDenFuelAhead;
        }

        // ---------------- 절벽 고원 (L01-11·12, L02 원거리) ----------------

        /// <summary>
        /// 원거리의 고른 땅에 절벽 고원 모델(CE_CliffPlateau, 50m x 30m, 아래층 약 7m·위층 약 15m)을 세웁니다(12-10 사용자 모델로 교체).
        /// 지형은 모델 밑을 고르게 펴기만 하고(모델이 벽·윗면), 둘레는 넓게 원래 지면과 섞습니다.
        /// 모델의 사다리 쪽(+Z)이 시작 위치를 보게 돌리고, 그 벽 밑에 사다리 자리를 둡니다. 연료통은 아래층 윗면(사다리 하나로 닿음).
        /// </summary>
        private static void PlaceCliffPlateau(IslandMap map, DeterministicRandom rng, List<Vector3> sites, IslandWalkDistance walk)
        {
            var f = map.Field;
            const float A = PlateauHalfLength, Blend = 10f;
            bool Ok(float x, float z)
            {
                if (f.SampleRegion(x, z) != 1 || f.SampleCoast(x, z) < A + Blend + 15f) return false;
                if (f.SampleHeight(x, z) < 2f) return false;
                // 모델이 들어갈 땅이 고르고 둘레도 너무 높지 않아야 모델이 땅에 묻히거나 떠 보이지 않습니다.
                return Relief(f, x, z, A + 2f, out _) < 4f && Relief(f, x, z, A + Blend + 8f, out _) < 7f;
            }
            Func<Vector2, float> high = q => f.SampleHeight(q.x, q.y);
            // 12-11: 고른 땅이 모자란 섬에서 고원이 빠지지 않게, 모델 밑을 더 깎고 메우더라도 단계적으로 조건을 푼다.
            bool Rougher(float x, float z)
            {
                if (f.SampleRegion(x, z) != 1 || f.SampleCoast(x, z) < A + 12f) return false;
                if (f.SampleHeight(x, z) < 1.5f) return false;
                return Relief(f, x, z, A + 2f, out _) < 9f && Relief(f, x, z, A + Blend + 8f, out _) < 14f;
            }
            if (!FindSite(map, rng, sites, walk, FarMin, FarMax, 10f, A + 35f, Ok, out var p, null, high)
                && !FindSite(map, rng, sites, walk, FarMin - 100f, FarMax, 10f, A + 35f, Ok, out p, null, high)
                && !FindSite(map, rng, sites, walk, FarMin - 150f, FarMax + 150f, 10f, A + 25f, Rougher, out p, null, high)
                && !FindSite(map, rng, sites, walk, 350f, 1e9f, 10f, A + 20f, Rougher, out p, null, high))
            {
                map.LandmarkErrors.Add("절벽 고원: 원거리에 모델을 놓을 고른 땅이 없음");
                return;
            }
            var camp = new Vector2(map.CampPosition.x, map.CampPosition.z);
            var front = camp - p;
            if (front.sqrMagnitude < 1e-4f) front = new Vector2(0f, -1f);
            front.Normalize();
            float yawDeg = Bearing(front);
            // 모델 축(Unity 회전 yaw): 앞(+Z) = front, 오른쪽(+X) = (front.y, -front.x).
            var right = new Vector2(front.y, -front.x);
            // 바닥 높이: 모델 밑 타원 안 지면의 평균(가장 낮은 곳에 맞추면 둘레가 모델 위로 솟고, 높은 곳에 맞추면 떠 보임).
            float sum = 0f;
            int count = 0;
            for (float u = -A; u <= A; u += 2.5f)
                for (float w = -PlateauHalfWidth; w <= PlateauHalfWidth; w += 2.5f)
                {
                    if ((u / A) * (u / A) + (w / PlateauHalfWidth) * (w / PlateauHalfWidth) > 1f) continue;
                    var q = p + right * u + front * w;
                    sum += f.SampleHeight(q.x, q.y);
                    count++;
                }
            float y0 = count > 0 ? sum / count : f.SampleHeight(p.x, p.y);
            Stamp(f, p.x, p.y, A + Blend + 4f, (x, z, h) =>
            {
                var v = new Vector2(x - p.x, z - p.y);
                float u = Vector2.Dot(v, right), w = Vector2.Dot(v, front);
                // 타원 거리(1 = 모델 둘레). 둘레 밖 Blend m에 걸쳐 원래 지면과 섞습니다.
                float e = (float)Math.Sqrt((u / A) * (u / A) + (w / PlateauHalfWidth) * (w / PlateauHalfWidth));
                float outside = Math.Max(0f, e - 1.03f) * PlateauHalfWidth;
                float m = 1f - IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate(outside / Blend));
                return h + (y0 - h) * m;
            });
            AddAt(map, IslandLandmarkKind.Plateau, IslandLandmarkKind.Plateau, new Vector3(p.x, y0, p.y), yawDeg, A, PlateauLowerTop - PlateauSink);
            var can = p + right * PlateauCanX + front * PlateauCanZ;
            AddAt(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.Plateau, new Vector3(can.x, y0 - PlateauSink + PlateauLowerTop, can.y), 0f, 0.5f, 0f);
            sites.Add(new Vector3(p.x, A + 35f, p.y));

            // 사다리 자리: 사다리 쪽 벽 밑. 발은 높이에 맞춰 벽에서 떨어뜨립니다(사다리 기울기와 같은 비율 0.27).
            float rise = PlateauLowerTop - PlateauSink - 0.2f;
            float footZ = PlateauWallFootZ + Math.Max(0.3f, rise * 0.27f);
            var foot = p + right * PlateauLadderX + front * footZ;
            AddAt(map, IslandLandmarkKind.Ladder, IslandLandmarkKind.Plateau, new Vector3(foot.x, y0, foot.y), yawDeg, footZ - PlateauLadderEdgeZ, rise);
        }

        // ---------------- 미량 연료통 (L01-03, L02) ----------------

        /// <summary>
        /// 해안과 걸어서 건널 수 있는 작은 섬에 서로 떨어뜨려 TraceCans개. 작은 섬은 헤엄치지 않고 닿는 곳만, 많아야 MaxIslandTraceCans개.
        /// 나무·바위를 뿌린 뒤라 그것들과 겹치지 않는 자리만 씁니다.
        /// </summary>
        private static void PlaceTraceFuel(IslandMap map, DeterministicRandom rng)
        {
            var f = map.Field;
            var camp = new Vector2(map.CampPosition.x, map.CampPosition.z);
            var land = new IslandWalkDistance(f, camp, IslandWalkDistance.LandOnly);
            var wade = new IslandWalkDistance(f, camp, IslandWalkDistance.Wading);
            var taken = new PlacementGrid(map, 8f);
            var chosen = new List<Vector2>();

            foreach (var kv in SmallIslandCenters(f))
            {
                if (chosen.Count >= MaxIslandTraceCans) break;
                int i = kv.Value;
                if (f.Heights[i] < 0.4f) continue;
                var w = f.CellToWorld(i % f.Resolution, i / f.Resolution);
                var p = new Vector2(w.x, w.z);
                if (wade.At(p) > FarMax || taken.Near(p, 2.5f) || TooClose(chosen, p, TraceApart)) continue;
                chosen.Add(p);
            }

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
                    float d = land.At(p);
                    if (d < 350f || d > FarMax) continue;
                    if (NearLandmark(map, p, 35f) || taken.Near(p, 2.5f)) continue;
                    coast.Add(p);
                }
            // 이미 고른 통·시작 위치에서 가장 먼 해안부터 골라 섬 둘레에 흩어지게 합니다.
            while (chosen.Count < TraceCans && coast.Count > 0)
            {
                int best = -1;
                float bestGap = float.MinValue;
                for (int c = 0; c < coast.Count; c++)
                {
                    float gap = Vector2.Distance(coast[c], camp);
                    foreach (var o in chosen) gap = Math.Min(gap, Vector2.Distance(coast[c], o));
                    gap *= 0.9f + 0.1f * Hash01(map.Seed ^ 0x5A5AUL, c);
                    if (gap > bestGap)
                    {
                        bestGap = gap;
                        best = c;
                    }
                }
                chosen.Add(coast[best]);
                coast.RemoveAt(best);
            }
            foreach (var p in chosen)
                Add(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.FuelCan, p, 0f, 0.5f, 0f, small: true);
            if (chosen.Count < TraceCans) map.LandmarkErrors.Add($"미량 연료통: {chosen.Count}개 < {TraceCans}개");
        }

        private static bool TooClose(List<Vector2> points, Vector2 p, float apart)
        {
            foreach (var o in points)
                if ((o - p).sqrMagnitude < apart * apart) return true;
            return false;
        }

        private static bool NearLandmark(IslandMap map, Vector2 p, float range)
        {
            foreach (var l in map.Landmarks)
            {
                if (l.Kind == IslandLandmarkKind.ClueCargo) continue;
                float r = range + (l.Kind == IslandLandmarkKind.BoarHabitat || l.Kind == IslandLandmarkKind.WolfHabitat ? l.Radius : 0f);
                float dx = l.Position.x - p.x, dz = l.Position.z - p.y;
                if (dx * dx + dz * dz < r * r) return true;
            }
            return false;
        }

        /// <summary>뿌린 나무·바위 위치를 칸별로 모아 둔 것. 미량 연료통이 그 속에 묻히지 않게 씁니다.</summary>
        private sealed class PlacementGrid
        {
            private readonly Dictionary<long, List<Vector2>> _cells = new Dictionary<long, List<Vector2>>();
            private readonly float _size;

            public PlacementGrid(IslandMap map, float size)
            {
                _size = size;
                foreach (var o in map.Objects) Put(new Vector2(o.Position.x, o.Position.z));
                foreach (var o in map.TerrainTrees) Put(new Vector2(o.Position.x, o.Position.z));
            }

            private long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

            private void Put(Vector2 p)
            {
                long k = Key((int)Math.Floor(p.x / _size), (int)Math.Floor(p.y / _size));
                if (!_cells.TryGetValue(k, out var list)) _cells[k] = list = new List<Vector2>();
                list.Add(p);
            }

            public bool Near(Vector2 p, float range)
            {
                int cx = (int)Math.Floor(p.x / _size), cz = (int)Math.Floor(p.y / _size);
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (_cells.TryGetValue(Key(cx + dx, cz + dz), out var list))
                            foreach (var q in list)
                                if ((q - p).sqrMagnitude < range * range) return true;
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

        // ---------------- 화물 잔해 (L01-17, L02 5장) ----------------

        /// <summary>
        /// 시작 구역에서 각 연료통까지 걸어가는 길을 찾고, 연료통 쪽 끝에서부터 길을 따라 잔해를 놓습니다.
        /// 어려운 연료통(서식지·절벽 고원)은 통 둘레에도 잔해를 두고, 미량 연료통은 통 옆에 하나만 둡니다.
        /// </summary>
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
                    float a = rng.Range(0f, 6.2832f);
                    var c = target + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * rng.Range(3f, 5f);
                    if (f.SampleHeight(c.x, c.y) > 0.2f) AddClue(map, c, target);
                    continue;
                }
                bool hard = fuel.Site == IslandLandmarkKind.BoarHabitat || fuel.Site == IslandLandmarkKind.WolfHabitat || fuel.Site == IslandLandmarkKind.Plateau;
                if (hard)
                {
                    for (int k = 0; k < 2; k++)
                    {
                        float a = rng.Range(0f, 6.2832f);
                        var c = target + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * rng.Range(6f, 14f);
                        if (f.SampleHeight(c.x, c.y) > 0.2f && f.SampleSlope(c.x, c.y) < 35f) AddClue(map, c, target);
                    }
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

        /// <summary>걸어서 닿아야 하는 지점. 절벽 고원 위 연료통은 사다리 자리(절벽 밑)입니다.</summary>
        public static Vector2 WalkTarget(IslandMap map, in IslandLandmark fuel)
        {
            if (fuel.Site == IslandLandmarkKind.Plateau)
                foreach (var l in map.Landmarks)
                    if (l.Kind == IslandLandmarkKind.Ladder && l.Site == IslandLandmarkKind.Plateau) return new Vector2(l.Position.x, l.Position.z);
            return new Vector2(fuel.Position.x, fuel.Position.z);
        }

        private static void AddClue(IslandMap map, Vector2 at, Vector2 toward)
        {
            var d = toward - at;
            float yaw = d.sqrMagnitude > 1e-4f ? (float)(Math.Atan2(d.x, d.y) * (180.0 / Math.PI)) : 0f;
            Add(map, IslandLandmarkKind.ClueCargo, IslandLandmarkKind.ClueCargo, at, yaw, 1f, 0f);
        }

        // ---------------- 자리 찾기·지형 다듬기 ----------------

        /// <summary>
        /// 섬 전체를 step 간격으로 훑어 조건에 맞는 자리 중 하나를 시드로 고릅니다.
        /// 거리는 walk가 있으면 시작 위치에서 걷는 길의 길이, 없으면 캠프에서 직선 거리입니다.
        /// score가 있으면 점수 상위 1/5 안에서 고릅니다(예: 고원은 높은 땅).
        /// </summary>
        private static bool FindSite(IslandMap map, DeterministicRandom rng, List<Vector3> sites, IslandWalkDistance walk, float min, float max, float step, float clearance,
            Func<float, float, bool> ok, out Vector2 pick, Func<Vector2, bool> extra = null, Func<Vector2, float> score = null)
        {
            var f = map.Field;
            var camp = new Vector2(map.CampPosition.x, map.CampPosition.z);
            var found = new List<Vector2>();
            int cells = (int)Math.Ceiling(f.Size / step);
            for (int j = 0; j < cells; j++)
                for (int i = 0; i < cells; i++)
                {
                    var p = new Vector2(f.Origin + (i + 0.5f) * step, f.Origin + (j + 0.5f) * step);
                    if (!f.Contains(p.x, p.y)) continue;
                    float d = walk != null ? walk.At(p) : Vector2.Distance(p, camp);
                    if (d < min || d > max) continue;
                    if (!Clear(sites, p, clearance)) continue;
                    if (extra != null && !extra(p)) continue;
                    if (ok(p.x, p.y)) found.Add(p);
                }
            pick = default;
            // 칸 순서는 시드와 무관하게 같고 고르는 난수만 시드에서 나오므로 결정적입니다.
            int index = rng.Range(0, Math.Max(1, found.Count));
            if (found.Count == 0) return false;
            if (score != null)
            {
                found.Sort((a, b) => score(b).CompareTo(score(a)));
                int top = Math.Max(1, found.Count / 5);
                pick = found[index % top];
                return true;
            }
            pick = found[Math.Min(index, found.Count - 1)];
            return true;
        }

        private static bool Clear(List<Vector3> sites, Vector2 p, float clearance)
        {
            foreach (var s in sites)
            {
                float need = Math.Max(s.y, clearance);
                if ((new Vector2(s.x, s.z) - p).sqrMagnitude < need * need) return false;
            }
            return true;
        }

        /// <summary>시작 위치에서 본 방향이 다른 구조물들과 degrees 넘게 벌어져 있는지(중거리 구조물을 한쪽에 몰지 않게).</summary>
        private static bool Apart(IslandMap map, List<Vector2> others, Vector2 p, float degrees)
        {
            var camp = new Vector2(map.CampPosition.x, map.CampPosition.z);
            float a = Bearing(p - camp);
            foreach (var o in others)
            {
                float diff = Math.Abs(Mathf.DeltaAngle(a, Bearing(o - camp)));
                if (diff < degrees) return false;
            }
            return true;
        }

        private static float Bearing(Vector2 v) => (float)(Math.Atan2(v.x, v.y) * (180.0 / Math.PI));

        /// <summary>
        /// 노이즈로 흔든 타원 반지름. 각도마다 반지름이 ±wobble만큼 바뀌고 turn 방향으로 stretch배 늘어납니다.
        /// distance는 (dx, dz)까지의 거리입니다.
        /// </summary>
        internal static float ShapeRadius(ulong seed, float dx, float dz, float radius, float wobble, float stretch, float turn, out float distance)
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
