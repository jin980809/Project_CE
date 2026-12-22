using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    // 줍는 돌 더 놓기(12-22 사용자): 강가와 연못가에 모아 두고, 섬 전체에도 조금 더 흩뿌린다.
    public static partial class IslandMapGenerator
    {
        // 강가: 강을 따라 이만큼(m)마다 양쪽에 이 확률로 하나.
        private const float RiverRockStep = 14f, RiverRockChance = .75f;
        // 물가에서 떨어진 거리(m). 물에 잠기지 않으면서 물가에 있는 것으로 보이는 폭.
        private const float ShoreRockMin = .5f, ShoreRockMax = 3f;
        // 연못마다 놓는 수.
        private const int PondRockMin = 3, PondRockMax = 5;
        // 섬 전체: 원래 규칙과 같은 간격의 칸마다 이 확률로 하나 더.
        private const float ExtraRockChance = .16f;
        private const float ShoreRockSlope = 30f;
        // 한 자리가 막혔을 때 근처에서 다시 찾아보는 횟수.
        private const int ShoreRockTries = 5;

        /// <summary>
        /// 원래 배치(map.Objects)에 더할 줍는 돌 자리. rule은 줍는 돌의 배치 규칙 번호입니다.
        /// 생성 결과에 넣으면 체크섬·GenVersion이 바뀌어 저장된 월드를 열 수 없으므로, 섬을 세운 뒤에 따로 부릅니다.
        /// 섬 데이터와 시드만 읽어 모든 PC에서 같고, 번호는 원래 물건 뒤에 이어 붙어 겹치지 않습니다.
        /// 이미 놓인 물건을 피하므로, PC마다 같도록 항상 같은 시점(바위를 솎아 낸 뒤)에 부릅니다.
        /// </summary>
        public static List<IslandPlacement> ExtraFieldRocks(IslandMap map, int rule)
        {
            var rocks = new List<IslandPlacement>();
            var f = map.Field;
            var r = map.Rules.Scatter[rule];
            var zones = new IslandClearZones(map);
            var occupancy = new Occupancy(f.Size);
            int nextId = 0;
            foreach (var list in new[] { map.Objects, map.TerrainTrees })
                foreach (var o in list)
                {
                    nextId = Math.Max(nextId, o.Id + 1);
                    // 돌산 조각은 규칙에 반지름이 없다. 물가 바위(같은 규칙)를 놓을 때 쓴 값으로 본다.
                    float radius = map.Rules.Scatter[o.Rule].Radius;
                    occupancy.Claim(o.Position.x, o.Position.z, (radius > 0f ? radius : 1.2f) * o.Scale);
                }
            foreach (var o in map.Formations) occupancy.Claim(o.Center.x, o.Center.z, o.Radius);
            foreach (var o in map.Props) occupancy.Claim(o.Position.x, o.Position.z, o.Kind == IslandPropKind.FallenTree ? 5f * o.Scale : 1f);
            foreach (var l in map.Landmarks)
            {
                // 연못은 물가에 놓아야 하므로 물가 돌을 다 놓은 뒤에 막는다.
                float clear = l.Kind == IslandLandmarkKind.Pond ? 0f : LandmarkClearRadius(l);
                if (clear > 0f) occupancy.Claim(l.Position.x, l.Position.z, clear);
            }

            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("extra-field-rocks")));
            AlongRiver();
            AroundPonds();

            foreach (var l in map.Landmarks)
                if (l.Kind == IslandLandmarkKind.Pond) occupancy.Claim(l.Position.x, l.Position.z, LandmarkClearRadius(l));
            if (map.River != null)
                foreach (var p in map.River.Points) occupancy.Claim(p.At.x, p.At.y, p.HalfWidth + 1.4f);
            OverIsland();
            return rocks;

            void AlongRiver()
            {
                if (map.River == null) return;
                var points = map.River.Points;
                float walked = 0f, next = RiverRockStep * .5f;
                for (int i = IslandLandmarks.SpringPoints; i < points.Count - 1; i++)
                {
                    walked += Vector2.Distance(points[i - 1].At, points[i].At);
                    if (walked < next) continue;
                    next += RiverRockStep;
                    var flow = (points[i + 1].At - points[i - 1].At).normalized;
                    var across = new Vector2(-flow.y, flow.x);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        if (rng.NextFloat() >= RiverRockChance) continue;
                        for (int t = 0; t < ShoreRockTries; t++)
                        {
                            // 물가가 들쭉날쭉해서 넉넉히 뽑고, 실제 물 가장자리와의 거리로 다시 거른다.
                            float along = rng.Range(-.4f, .4f) * RiverRockStep, away = rng.Range(0f, ShoreRockMax + 1f);
                            var at = points[i].At + flow * along + across * (side * (points[i].HalfWidth + away));
                            if (OnShore(at.x, at.y) && TryPut(at.x, at.y, ShoreRockSlope, 1f)) break;
                        }
                    }
                }
            }

            void AroundPonds()
            {
                foreach (var pond in map.Ponds)
                {
                    if (pond.Mud) continue;
                    int count = rng.Range(PondRockMin, PondRockMax + 1);
                    float start = rng.Range(0f, 6.2832f);
                    for (int k = 0; k < count; k++)
                        for (int t = 0; t < ShoreRockTries; t++)
                        {
                            // 한쪽에 몰리지 않게 둘레를 나눠 놓는다.
                            float a = start + (k + rng.Range(-.35f, .35f)) * 6.2832f / count;
                            float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
                            float d = IslandLandmarks.ShapeRadius(pond, c, s, out _) + rng.Range(ShoreRockMin, ShoreRockMax);
                            if (TryPut(pond.Center.x + c * d, pond.Center.y + s * d, ShoreRockSlope, 1f)) break;
                        }
                }
            }

            void OverIsland()
            {
                float spacing = r.Spacing / (float)Math.Sqrt(Math.Max(.05f, map.Params.ObjectDensity)), half = f.Size * .5f;
                int cells = (int)Math.Ceiling(f.Size / spacing);
                for (int gz = 0; gz < cells; gz++)
                    for (int gx = 0; gx < cells; gx++)
                    {
                        float x = -half + (gx + rng.NextFloat()) * spacing, z = -half + (gz + rng.NextFloat()) * spacing;
                        if (rng.NextFloat() < ExtraRockChance) TryPut(x, z, r.MaxSlope, r.MinCoast);
                    }
            }

            bool OnShore(float x, float z) =>
                map.River.Near(x, z, ShoreRockMax, out float surface, out float edge) && edge >= ShoreRockMin && f.SampleHeight(x, z) > surface;

            bool TryPut(float x, float z, float maxSlope, float minCoast)
            {
                float yaw = rng.Range(0f, 360f), scale = rng.Range(r.MinScale, r.MaxScale), radius = r.Radius * Math.Max(.5f, scale);
                if (!f.Contains(x, z)) return false;
                float coast = f.SampleCoast(x, z), y = f.SampleHeight(x, z);
                if (coast < minCoast || coast > r.MaxCoast || y < r.MinHeight || y > r.MaxHeight || f.SampleSlope(x, z) > maxSlope) return false;
                float cdx = x - map.CampPosition.x, cdz = z - map.CampPosition.z, camp = map.Params.CampClearRadius + radius;
                if (cdx * cdx + cdz * cdz < camp * camp) return false;
                if (!zones.Allow(IslandScatterKind.Rock, x, z, radius) || !occupancy.TryClaim(x, z, radius)) return false;
                var up = Vector3.Slerp(Vector3.up, f.SampleNormal(x, z), r.AlignToNormal);
                rocks.Add(new IslandPlacement
                {
                    Id = nextId++, Rule = rule, Position = new Vector3(x, y - r.Sink * scale, z),
                    Rotation = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, yaw, 0f), Scale = scale,
                });
                return true;
            }
        }
    }
}
