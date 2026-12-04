using System;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 돌산 생성. 데모 씬의 돌산은 IslandCliff 모델을 눕힌 받침과 세로로 세운 기둥을 겹쳐 쌓은 것입니다.
    /// 같은 방식으로 조합하되 위치·크기·방향·기둥 수를 모두 시드에서 뽑아 섬마다 다르게 만듭니다.
    /// </summary>
    public static class IslandRockFormations
    {
        // IslandCliff1의 배율 1 크기(m): 긴 축 X 반길이, 밑면(Y)에서 두께 중심까지, 밑면 반지름.
        private const float HalfLength = 17.7f;
        private const float ThicknessCenter = 6.6f;
        private const float BaseFootprint = 15f;
        private const float GridSpacing = 130f;

        /// <param name="claim">(x, z, 반지름) 자리를 차지합니다. 이미 차 있으면 false.</param>
        /// <param name="add">(규칙 번호, 위치, 회전, 배율) 배치를 추가합니다.</param>
        public static void Build(IslandMap map, Func<float, float, float, bool> claim, Action<int, Vector3, Quaternion, float> add)
        {
            var rules = map.Rules.Scatter;
            int pillar = Find(rules, IslandFormationPart.Pillar);
            int foot = Find(rules, IslandFormationPart.Base);
            int boulder = Find(rules, IslandFormationPart.Boulder);
            if (pillar < 0 || foot < 0) return;

            var f = map.Field;
            float half = f.Size * 0.5f;
            int cells = (int)Math.Ceiling(f.Size / GridSpacing);
            // 1차에서 하나도 못 놓으면 2차는 확률 없이 놓아, 어떤 시드든 돌산이 있게 합니다.
            for (int pass = 0; pass < 2 && map.Formations.Count == 0; pass++)
            {
                for (int gz = 0; gz < cells; gz++)
                    for (int gx = 0; gx < cells; gx++)
                    {
                        // 칸마다 독립된 난수를 써서 앞 칸 결과가 뒤 칸을 바꾸지 않게 합니다.
                        var rng = new DeterministicRandom(SeedHash.Combine(map.Seed, SeedHash.Id("formation"), (ulong)(gz * 1000 + gx)));
                        float x = -half + (gx + rng.NextFloat()) * GridSpacing;
                        float z = -half + (gz + rng.NextFloat()) * GridSpacing;
                        float roll = rng.NextFloat();
                        float size = rng.Range(0.8f, 1.45f);
                        if (!f.Contains(x, z)) continue;
                        float coast = f.SampleCoast(x, z);
                        float y = f.SampleHeight(x, z);
                        bool sea = coast < 0f;
                        // 물속이면 얕은 곳에만 작은 바위섬으로 둡니다.
                        if (coast < -45f || y < -9f) continue;
                        if (sea) size *= 0.65f;
                        else if (coast < 45f) size *= 0.8f;
                        if (pass == 0 && roll >= (sea ? 0.45f : 0.6f)) continue;
                        float radius = 22f * size;
                        float cdx = x - map.CampPosition.x, cdz = z - map.CampPosition.z;
                        float clear = map.Params.CampClearRadius + radius + 25f;
                        if (cdx * cdx + cdz * cdz < clear * clear) continue;
                        if (!claim(x, z, radius)) continue;
                        Place(f, rng, x, z, size, pillar, foot, boulder, add);
                        map.Formations.Add(new IslandFormation { Center = new Vector3(x, y, z), Radius = radius + 8f * size });
                    }
            }
        }

        private static void Place(IslandHeightField f, DeterministicRandom rng, float x, float z, float size,
            int pillar, int foot, int boulder, Action<int, Vector3, Quaternion, float> add)
        {
            // 받침: 눕힌 덩어리를 빙 둘러 놓아 기둥 밑동을 감춥니다.
            int feet = rng.Range(4, 7);
            float start = rng.Range(0f, 360f);
            for (int i = 0; i < feet; i++)
            {
                float a = (start + 360f * i / feet + rng.Range(-20f, 20f)) * Mathf.Deg2Rad;
                float r = rng.Range(6f, 12f) * size;
                float s = rng.Range(0.65f, 1.05f) * size;
                float px = x + (float)Math.Cos(a) * r, pz = z + (float)Math.Sin(a) * r;
                float ground = MinGround(f, px, pz, BaseFootprint * s, out _);
                add(foot, new Vector3(px, ground - rng.Range(1f, 4f) * s, pz), Quaternion.Euler(rng.Range(-6f, 6f), rng.Range(0f, 360f), rng.Range(-6f, 6f)), s);
            }

            // 기둥: 가운데가 가장 높고 옆 기둥은 낮게 기대어 섭니다.
            int pillars = rng.Range(2, 5);
            for (int i = 0; i < pillars; i++)
            {
                bool main = i == 0;
                float a = rng.Range(0f, 360f) * Mathf.Deg2Rad;
                float r = main ? 0f : rng.Range(5f, 11f) * size;
                float s = (main ? rng.Range(1.1f, 1.5f) : rng.Range(0.65f, 1f)) * size;
                float cx = x + (float)Math.Cos(a) * r, cz = z + (float)Math.Sin(a) * r;
                var rotation = Quaternion.Euler(rng.Range(-5f, 5f), rng.Range(0f, 360f), 0f) * Quaternion.Euler(0f, 0f, 90f + rng.Range(-8f, 8f));
                float ground = MinGround(f, cx, cz, 12f * s, out _);
                float buried = rng.Range(0.12f, 0.3f) * 2f * HalfLength * s;
                // 모델 중심이 밑면 쪽에 있어, 세웠을 때 두께 중심이 (cx, cz)에 오도록 되돌립니다.
                var position = new Vector3(cx, ground + HalfLength * s - buried, cz) - rotation * new Vector3(0f, ThicknessCenter * s, 0f);
                add(pillar, position, rotation, s);
            }

            if (boulder < 0) return;
            int boulders = rng.Range(8, 15);
            for (int i = 0; i < boulders; i++)
            {
                float a = rng.Range(0f, 360f) * Mathf.Deg2Rad;
                float r = rng.Range(19f, 27f) * size;
                float s = rng.Range(0.6f, 2f) * size;
                float px = x + (float)Math.Cos(a) * r, pz = z + (float)Math.Sin(a) * r;
                float yaw = rng.Range(0f, 360f), pitch = rng.Range(-30f, 30f);
                add(boulder, new Vector3(px, MinGround(f, px, pz, 1.5f * s, out _) - 0.3f * s, pz), Quaternion.Euler(pitch, yaw, 0f), s);
            }
        }

        /// <summary>반지름 안 지면의 가장 낮은 높이. 큰 바위를 여기에 맞추면 비탈에서도 아래가 뜨지 않습니다.</summary>
        public static float MinGround(IslandHeightField f, float x, float z, float radius, out float relief)
        {
            float min = f.SampleHeight(x, z), max = min;
            for (int ring = 1; ring <= 2; ring++)
                for (int i = 0; i < 12; i++)
                {
                    double a = i * Math.PI / 6.0;
                    float r = radius * ring * 0.5f;
                    float h = f.SampleHeight(x + (float)Math.Cos(a) * r, z + (float)Math.Sin(a) * r);
                    if (h < min) min = h;
                    if (h > max) max = h;
                }
            relief = max - min;
            return min;
        }

        private static int Find(IslandScatterRule[] rules, IslandFormationPart part)
        {
            for (int i = 0; i < rules.Length; i++)
                if (rules[i].Formation == part) return i;
            return -1;
        }
    }
}
