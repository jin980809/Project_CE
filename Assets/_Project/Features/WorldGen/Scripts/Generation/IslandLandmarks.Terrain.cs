using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    // 정해진 자리의 지형을 다듬고 구조물을 적는다.
    public static partial class IslandLandmarks
    {
        /// <summary>멧돼지 서식지 중심부가 가장자리보다 낮은 깊이(m, L01 5-1: 2~4m).</summary>
        public const float BoarBasin = 3f;
        private const float MoundHeight = 4f, MoundRadius = 22f, MoundDistance = 124f;

        private static void ShapeSites(IslandMap map, DeterministicRandom rng, List<Site> sites, Plan plan)
        {
            // 이미 다듬은 자리: 다음 자리의 넓은 경사면이 다시 밀어 올리지 않게 지킨다.
            var keep = new List<Site>();
            foreach (var s in sites) keep.Add(new Site { Center = s.Center, Radius = s.Radius + 6f });
            if (plan.Wolf != null) sites.Add(new Site { Center = plan.Wolf.Value, Radius = WolfRoom });
            if (plan.Boar != null) sites.Add(new Site { Center = plan.Boar.Value, Radius = BoarRoom });
            if (plan.Cave != null) sites.Add(new Site { Center = plan.Cave.Value, Radius = CaveRoom });
            if (plan.Tree != null) sites.Add(new Site { Center = plan.Tree.Value, Radius = TreeRoom });
            if (plan.Plateau != null) sites.Add(new Site { Center = plan.Plateau.Value, Radius = PlateauRoom });

            if (plan.Wolf != null) ShapeWolf(map, plan.Wolf.Value, keep);
            // 바위 둘레 15m는 평지로 남긴다.
            if (plan.Boar != null) Level(map, plan.Boar.Value, HabitatRadius + 2f, keep, 0.6f, RamRockClearing + 2f, BoarBasin);
            if (plan.Tree != null) Level(map, plan.Tree.Value, TreeClearing + 3f, keep, 0.25f, 6f, 0f);
            if (plan.Plateau != null) Level(map, plan.Plateau.Value, PlateauHalfLength + 3f, keep, 0f, 0f, 0f);
            if (plan.Cave != null) ShapeCave(map, plan.Cave.Value, keep);

            if (plan.Tree != null)
            {
                var p = plan.Tree.Value;
                Add(map, IslandLandmarkKind.BigTree, IslandLandmarkKind.BigTree, p, rng.Range(0f, 360f), 3f, TreeHeight);
                Add(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.BigTree, p, 0f, 0.5f, 0f);
                // 베는 동안 마실 물: 빈터에서 50m 안.
                if (FindPond(map, rng, sites, p, TreeClearing + 18f, TreeClearing + 46f, out var pond)) StampPond(map, rng, sites, pond, IslandLandmarkKind.BigTree);
                else map.LandmarkErrors.Add("큰 나무: 빈터 50m 안에 연못 자리가 없음");
            }
            if (plan.Boar != null) PlaceBoar(map, rng, plan.Boar.Value);
            if (plan.Wolf != null) PlaceWolf(map, rng, sites, plan.Wolf.Value);
            if (plan.Plateau != null)
            {
                var p = plan.Plateau.Value;
                float y = map.Field.SampleHeight(p.x, p.y);
                AddAt(map, IslandLandmarkKind.Plateau, IslandLandmarkKind.Plateau, new Vector3(p.x, y, p.y), Bearing(Toward(p, Camp(map))), PlateauHalfLength, PlateauTop - PlateauSink);
                AddAt(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.Plateau, new Vector3(p.x, y + PlateauTop - PlateauSink, p.y), 0f, 0.5f, 0f);
            }
        }

        // ---------------- 늑대 서식지 (L01 5-2) ----------------

        /// <summary>밤 활동 범위(150m)까지 평평하게 펴고, 가장자리에 걸어 오르는 둔덕 두 곳을 서로 다른 방향으로 올립니다.</summary>
        private static void ShapeWolf(IslandMap map, Vector2 p, List<Site> keep)
        {
            Level(map, p, WolfNightRadius + 2f, keep, 0.4f, WolfDenEntrance + 4f, 0f);
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("wolf-mounds")));
            float first = rng.Range(0f, 360f), second = first + rng.Range(110f, 250f);
            for (int i = 0; i < 2; i++)
            {
                var c = p + Turn(new Vector2(0f, 1f), i == 0 ? first : second) * MoundDistance;
                var shape = new IslandPondShape
                {
                    Seed = SeedHash.Combine(map.Seed, SeedHash.Id("mound"), (ulong)i), Stretch = 1.1f, Turn = first, Radius = MoundRadius, Wobble = 0.2f,
                };
                Stamp(map.Field, c.x, c.y, MoundRadius * 1.5f, (x, z, h) =>
                {
                    float r = ShapeRadius(shape, x - c.x, z - c.y, out float d);
                    return h + MoundHeight * (1f - IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((d - 3f) / (r - 3f))));
                });
            }
        }

        private static void PlaceWolf(IslandMap map, DeterministicRandom rng, List<Site> sites, Vector2 p)
        {
            float y = map.Field.SampleHeight(p.x, p.y);
            var at = new Vector3(p.x, y, p.y);
            var front = Toward(p, Camp(map));
            AddAt(map, IslandLandmarkKind.WolfHabitat, IslandLandmarkKind.WolfHabitat, at, 0f, HabitatRadius, 0f);
            AddAt(map, IslandLandmarkKind.WolfDen, IslandLandmarkKind.WolfHabitat, at, Bearing(front), WolfDenRadius, 0f);
            // 통은 굴 안 가운데(모델 원점).
            AddAt(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.WolfHabitat, at, 0f, 0.5f, 0f);

            // 맑은 물: 굴 입구에서 30~40m, 중심부(50m) 안.
            var entrance = p + front * WolfDenEntrance;
            var spots = new List<Vector2>();
            for (int k = 0; k < 72; k++)
                for (float r = 38f; r <= 44f; r += 2f)
                {
                    var q = p + Polar(k * 0.0872665f, r);
                    float d = Vector2.Distance(q, entrance);
                    if (d >= 31f && d <= 39f) spots.Add(q);
                }
            if (spots.Count > 0) StampPond(map, rng, sites, spots[rng.Range(0, spots.Count)], IslandLandmarkKind.WolfHabitat);
            else map.LandmarkErrors.Add("늑대 서식지: 안에 연못 자리가 없음");
        }

        // ---------------- 멧돼지 서식지 (L01 5-1) ----------------

        private static void PlaceBoar(IslandMap map, DeterministicRandom rng, Vector2 p)
        {
            var at = new Vector3(p.x, map.Field.SampleHeight(p.x, p.y), p.y);
            float yaw = rng.Range(0f, 360f);
            AddAt(map, IslandLandmarkKind.BoarHabitat, IslandLandmarkKind.BoarHabitat, at, 0f, HabitatRadius, 0f);
            AddAt(map, IslandLandmarkKind.RamRock, IslandLandmarkKind.BoarHabitat, at, yaw, 3.5f, 0f);
            // 통은 바위 옆 가지 끝의 둥지 안. 정확한 자리는 모델에 맞춰 세울 때 정한다.
            AddAt(map, IslandLandmarkKind.FuelCan, IslandLandmarkKind.BoarHabitat, at, yaw, 0.5f, 0f);
            StampMud(map, rng, p + Polar(rng.Range(0f, 6.2832f), rng.Range(31f, 37f)));
        }

        // ---------------- 동굴 (고인돌 모델, L02 4장) ----------------

        /// <summary>모델 밑을 고르고 뒤쪽에 둔덕을 올린 뒤, 입구 앞까지 빗물이 파낸 마른 물길을 냅니다.</summary>
        private static void ShapeCave(IslandMap map, Vector2 p, List<Site> keep)
        {
            var f = map.Field;
            var front = Toward(p, Camp(map));
            float y0 = f.SampleHeight(p.x, p.y);
            var back = p - front * 8f;
            Stamp(f, p.x, p.y, 34f, (x, z, h) =>
            {
                var v = new Vector2(x - p.x, z - p.y);
                float pad = 1f - IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((v.magnitude - CavePad) / 14f));
                float md = Vector2.Distance(new Vector2(x, z), back);
                float mound = 3f * (1f - IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate(md / 10f)));
                float behind = IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((-Vector2.Dot(v, front) + 2f) / 5f));
                return h + ((y0 - h) * pad + mound * behind) * Free(keep, x, z);
            });
            AddAt(map, IslandLandmarkKind.Cave, IslandLandmarkKind.Cave, new Vector3(p.x, y0, p.y), Bearing(front), CavePad, 0f);
            CutDryChannel(map, p + front * 7f, front, keep);
        }

        private const float ChannelLength = 80f, ChannelWidth = 2.4f, ChannelDepth = 0.6f;

        private static void CutDryChannel(IslandMap map, Vector2 from, Vector2 direction, List<Site> keep)
        {
            var f = map.Field;
            ulong seed = SeedHash.Combine(map.Seed, SeedHash.Id("dry-channel"));
            var line = new List<Vector2>();
            var p = from;
            for (float d = 0f; d < ChannelLength; d += 1.5f)
            {
                if (f.SampleCoast(p.x, p.y) < 12f || Free(keep, p.x, p.y) < 0.5f) break;
                line.Add(p);
                map.GroundMarks.Add(new IslandGroundMark
                {
                    Center = p, Radius = ChannelWidth * (1f - 0.5f * d / ChannelLength),
                    Strength = 1f - 0.6f * d / ChannelLength, Kind = IslandGroundKind.DryChannel,
                });
                // 모델 앞을 벗어나면 구불구불 흐르게.
                float bend = Math.Min(1f, d / 15f) * 75f * ValueNoise.Fbm(seed, d / 22f, 0.5f, 2);
                p += Turn(direction, bend) * 1.5f;
            }
            if (line.Count == 0) return;
            var center = (line[0] + line[line.Count - 1]) * 0.5f;
            Stamp(f, center.x, center.y, ChannelLength * 0.6f + 8f, (x, z, h) =>
            {
                float near = float.MaxValue;
                int at = 0;
                for (int i = 0; i < line.Count; i++)
                {
                    float d = (line[i] - new Vector2(x, z)).sqrMagnitude;
                    if (d >= near) continue;
                    near = d;
                    at = i;
                }
                float t = IslandShapeBuilder.Saturate((float)Math.Sqrt(near) / (ChannelWidth + 1.2f));
                // 양 끝은 얕아지며 사라진다(입구 앞에 턱이 생기지 않게).
                float ends = Math.Min(1f, Math.Min(at, line.Count - 1 - at) / 8f);
                return h - ChannelDepth * ends * (1f - IslandShapeBuilder.Smooth(t));
            });
        }

        // ---------------- 땅 고르기 ----------------

        /// <summary>
        /// 반지름 안을 평균 높이로 펴고, 바깥은 원래 지면과의 높이차에 맞춘 넓은 경사로 섞습니다.
        /// 자로 잰 평면처럼 보이지 않게 bump m의 잔 기복을 남기되, still 반지름 안(모델 밑)은 완전히 평평하게 둡니다.
        /// basin이 있으면 가운데를 그만큼 낮춥니다.
        /// </summary>
        private static void Level(IslandMap map, Vector2 p, float radius, List<Site> keep, float bump, float still, float basin)
        {
            var f = map.Field;
            float y0 = Math.Max(MeanGround(f, p, radius), 4f + basin);
            float worst = 0f;
            for (int k = 0; k < 48; k++)
                for (float r = radius; r <= radius + 50f; r += 25f)
                {
                    var q = p + Polar(k * 0.1309f, r);
                    if (f.SampleCoast(q.x, q.y) > 8f) worst = Math.Max(worst, Math.Abs(f.SampleHeight(q.x, q.y) - y0));
                }
            // S자 섞기의 가장 가파른 곳이 약 20도를 넘지 않는 폭.
            float blend = Mathf.Clamp(worst * 1.5f / 0.36f, 18f, 110f);
            ulong seed = SeedHash.Combine(map.Seed, SeedHash.Id("level"), (ulong)keep.Count);
            Stamp(f, p.x, p.y, radius + blend, (x, z, h) =>
            {
                float dx = x - p.x, dz = z - p.y, d = (float)Math.Sqrt(dx * dx + dz * dz);
                if (d >= radius + blend) return h;
                float m = 1f - IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((d - radius) / blend));
                m *= Free(keep, x, z) * IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((f.SampleCoast(x, z) - 3f) / 25f));
                float target = y0 + bump * ValueNoise.Fbm(seed, x / 28f, z / 28f, 2) * IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((d - still) / 10f));
                if (basin > 0f) target -= basin * (1f - IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((d - still) / (HabitatCore + 12f - still))));
                return h + (target - h) * m;
            });
            keep.Add(new Site { Center = p, Radius = radius });
        }

        /// <summary>이미 다듬은 자리 안 = 0, 거기서 멀어질수록 1.</summary>
        private static float Free(List<Site> keep, float x, float z)
        {
            float free = 1f;
            foreach (var k in keep)
            {
                float dx = x - k.Center.x, dz = z - k.Center.y, far = k.Radius + 30f, d2 = dx * dx + dz * dz;
                if (d2 >= far * far) continue;
                free *= IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate(((float)Math.Sqrt(d2) - k.Radius) / 30f));
            }
            return free;
        }
    }
}
