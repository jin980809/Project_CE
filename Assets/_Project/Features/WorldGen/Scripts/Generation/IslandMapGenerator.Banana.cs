using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    // 바나나 나무(GDD 6-4): 숲에 흩지 않고 민물 물가에만 몇 그루씩 무리 지어 난다.
    public static partial class IslandMapGenerator
    {
        public const int BananaClusterMin = 3, BananaClusterMax = 6;
        /// <summary>무리가 나는 물가에서의 거리(m): 연못·강의 샘 둘레 / 바위틈 샘 둘레.</summary>
        public const float BananaPondNear = 10f, BananaPondFar = 30f, BananaSpringNear = 10f, BananaSpringFar = 20f;

        private static void PlantBananas(IslandMap map, IslandClearZones zones, Occupancy occupancy, ref int nextId)
        {
            int rule = Array.IndexOf(map.Rules.Species, IslandTreeSpecies.Banana);
            if (rule < 0) return;
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("bananas")));
            int id = nextId;
            foreach (var l in map.Landmarks)
            {
                var at = new Vector2(l.Position.x, l.Position.z);
                if (l.Kind == IslandLandmarkKind.BananaSpring) Cluster(at, BananaSpringNear, BananaSpringFar, true, "바위틈 샘");
                // 늑대 활동 범위 안에는 나무가 없다.
                else if (l.Kind == IslandLandmarkKind.Pond && l.Site != IslandLandmarkKind.WolfHabitat)
                    Cluster(at, l.Radius + BananaPondNear, l.Radius + BananaPondFar, l.Site == IslandLandmarkKind.BaseSite, "시작 연못");
            }
            if (map.River != null) Cluster(map.River.Points[0].At, BananaPondNear, BananaPondFar, false, null);
            nextId = id;

            // 물가에서 고른 한쪽에 모여 자란다. 자리가 좁으면 다른 쪽을 찾는다.
            void Cluster(Vector2 water, float near, float far, bool needed, string name)
            {
                const float Spread = 6.5f;
                var found = new List<(Vector2 At, float Scale)>();
                for (int tries = 0; tries < 60 && found.Count < BananaClusterMin; tries++)
                {
                    float a = rng.Range(0f, 6.2832f), r = rng.Range(near + 2f, far - 2f);
                    var middle = water + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * r;
                    found.Clear();
                    int want = rng.Range(BananaClusterMin + 1, BananaClusterMax + 1);
                    for (int k = 0; k < 40 && found.Count < want; k++)
                    {
                        float b = rng.Range(0f, 6.2832f), d = Spread * (float)Math.Sqrt(rng.NextFloat()), scale = rng.Range(0.85f, 1.15f);
                        var p = middle + new Vector2((float)Math.Cos(b), (float)Math.Sin(b)) * d;
                        float gap = Vector2.Distance(p, water);
                        if (gap < near || gap > far || !Open(p)) continue;
                        bool apart = true;
                        foreach (var q in found) apart &= (q.At - p).sqrMagnitude > 2.4f * 2.4f;
                        if (apart) found.Add((p, scale));
                    }
                }
                if (found.Count < BananaClusterMin)
                {
                    if (needed) map.LandmarkErrors.Add($"바나나 나무: {name} 둘레에 심을 자리가 없음");
                    return;
                }
                foreach (var (p, scale) in found)
                {
                    occupancy.Claim(p.x, p.y, 1.2f);
                    map.Objects.Add(new IslandPlacement
                    {
                        Id = id++, Rule = rule, Scale = scale, Rotation = Quaternion.Euler(0f, rng.Range(0f, 360f), 0f),
                        Position = new Vector3(p.x, map.Field.SampleHeight(p.x, p.y) - map.Rules.Scatter[rule].Sink * scale, p.y),
                    });
                }
            }

            bool Open(Vector2 p)
            {
                var f = map.Field;
                if (!f.Contains(p.x, p.y) || f.SampleCoast(p.x, p.y) < 8f || f.SampleHeight(p.x, p.y) < 0.9f || f.SampleSlope(p.x, p.y) > 24f) return false;
                float cdx = p.x - map.CampPosition.x, cdz = p.y - map.CampPosition.z, camp = map.Params.CampClearRadius + 1f;
                return cdx * cdx + cdz * cdz > camp * camp && !occupancy.Taken(p.x, p.y, 1.2f) && zones.Allow(IslandScatterKind.Tree, p.x, p.y, 1.2f);
            }
        }
    }
}
