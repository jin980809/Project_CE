using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 본섬에서 가까운 작은 섬까지 걸어서 건널 수 있는 얕은 모래톱을 놓습니다(L01 4장).
    /// 바다 바닥은 해안에서 빠르게 깊어져, 그대로 두면 걸어서 건널 수 있는 작은 섬이 거의 생기지 않습니다.
    /// </summary>
    public static class IslandFords
    {
        private const int Max = 2;
        private const float LongestGap = 170f;
        // 헤엄은 수심 1.25m부터. 연료통을 들고도 건널 수 있게 그보다 얕게 둔다.
        private const float Depth = 0.7f, HalfWidth = 5f, Slope = 14f;

        public static void Build(ulong seed, IslandHeightField f)
        {
            var main = ShoreCells(f, 1, 4);
            if (main.Count == 0) return;
            var gaps = new List<(float Length, Vector2 From, Vector2 To)>();
            foreach (var island in IslandLandmarks.SmallIslandCenters(f))
            {
                var best = (Length: float.MaxValue, From: Vector2.zero, To: Vector2.zero);
                foreach (var a in ShoreCells(f, island.Key, 3))
                    foreach (var b in main)
                    {
                        float d = (a - b).sqrMagnitude;
                        if (d < best.Length) best = (d, b, a);
                    }
                best.Length = (float)Math.Sqrt(best.Length);
                if (best.Length <= LongestGap) gaps.Add(best);
            }
            gaps.Sort((a, b) => a.Length.CompareTo(b.Length));
            for (int i = 0; i < gaps.Count && i < Max; i++)
                Raise(f, gaps[i].From, gaps[i].To, SeedHash.Combine(seed, SeedHash.Id("ford"), (ulong)i));
        }

        private static List<Vector2> ShoreCells(IslandHeightField f, int region, int step)
        {
            var cells = new List<Vector2>();
            int n = f.Resolution;
            for (int z = 0; z < n; z += step)
                for (int x = 0; x < n; x += step)
                {
                    int i = f.Index(x, z);
                    if (f.Region[i] == region && f.Coast[i] < step * f.Cell * 1.5f) cells.Add(new Vector2(f.Origin + x * f.Cell, f.Origin + z * f.Cell));
                }
            return cells;
        }

        // 곧은 둑처럼 보이지 않게 가운데를 노이즈로 옆으로 휘고, 폭도 조금씩 바꾼다.
        private static void Raise(IslandHeightField f, Vector2 from, Vector2 to, ulong seed)
        {
            var along = to - from;
            float length = along.magnitude;
            if (length < 1f) return;
            along /= length;
            var side = new Vector2(-along.y, along.x);
            float reach = HalfWidth + Slope + length * 0.2f;
            float minX = Math.Min(from.x, to.x) - reach, maxX = Math.Max(from.x, to.x) + reach;
            float minZ = Math.Min(from.y, to.y) - reach, maxZ = Math.Max(from.y, to.y) + reach;
            int n = f.Resolution;
            int x0 = Cell(f, minX), x1 = Math.Min(n - 1, Cell(f, maxX) + 1), z0 = Cell(f, minZ), z1 = Math.Min(n - 1, Cell(f, maxZ) + 1);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    int i = f.Index(x, z);
                    if (f.Coast[i] > 0f) continue;
                    var p = new Vector2(f.Origin + x * f.Cell, f.Origin + z * f.Cell) - from;
                    float t = Vector2.Dot(p, along);
                    if (t < -Slope || t > length + Slope) continue;
                    float k = IslandShapeBuilder.Saturate(t / length);
                    float bend = length * 0.3f * ValueNoise.Fbm(seed, k * 2.2f, 0.5f, 2) * 4f * k * (1f - k);
                    float width = HalfWidth * (1f + 0.35f * ValueNoise.Fbm(seed, k * 6f, 9.5f, 2));
                    float away = Math.Max(0f, Math.Abs(Vector2.Dot(p, side) - bend) - width);
                    float end = Math.Max(0f, Math.Max(-t, t - length));
                    float fall = IslandShapeBuilder.Smooth(IslandShapeBuilder.Saturate((float)Math.Sqrt(away * away + end * end) / Slope));
                    float h = f.Heights[i];
                    if (h < -Depth) f.Heights[i] = -Depth + (h + Depth) * fall;
                }
        }

        private static int Cell(IslandHeightField f, float v) => Math.Max(0, Math.Min(f.Resolution - 1, (int)((v - f.Origin) / f.Cell)));
    }
}
