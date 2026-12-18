using System;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    // 서식지 표지: 멧돼지 = 파헤친 흙·짐승 길·부러진 나무, 늑대 = 뼈·발자국(L01 5-1·5-2).
    public static partial class IslandLandmarks
    {
        // 나무를 뿌리기 전에 정해, 덤불과 나무가 표지 위에 자라지 않게 한다.
        private static void PlaceSigns(IslandMap map)
        {
            var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("habitat-signs")));
            if (TryGet(map, IslandLandmarkKind.BoarHabitat, out var boar)) BoarSigns(map, rng, At(boar));
            if (TryGet(map, IslandLandmarkKind.WolfDen, out var den)) WolfSigns(map, rng, At(den), den.Yaw);
            if (TryGet(map, IslandLandmarkKind.BigTree, out var tree))
                map.GroundMarks.Add(new IslandGroundMark { Center = At(tree), Radius = 6f, Strength = 0.8f, Kind = IslandGroundKind.Earth });
        }

        private static void BoarSigns(IslandMap map, DeterministicRandom rng, Vector2 p)
        {
            // 바위 둘레는 들이받고 밟아 다져진 흙.
            map.GroundMarks.Add(new IslandGroundMark { Center = p, Radius = RamRockClearing - 2f, Strength = 0.55f, Kind = IslandGroundKind.Earth });
            const int Trails = 5;
            float start = rng.Range(0f, 6.2832f);
            for (int t = 0; t < Trails; t++)
            {
                float angle = start + t * 6.2832f / Trails + rng.Range(-0.3f, 0.3f);
                ulong seed = SeedHash.Combine(map.Seed, SeedHash.Id("boar-trail"), (ulong)t);
                for (float r = HabitatRadius - 4f; r > 10f; r -= 1.2f)
                {
                    // 가운데로 갈수록 덜 휘어 모두 바위 앞에 모인다.
                    float a = angle + 0.9f * (r / HabitatRadius) * ValueNoise.Fbm(seed, r / 35f, 0.5f, 2);
                    map.GroundMarks.Add(new IslandGroundMark { Center = p + Polar(a, r), Radius = 1.25f, Strength = 0.75f, Kind = IslandGroundKind.Trail });
                }
            }

            // 부러진 나무가 자리를 많이 차지하므로 먼저.
            ScatterProps(map, rng, p, IslandPropKind.FallenTree, 15, RamRockClearing + 6f, 92f, 1.5f, 0.72f, 0.45f, 1, 7f);
            ScatterProps(map, rng, p, IslandPropKind.BoarRoot, 60, 11f, 97f, 1.7f, 1.7f, 0.6f, 3, 2.2f);
            foreach (var prop in map.Props)
                if (prop.Kind == IslandPropKind.BoarRoot)
                    map.GroundMarks.Add(new IslandGroundMark { Center = new Vector2(prop.Position.x, prop.Position.z), Radius = 1.1f * prop.Scale, Strength = 0.8f, Kind = IslandGroundKind.Earth });
        }

        private static void WolfSigns(IslandMap map, DeterministicRandom rng, Vector2 p, float yaw)
        {
            var front = Turn(new Vector2(0f, 1f), -yaw);
            var entrance = p + front * WolfDenEntrance;
            ScatterProps(map, rng, p, IslandPropKind.LargeBone, 34, WolfDenRadius + 3f, 78f, 1.5f, 1.25f, 0.9f, 2, 3f);
            ScatterProps(map, rng, p, IslandPropKind.SmallBone, 42, 60f, 147f, 1f, 0.8f, 0.5f, 2, 3f);
            // 발자국: 굴 입구에서 부챗살로 나가는 줄. 왼발·오른발을 번갈아 찍는다.
            const int Lines = 6;
            for (int t = 0; t < Lines; t++)
            {
                var dir = Turn(front, -75f + 150f * t / (Lines - 1) + rng.Range(-8f, 8f));
                var at = entrance + front * 1.5f + dir * rng.Range(0f, 2f);
                int steps = rng.Range(12, 24);
                for (int s = 0; s < steps; s++)
                {
                    dir = Turn(dir, rng.Range(-9f, 9f));
                    at += dir * 0.75f;
                    if ((at - p).magnitude > HabitatCore - 2f || !PropRoom(map, at, 0.5f)) break;
                    var foot = at + new Vector2(dir.y, -dir.x) * (s % 2 == 0 ? 0.14f : -0.14f);
                    AddProp(map, IslandPropKind.WolfPaw, foot, Bearing(dir), 1f, rng.Range(0, 3));
                }
            }
        }

        /// <summary>가운데일수록 촘촘하고 크게(또는 작게) 흩뿌립니다. inward가 클수록 가운데로 몰립니다.</summary>
        private static void ScatterProps(IslandMap map, DeterministicRandom rng, Vector2 center, IslandPropKind kind, int count,
            float min, float max, float inward, float nearScale, float farScale, int variants, float apart)
        {
            for (int i = 0; i < count; i++)
                for (int tries = 0; tries < 12; tries++)
                {
                    float t = (float)Math.Pow(rng.NextFloat(), inward);
                    var p = center + Polar(rng.Range(0f, 6.2832f), min + (max - min) * t);
                    float scale = (nearScale + (farScale - nearScale) * t) * rng.Range(0.9f, 1.1f);
                    float yaw = rng.Range(0f, 360f);
                    int variant = rng.Range(0, variants);
                    if (map.Field.SampleCoast(p.x, p.y) < 8f || !PropRoom(map, p, apart * 0.5f) || NearProp(map, p, apart)) continue;
                    if (kind == IslandPropKind.FallenTree && OnTrail(map, p, 4f)) continue;
                    AddProp(map, kind, p, yaw, scale, variant);
                    break;
                }
        }

        private static bool NearProp(IslandMap map, Vector2 p, float range)
        {
            foreach (var o in map.Props)
            {
                // 쓰러진 나무(길이 5~9m) 밑에 다른 표지가 깔리지 않게.
                float r = o.Kind == IslandPropKind.FallenTree ? Math.Max(range, 5f) : range;
                if ((new Vector2(o.Position.x, o.Position.z) - p).sqrMagnitude < r * r) return true;
            }
            return false;
        }

        private static bool OnTrail(IslandMap map, Vector2 p, float range)
        {
            foreach (var m in map.GroundMarks)
                if (m.Kind == IslandGroundKind.Trail && (m.Center - p).sqrMagnitude < range * range) return true;
            return false;
        }

        /// <summary>구조물 모델과 물을 피한 자리인지.</summary>
        private static bool PropRoom(IslandMap map, Vector2 p, float room)
        {
            foreach (var l in map.Landmarks)
            {
                float r;
                switch (l.Kind)
                {
                    case IslandLandmarkKind.Pond:
                    case IslandLandmarkKind.MudWallow:
                    case IslandLandmarkKind.RamRock:
                    case IslandLandmarkKind.Cave:
                    case IslandLandmarkKind.WolfDen: r = l.Radius; break;
                    case IslandLandmarkKind.Plateau:
                        if (InsidePlateau(l, p, room)) return false;
                        continue;
                    default: continue;
                }
                if ((At(l) - p).sqrMagnitude < (r + room) * (r + room)) return false;
            }
            return true;
        }

        // 고원은 한쪽으로 긴 모양이라 원으로 보면 벽 밑의 빈 땅까지 막힌다.
        private static bool InsidePlateau(in IslandLandmark l, Vector2 p, float room)
        {
            var front = Turn(new Vector2(0f, 1f), -l.Yaw);
            var v = p - At(l);
            float along = Math.Abs(v.x * front.y - v.y * front.x), across = Math.Abs(Vector2.Dot(v, front));
            return along < PlateauHalfLength + room && across < PlateauHalfWidth + room;
        }

        private static void AddProp(IslandMap map, IslandPropKind kind, Vector2 p, float yaw, float scale, int variant) =>
            map.Props.Add(new IslandProp { Kind = kind, Position = new Vector3(p.x, map.Field.SampleHeight(p.x, p.y), p.y), Yaw = yaw, Scale = scale, Variant = variant });
    }
}
