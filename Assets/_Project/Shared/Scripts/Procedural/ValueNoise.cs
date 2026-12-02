using System;

namespace ProjectCE.Shared.Procedural
{
    /// <summary>
    /// 직접 구현한 2D 그레이디언트 노이즈와 fBm.
    /// Mathf.PerlinNoise는 Unity 버전에 따라 결과가 바뀔 수 있어 생성기에서 쓰지 않습니다.
    /// </summary>
    public static class ValueNoise
    {
        // 격자점마다 고를 8방향 기울기 (길이를 맞추려고 대각선은 0.7071)
        private static readonly float[] GradX = { 1f, -1f, 0f, 0f, 0.70710677f, -0.70710677f, 0.70710677f, -0.70710677f };
        private static readonly float[] GradY = { 0f, 0f, 1f, -1f, 0.70710677f, 0.70710677f, -0.70710677f, -0.70710677f };

        /// <summary>대략 [-1, 1] 범위의 부드러운 노이즈.</summary>
        public static float Sample(ulong seed, float x, float y)
        {
            int x0 = (int)Math.Floor(x);
            int y0 = (int)Math.Floor(y);
            float fx = x - x0;
            float fy = y - y0;

            float n00 = Dot(seed, x0, y0, fx, fy);
            float n10 = Dot(seed, x0 + 1, y0, fx - 1f, fy);
            float n01 = Dot(seed, x0, y0 + 1, fx, fy - 1f);
            float n11 = Dot(seed, x0 + 1, y0 + 1, fx - 1f, fy - 1f);

            float u = Fade(fx);
            float v = Fade(fy);
            float nx0 = n00 + (n10 - n00) * u;
            float nx1 = n01 + (n11 - n01) * u;
            // 2D 그레이디언트 노이즈의 최대값이 약 0.7이라 [-1, 1]에 가깝게 늘립니다.
            return (nx0 + (nx1 - nx0) * v) * 1.4142135f;
        }

        /// <summary>
        /// 여러 겹의 노이즈를 더한 fBm. 결과는 대략 [-1, 1]. 겹마다 하위 시드를 바꿔 같은 무늬가 반복되지 않게 합니다.
        /// </summary>
        public static float Fbm(ulong seed, float x, float y, int octaves, float lacunarity = 2f, float gain = 0.5f)
        {
            float sum = 0f;
            float amplitude = 1f;
            float frequency = 1f;
            float norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += Sample(SeedHash.Combine(seed, (ulong)i), x * frequency, y * frequency) * amplitude;
                norm += amplitude;
                amplitude *= gain;
                frequency *= lacunarity;
            }
            return norm > 0f ? sum / norm : 0f;
        }

        private static float Dot(ulong seed, int ix, int iy, float dx, float dy)
        {
            int g = (int)(SeedHash.Lattice(seed, ix, iy) & 7u);
            return GradX[g] * dx + GradY[g] * dy;
        }

        // 6t^5 - 15t^4 + 10t^3: 격자 경계에서 기울기까지 이어져 지형에 줄무늬가 덜 생깁니다.
        private static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);
    }
}
