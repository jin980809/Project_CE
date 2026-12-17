using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>산줄기 등성이의 한 점. Height는 등성이의 월드 높이, Width는 거기서 산자락까지의 수평 거리(m).</summary>
    public struct IslandCrestPoint
    {
        public Vector2 At;
        public float Height, Width;
    }

    /// <summary>섬 안쪽을 가로지르는 산줄기 하나(GDD 6-4). 정상은 한 곳이고 양쪽으로 고개와 낮은 봉우리가 이어집니다.</summary>
    public sealed class IslandMountain
    {
        /// <summary>정상.</summary>
        public readonly Vector2 Center;
        public readonly IReadOnlyList<IslandCrestPoint> Crest;
        /// <summary>등성이가 낮아져 넘어가기 쉬운 고개들.</summary>
        public readonly IReadOnlyList<Vector2> Passes;
        /// <summary>정상에서 가장 먼 산자락까지의 거리(m).</summary>
        public readonly float MaxReach;
        private readonly ulong _seed;

        public IslandMountain(Vector2 summit, List<IslandCrestPoint> crest, List<Vector2> passes, ulong seed)
        {
            Center = summit;
            Crest = crest;
            Passes = passes;
            _seed = seed;
            foreach (var c in crest) MaxReach = Math.Max(MaxReach, Vector2.Distance(c.At, summit) + c.Width);
        }

        /// <summary>등성이 0, 산자락 1, 밖은 1보다 큼.</summary>
        public float Out(float x, float z)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 1 < Crest.Count; i++) best = Math.Min(best, Segment(i, x, z, out _));
            return best * Ragged(x, z);
        }

        /// <summary>
        /// (x, z)의 원래 높이 h를 산줄기가 밀어 올린 높이. 등성이 구간마다 올린 값 중 가장 높은 것을 써서,
        /// 등성이가 굽은 안쪽에서도 턱이 생기지 않습니다.
        /// </summary>
        public float Raise(float x, float z, float h)
        {
            float lift = 0f, ragged = Ragged(x, z);
            for (int i = 0; i + 1 < Crest.Count; i++)
            {
                float o = Segment(i, x, z, out float t) * ragged;
                if (o >= 1f) continue;
                float crest = Crest[i].Height + (Crest[i + 1].Height - Crest[i].Height) * t;
                lift = Math.Max(lift, (crest - h) * Profile(o));
            }
            return h + lift;
        }

        private float Segment(int i, float x, float z, out float t)
        {
            IslandCrestPoint a = Crest[i], b = Crest[i + 1];
            float abx = b.At.x - a.At.x, abz = b.At.y - a.At.y, px = x - a.At.x, pz = z - a.At.y, l = abx * abx + abz * abz;
            t = l > 1e-6f ? IslandShapeBuilder.Saturate((px * abx + pz * abz) / l) : 0f;
            px -= abx * t;
            pz -= abz * t;
            return (float)Math.Sqrt(px * px + pz * pz) / (a.Width + (b.Width - a.Width) * t);
        }

        // 산자락이 자로 그은 띠로 보이지 않게 들쭉날쭉하게 안쪽으로만 줄인다(밖으로 늘리면 구조물 자리를 덮는다).
        private float Ragged(float x, float z) => 1f + 0.28f * IslandShapeBuilder.Saturate(0.5f + 0.9f * ValueNoise.Fbm(_seed, x / 62f, z / 62f, 2));

        /// <summary>둥근 등성이와 완만한 산자락을 고른 비탈로 이은 모양(등성이 1, 산자락 0).</summary>
        private static float Profile(float t)
        {
            const float Top = 0.2f, Foot = 0.62f, Slope = 1f / (1f - Top * 0.5f - (1f - Foot) * 0.5f);
            if (t < Top) return 1f - Slope * t * t / (2f * Top);
            if (t < Foot) return 1f - Slope * (t - Top * 0.5f);
            return Slope * (1f - t) * (1f - t) / (2f * (1f - Foot));
        }
    }
}
