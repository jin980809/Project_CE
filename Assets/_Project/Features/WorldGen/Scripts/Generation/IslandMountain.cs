using System;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>숲이 우거진 높은 산 하나의 자리와 모양. 방향마다 산자락까지의 거리가 달라 둥근 원뿔로 보이지 않습니다.</summary>
    public sealed class IslandMountain
    {
        public readonly Vector2 Center;
        /// <summary>방향(고르게 나눈 각도)별 산자락까지의 거리(m).</summary>
        private readonly float[] _reach;
        public readonly float MaxReach;
        /// <summary>원래 땅 위로 솟는 높이(m).</summary>
        public readonly float Rise;

        public IslandMountain(Vector2 center, float[] reach, float rise)
        {
            Center = center;
            _reach = reach;
            Rise = rise;
            foreach (float r in reach) MaxReach = Math.Max(MaxReach, r);
        }

        /// <summary>꼭대기 0, 산자락 1, 밖은 1보다 큼.</summary>
        public float Out(float x, float z)
        {
            float dx = x - Center.x, dz = z - Center.y, d = (float)Math.Sqrt(dx * dx + dz * dz);
            if (d < 1e-3f) return 0f;
            float k = (float)(Math.Atan2(dz, dx) / (2.0 * Math.PI));
            if (k < 0f) k += 1f;
            k *= _reach.Length;
            int i = (int)k;
            float t = IslandShapeBuilder.Smooth(k - i);
            float a = _reach[i % _reach.Length], b = _reach[(i + 1) % _reach.Length];
            return d / (a + (b - a) * t);
        }
    }
}
