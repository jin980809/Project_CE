using System;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 한 번 파거나 쌓을 때 지형 격자 점의 새 높이를 정하는 계산(m, Unity 지형과 무관).
    /// 12-22 사용자: 땅이 자연스럽게 파이고 덮이게. 예전에는 원 안을 정수 높이로 깎아 1m 절벽이 생기고, 이미 정수면 같은 자리를 이어 팔 수 없었다.
    /// - 한 번에 약 반 미터(.25~.75m)씩, 가운데는 평평하고 둘레는 비탈인 모양으로 파거나 쌓는다.
    ///   가운데 높이는 .5m 단위로 맞춰서, 옆을 이어 파면 같은 높이의 평평한 토대가 된다.
    /// - 둘레에 되돌릴 것이 있으면 먼저 그것만 되돌린다. 판 곳을 메우면 처음 땅까지만 올라오고, 쌓은 곳을 파면 처음 땅까지만 내려간다.
    ///   판 횟수만큼 메우면 처음 땅이 된다.
    /// 모든 PC가 같은 순서로 부르면 같은 결과가 나와야 하므로 지형 높이와 처음 높이만 본다.
    /// </summary>
    public static class DigShape
    {
        /// <summary>한 번에 바꾸는 높이 단위와, 이보다 적게 바뀌면 한 단 더 가는 최소 높이(m).</summary>
        public const float Step = .5f, MinStep = .25f;
        // 평평한 가운데 반지름(m). 격자(약 1.17m)의 가장 가까운 점이 가운데에서 .83m까지 떨어지므로 그보다 커야 늘 한 점은 바뀐다.
        private const float Core = .85f;
        // 둘레 비탈(높이/거리). 1이면 45도.
        private const float Bank = 1f;
        /// <summary>파거나 쌓을 때, 되돌릴 때 바꾸는 점의 범위(m).</summary>
        public const float Reach = 1.7f, RestoreReach = 2.3f;
        // 되돌릴 것이 있는지 볼 때 원보다 넓게 보는 거리(m). 판 자리를 정확히 다시 겨누지 못해도 되게.
        private const float LookMargin = .5f;
        // 처음 땅과 이보다(m) 다르면 바뀐 점으로 본다(높이맵 오차 약 .003보다 크게). Trigger: 이만큼은 달라야 되돌리기를 시작한다.
        private const float ChangedEpsilon = .02f, Trigger = .12f;
        // 이만큼(m)도 안 바뀌면 한 단 더 판다(가운데가 비탈에 걸려 이미 목표 높이인 때).
        private const float Enough = .1f;

        /// <summary>
        /// now를 새 높이로 바꾸고 가장 많이 바뀐 양(m)을 돌려준다. distance: 점마다 가운데까지 평면 거리.
        /// limit: 어느 점도 처음 땅에서 이보다(m) 멀어지지 않는다. surface·originalCentre: 가운데의 지금·처음 높이. target: 가운데가 가려는 높이, restoring: 처음 땅으로 되돌리는 중인지.
        /// </summary>
        public static float Apply(float[,] now, float[,] original, float[,] distance, float radius, float surface, float originalCentre,
            bool fill, float limit, out float target, out bool restoring)
        {
            // 파기는 높이를 뒤집어 쌓기와 똑같이 계산한다.
            float sign = fill ? 1f : -1f;
            int rows = now.GetLength(0), columns = now.GetLength(1);
            float lowest = float.MaxValue;
            // 쌓을 때는 원 바로 밖에 구덩이가 있어도 먼저 메운다. 조금만 빗나가도 구덩이 옆이 솟았다.
            // 팔 때는 가운데가 쌓은 흙의 비탈일 때만 넓게 본다. 늘 넓게 보면 쌓은 둑 바로 옆을 팔 때 둑이 깎인다.
            float look = fill || surface - originalCentre > ChangedEpsilon ? radius + LookMargin : radius;
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < columns; i++)
                    if (distance[j, i] <= look && sign * (original[j, i] - now[j, i]) > Trigger)
                        lowest = Math.Min(lowest, sign * now[j, i]);
            restoring = lowest < float.MaxValue;
            return restoring
                ? Restore(now, original, distance, sign, lowest, originalCentre, out target)
                : Shape(now, original, distance, sign, surface, limit, out target);
        }

        private static float Restore(float[,] now, float[,] original, float[,] distance, float sign, float lowest, float originalCentre, out float target)
        {
            float level = Next(lowest), most = 0f;
            // 이번에 처음 높이 가까이(MinStep) 닿으면 남김없이 처음대로 돌린다. 판 횟수와 메우는 횟수가 같아진다.
            // 비탈에서 조금 빗나가 메우면 가운데의 처음 높이가 달라지므로, 남은 것이 한 번 판 깊이 안쪽이어도 끝낸다.
            float deepest = 0f;
            for (int j = 0; j < now.GetLength(0); j++)
                for (int i = 0; i < now.GetLength(1); i++)
                    if (distance[j, i] <= RestoreReach) deepest = Math.Max(deepest, sign * (original[j, i] - now[j, i]));
            bool whole = level >= sign * originalCentre - MinStep || deepest <= Step + MinStep;
            target = whole ? originalCentre : sign * level;
            for (int j = 0; j < now.GetLength(0); j++)
                for (int i = 0; i < now.GetLength(1); i++)
                {
                    if (distance[j, i] > RestoreReach) continue;
                    float height = sign * now[j, i], first = sign * original[j, i];
                    if (first - height <= ChangedEpsilon) continue;
                    float next = whole ? first : Math.Min(first, level);
                    if (next <= height) continue;
                    most = Math.Max(most, next - height);
                    now[j, i] = sign * next;
                }
            return most;
        }

        private static float Shape(float[,] now, float[,] original, float[,] distance, float sign, float surface, float limit, out float target)
        {
            // 가운데는 level까지, 둘레로 갈수록 비탈만큼 덜. 가운데만 한도를 보면 비탈에서는 옆 점이 한도를 .8m까지 넘었다(12-22).
            float Height(float to, int j, int i) =>
                Math.Min(to - Math.Max(0f, distance[j, i] - Core) * Bank, sign * original[j, i] + limit);

            float level = Next(sign * surface), most = 0f;
            for (int tries = 0; tries < 8; tries++, level += Step)
            {
                most = 0f;
                for (int j = 0; j < now.GetLength(0); j++)
                    for (int i = 0; i < now.GetLength(1); i++)
                        if (distance[j, i] <= Reach) most = Math.Max(most, Height(level, j, i) - sign * now[j, i]);
                if (most >= Enough) break;
            }
            target = sign * level;
            for (int j = 0; j < now.GetLength(0); j++)
                for (int i = 0; i < now.GetLength(1); i++)
                    if (distance[j, i] <= Reach && Height(level, j, i) > sign * now[j, i])
                        now[j, i] = sign * Height(level, j, i);
            return Math.Max(0f, most);
        }


        // height보다 MinStep 넘게 높은 다음 .5m 눈금.
        private static float Next(float height)
        {
            float level = (float)Math.Ceiling(height / Step) * Step;
            return level - height < MinStep ? level + Step : level;
        }
    }
}
