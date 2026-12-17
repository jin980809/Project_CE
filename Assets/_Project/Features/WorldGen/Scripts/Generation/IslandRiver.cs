using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>강 가운데 선의 한 점. Surface는 수면 높이(월드 y), Depth는 가운데 깊이.</summary>
    public struct IslandRiverPoint
    {
        public Vector2 At;
        public float Surface, HalfWidth, Depth;
        /// <summary>굽은 정도(-1~1, 왼쪽으로 돌면 +). 굽이 안쪽에는 자갈이 쌓이고 바깥쪽은 깊게 파입니다.</summary>
        public float Bend;
        /// <summary>폭포 턱을 만들기 전의 고른 수면 높이. 둑은 이 높이에 맞춰 이어져 계단 모양으로 깎이지 않습니다.</summary>
        public float Grade;
        /// <summary>폭포가 떨어지는 턱이면 0보다 큼(높이 m).</summary>
        public float Drop;
    }

    /// <summary>
    /// 산에서 바다까지 흐르는 강 하나. 지형을 팔 때 쓴 선을 물 그리기, 민물 판정, 나무 비우기가 똑같이 씁니다.
    /// 동물과 생존자가 매 프레임 물인지 물으므로 칸으로 나눠 가까운 점만 봅니다.
    /// </summary>
    public sealed class IslandRiver
    {
        private const float CellSize = 16f;
        public readonly IReadOnlyList<IslandRiverPoint> Points;
        private readonly Dictionary<long, List<int>> _cells = new Dictionary<long, List<int>>();

        private readonly ulong _seed;

        public IslandRiver(List<IslandRiverPoint> points, ulong seed)
        {
            _seed = seed;
            Points = points;
            for (int i = 0; i + 1 < points.Count; i++)
            {
                var c = (points[i].At + points[i + 1].At) * 0.5f;
                long key = Key((int)Math.Floor(c.x / CellSize), (int)Math.Floor(c.y / CellSize));
                if (!_cells.TryGetValue(key, out var list)) _cells[key] = list = new List<int>();
                list.Add(i);
            }
        }

        private static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        /// <summary>(x, z)에서 물 가장자리까지의 거리(edge, 물 위면 음수)가 reach(최대 약 10m)보다 가까우면 true. surface는 가장 가까운 곳의 수면 높이.</summary>
        public bool Near(float x, float z, float reach, out float surface, out float edge) => Near(x, z, reach, out surface, out edge, out _);

        /// <summary>depth는 가장 가까운 물길 가운데의 깊이(m)입니다.</summary>
        public bool Near(float x, float z, float reach, out float surface, out float edge, out float depth)
        {
            surface = depth = 0f;
            edge = float.MaxValue;
            float width = 0f, along = 0f;
            int cx = (int)Math.Floor(x / CellSize), cz = (int)Math.Floor(z / CellSize);
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    if (!_cells.TryGetValue(Key(cx + i, cz + j), out var list)) continue;
                    foreach (int s in list)
                    {
                        float d = Distance(s, x, z, out float t);
                        IslandRiverPoint a = Points[s], b = Points[s + 1];
                        float half = a.HalfWidth + (b.HalfWidth - a.HalfWidth) * t, gap = d - half;
                        if (gap >= edge) continue;
                        edge = gap;
                        width = half;
                        along = s + t;
                        depth = a.Depth + (b.Depth - a.Depth) * t;
                    }
                }
            if (edge > reach + MaxRagged) return false;
            edge -= Ragged(x, z, width);
            surface = SurfaceAt(along, x, z);
            return edge < reach;
        }

        /// <summary>
        /// 강을 따라 along번째 점(소수 포함) 옆 (x, z)의 수면 높이. 자리마다 조금씩 하류 쪽 높이를 읽어,
        /// 폭포 턱이 강을 일직선으로 가로지르지 않고 비스듬하고 울퉁불퉁하게 무너져 내립니다. 땅 파기, 물 판정, 물 그리기가 같이 씁니다.
        /// </summary>
        public float SurfaceAt(float along, float x, float z)
        {
            // 하류 쪽으로만 밀어야 수면이 둑보다 높아지지 않는다. 샘 웅덩이는 흔들지 않는다.
            float shift = IslandShapeBuilder.Saturate(0.5f + 1.1f * ValueNoise.Fbm(_seed ^ 0x51UL, x / 7f, z / 7f, 1)) * 1.8f;
            along += shift * IslandShapeBuilder.Saturate((along - IslandLandmarks.SpringPoints + 1f) / 3f);
            int i = Math.Max(0, Math.Min(Points.Count - 2, (int)along));
            // 점마다 부드럽게 멈췄다 이어 주면 고른 비탈에도 2m 간격의 단이 생기므로 곧게 잇는다.
            float t = IslandShapeBuilder.Saturate(along - i);
            return Points[i].Surface + (Points[i + 1].Surface - Points[i].Surface) * t;
        }

        internal const float MaxRagged = 1.2f;

        /// <summary>물가가 들쭉날쭉한 정도(m, + = 물이 더 들어옴). 매끈한 띠로 보이지 않게 땅 파기와 물 판정이 같이 씁니다.</summary>
        internal float Ragged(float x, float z, float half)
        {
            float n = ValueNoise.Fbm(_seed, x / 4.6f, z / 4.6f, 2) * 1.5f;
            return Math.Max(-1f, Math.Min(1f, n)) * Math.Min(MaxRagged, half * 0.4f);
        }

        internal float Distance(int segment, float x, float z, out float t)
        {
            Vector2 a = Points[segment].At, ab = Points[segment + 1].At - a;
            float px = x - a.x, pz = z - a.y, l = ab.x * ab.x + ab.y * ab.y;
            t = l > 1e-6f ? IslandShapeBuilder.Saturate((px * ab.x + pz * ab.y) / l) : 0f;
            px -= ab.x * t;
            pz -= ab.y * t;
            return (float)Math.Sqrt(px * px + pz * pz);
        }
    }
}
