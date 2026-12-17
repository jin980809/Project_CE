using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    // 연못(마실 수 있는 수원)과 진흙탕.
    public static partial class IslandLandmarks
    {
        /// <summary>연못 반지름(m). 물가를 흔들어도 지름이 24~30m 안에 들어옵니다(L01 5장).</summary>
        public const float PondRadius = 13.5f;
        /// <summary>물가에서 걸어 들어갈 수 있는 얕은 물의 폭과 그 끝의 깊이, 가운데 깊이(m).</summary>
        public const float PondShallow = 4f, PondShallowDepth = 1f, PondDepth = 2.9f;
        private const float BankWidth = 10f;
        /// <summary>연못 물가와 바다 사이에 두는 땅(m). 가까우면 둑 하나를 두고 바다와 맞붙어 보인다(12/16).</summary>
        public const float PondSeaGap = 25f;
        // 바닥이 해수면보다 위에 있어야 바닷물로 잡히지 않는다. 낮은 땅은 둑까지 이 높이로 올린다.
        private const float PondMinGround = PondDepth + 0.6f;

        private static bool PondOk(IslandHeightField f, Vector2 p, float maxRelief)
        {
            if (f.SampleRegion(p.x, p.y) != 1 || f.SampleCoast(p.x, p.y) < PondRadius * 1.1f + PondSeaGap) return false;
            float y = f.SampleHeight(p.x, p.y);
            if (y < 1.8f || y > 45f) return false;
            return Relief(f, p.x, p.y, PondRadius + 3f, out float low) < maxRelief && low > 1.2f;
        }

        /// <summary>center에서 min~max m(직선) 떨어진 연못 자리를 시드로 고릅니다. 고른 땅이 없으면 조금 기운 땅까지 봅니다.</summary>
        private static bool FindPond(IslandMap map, DeterministicRandom rng, List<Site> sites, Vector2 center, float min, float max, out Vector2 pick)
        {
            foreach (float relief in new[] { 3f, 6f, 10f })
            {
                var found = new List<Vector2>();
                for (float dz = -max; dz <= max; dz += 3f)
                    for (float dx = -max; dx <= max; dx += 3f)
                    {
                        float d = (float)Math.Sqrt(dx * dx + dz * dz);
                        if (d < min || d > max) continue;
                        var p = center + new Vector2(dx, dz);
                        if (map.Field.Contains(p.x, p.y) && PondOk(map.Field, p, relief) && Clear(sites, p, PondRadius + 1f, 1f)) found.Add(p);
                    }
                if (found.Count == 0) continue;
                pick = found[rng.Range(0, found.Count)];
                return true;
            }
            pick = default;
            return false;
        }

        /// <summary>p에 연못을 파고 수원으로 적습니다. site는 연못이 속한 곳(시작 구역, 큰 나무, 늑대 서식지, 그 밖 = Pond).</summary>
        private static void StampPond(IslandMap map, DeterministicRandom rng, List<Site> sites, Vector2 p, IslandLandmarkKind site)
        {
            var f = map.Field;
            var pond = new IslandPondShape
            {
                Center = p, Seed = SeedHash.Combine(map.Seed, SeedHash.Id("pond"), (ulong)map.Landmarks.Count),
                Stretch = rng.Range(0.97f, 1.03f), Turn = rng.Range(0f, 3.1416f), Radius = PondRadius, Wobble = 0.1f,
            };
            float ground = Math.Max(LowestShore(f, pond), PondMinGround);
            float surface = ground - 0.2f;
            map.Ponds.Add(pond);
            Stamp(f, p.x, p.y, PondRadius * 1.2f + BankWidth, (x, z, h) =>
            {
                float r = ShapeRadius(pond, x - p.x, z - p.y, out float d);
                if (d >= r + BankWidth) return h;
                if (d >= r) return ground + (h - ground) * IslandShapeBuilder.Smooth((d - r) / BankWidth);
                float inside = r - d;
                // 물가 4m는 허리까지, 그 안쪽은 헤엄치는 깊이로 떨어진다.
                float depth = inside < PondShallow
                    ? 0.1f + (PondShallowDepth - 0.1f) * (inside / PondShallow)
                    : PondShallowDepth + (PondDepth - PondShallowDepth) * IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((inside - PondShallow) / 4.5f));
                float silt = 0.06f * ValueNoise.Fbm(pond.Seed, x * 0.55f, z * 0.55f, 2) * Math.Min(1f, inside);
                return surface - depth + silt;
            });
            AddAt(map, IslandLandmarkKind.Pond, site, new Vector3(p.x, surface, p.y), 0f, PondRadius * 1.1f, 0f);
            sites.Add(new Site { Center = p, Radius = PondRadius + 5f });
        }

        // 분지 비탈에 걸쳐도 물가가 턱지지 않는 폭(m).
        private const float MudBank = 11f;

        /// <summary>멧돼지가 뒹구는 얕은 진흙탕. 분지 바닥을 얕게 파기만 합니다.</summary>
        private static void StampMud(IslandMap map, DeterministicRandom rng, Vector2 p)
        {
            var f = map.Field;
            var mud = new IslandPondShape
            {
                Center = p, Seed = SeedHash.Combine(map.Seed, SeedHash.Id("mud")),
                Stretch = rng.Range(1.1f, 1.25f), Turn = rng.Range(0f, 3.1416f), Radius = 6.5f, Wobble = 0.3f, Mud = true,
            };
            float ground = LowestShore(f, mud), surface = ground - 0.1f;
            map.Ponds.Add(mud);
            Stamp(f, p.x, p.y, 24f, (x, z, h) =>
            {
                float r = ShapeRadius(mud, x - p.x, z - p.y, out float d);
                if (d >= r + MudBank) return h;
                if (d >= r) return ground + (h - ground) * IslandShapeBuilder.Smooth((d - r) / MudBank);
                // 물가에서 턱 없이 내려가야 진흙 가장자리가 지형 칸을 따라 들쭉날쭉하지 않다.
                return ground - 0.4f * IslandShapeBuilder.Saturate((r - d) / 4f);
            });
            AddAt(map, IslandLandmarkKind.MudWallow, IslandLandmarkKind.BoarHabitat, new Vector3(p.x, surface, p.y), 0f, 8.5f, 0f);
        }

        private static float LowestShore(IslandHeightField f, in IslandPondShape pond)
        {
            float low = float.MaxValue;
            for (int i = 0; i < 64; i++)
            {
                var dir = Polar(i * 6.2832f / 64f, 1f);
                float r = ShapeRadius(pond, dir.x, dir.y, out _) + f.Cell;
                low = Math.Min(low, f.SampleHeight(pond.Center.x + dir.x * r, pond.Center.y + dir.y * r));
            }
            return low;
        }

        /// <summary>구조물 사이 빈 곳의 수원. 이미 놓은 것들에서 가장 먼 자리부터 골라 섬 전체에 흩어지게 합니다(L02 5장).</summary>
        private static void PlaceGapPonds(IslandMap map, List<Site> sites, IslandWalkDistance walk, DeterministicRandom rng)
        {
            var f = map.Field;
            const float Step = 12f;
            int want = OuterPonds;
            foreach (var l in map.Landmarks)
                if (l.Kind == IslandLandmarkKind.Pond && l.Site != IslandLandmarkKind.BaseSite) want--;
            var candidates = new List<Vector2>();
            int cells = (int)Math.Ceiling(f.Size / Step);
            for (int j = 0; j < cells; j++)
                for (int i = 0; i < cells; i++)
                {
                    var p = new Vector2(f.Origin + (i + 0.5f) * Step, f.Origin + (j + 0.5f) * Step);
                    if (!f.Contains(p.x, p.y)) continue;
                    float d = walk.At(p);
                    if (d < 250f || d > FarMax) continue;
                    if (PondOk(f, p, 5f)) candidates.Add(p);
                }
            for (; want > 0; want--)
            {
                int best = -1;
                float bestScore = float.MinValue;
                for (int c = 0; c < candidates.Count; c++)
                {
                    if (!Clear(sites, candidates[c], PondRadius + 5f, 10f)) continue;
                    float near = float.MaxValue;
                    foreach (var s in sites) near = Math.Min(near, Vector2.Distance(s.Center, candidates[c]) - s.Radius);
                    // 같은 시드면 같은 결과가 나오도록 칸마다 정해진 흔들림만 섞는다.
                    float score = near * (0.8f + 0.2f * Hash01(map.Seed, c));
                    if (score <= bestScore) continue;
                    bestScore = score;
                    best = c;
                }
                if (best < 0) break;
                StampPond(map, rng, sites, candidates[best], IslandLandmarkKind.Pond);
            }
            if (want > 0) map.LandmarkErrors.Add($"수원: 빈 곳 연못 {want}곳이 모자람");
        }

        private static float Hash01(ulong seed, int i) => (SeedHash.Combine(seed, SeedHash.Id("gap-pond"), (ulong)i) % 10000UL) / 10000f;
    }
}
