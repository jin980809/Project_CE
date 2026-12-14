using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 프랍마다 사다리를 거는 자리(12-14 결정: 프랍별로 정한 모양대로만 놓는다).
    /// Blender에서 옆모습으로 벽과의 틈을 보며 정했다(ArtSource/LadderSpots, git 제외). 같은 바위도 돌산 받침으로 쓰면 1.5배까지 커지고
    /// 묻히는 깊이가 달라서, 여러 크기·깊이에서 되는 자리를 바위 둘레와 중간 턱에 넉넉히 적어 둔다.
    /// 이 중 실제로 쓸 자리는 게임이 암석 둘레로 고르게 고른다(12-14 사용자: 한쪽에 몰리지 않고 전방위로).
    /// 값은 프랍 기준 좌표(배율 1, m)다. Blender (x, y, z) → Unity (-x, z, -y).
    /// 발 자리는 적지 않는다. 바위마다 크기와 땅 높이가 달라, Top에서 Lean대로 내려가 땅을 만나는 곳으로 정한다(IslandWorld.LadderSpots).
    /// 벽에 닿는 위치와 올라설 자리도 게임에서 맞추고, 윗부분이 벽에서 뜨거나 이웃 바위에 막힌 자리는 거기서 빠진다.
    /// Boulder류는 땅 위로 1m쯤이라 사다리가 필요 없어 넣지 않는다.
    /// </summary>
    public static class LadderSpotTable
    {
        public readonly struct Spot
        {
            /// <summary>사다리 윗부분이 걸치는 곳(벽 가장자리 바로 앞).</summary>
            public readonly Vector3 Top;
            /// <summary>사람 쪽(벽 반대쪽) 방향. 바위를 놓은 모습에서 수평이다.</summary>
            public readonly Vector3 Front;
            /// <summary>기운 각도(도, 0이면 똑바로 섬).</summary>
            public readonly float Lean;

            public Spot(Vector3 top, Vector3 front, float lean)
            {
                Top = top;
                Front = front;
                Lean = lean;
            }
        }

        private static readonly Spot[] Cliff1 =
        {
            new Spot(new Vector3(-0.61f, 12.61f, -8.29f), new Vector3(0.259f, 0f, -0.966f), 6f),
            new Spot(new Vector3(-3.48f, 12.69f, 4.39f), new Vector3(-0.707f, 0f, 0.707f), 18f),
            new Spot(new Vector3(17.47f, 6.52f, -0.39f), new Vector3(0.707f, 0f, 0.707f), 6f),
            new Spot(new Vector3(-2.06f, 7.23f, 11.33f), new Vector3(-0.259f, 0f, 0.966f), 15f),
            new Spot(new Vector3(16.92f, 6.13f, -3.90f), new Vector3(0.966f, 0f, -0.259f), 6f),
            new Spot(new Vector3(-9.71f, 6.65f, 9.20f), new Vector3(-0.500f, 0f, 0.866f), 6f),
            new Spot(new Vector3(-4.93f, 12.64f, 3.50f), new Vector3(0.259f, 0f, 0.966f), 6f),
            new Spot(new Vector3(-4.57f, 6.84f, -11.25f), new Vector3(-0.259f, 0f, -0.966f), 6f),
            new Spot(new Vector3(1.59f, 12.57f, -7.69f), new Vector3(0.707f, 0f, -0.707f), 6f),
            new Spot(new Vector3(-5.82f, 11.60f, -6.84f), new Vector3(-0.259f, 0f, -0.966f), 12f),
            new Spot(new Vector3(9.85f, 12.62f, 6.00f), new Vector3(0.707f, 0f, 0.707f), 6f),
            new Spot(new Vector3(-15.93f, 7.46f, 1.56f), new Vector3(-0.866f, 0f, -0.500f), 6f),
            new Spot(new Vector3(3.78f, 10.62f, 8.65f), new Vector3(0.000f, 0f, 1.000f), 12f),
            new Spot(new Vector3(11.63f, 11.99f, -4.76f), new Vector3(0.866f, 0f, -0.500f), 21f),
            new Spot(new Vector3(3.08f, 12.93f, -7.30f), new Vector3(0.000f, 0f, -1.000f), 18f),
            new Spot(new Vector3(4.03f, 10.75f, 8.18f), new Vector3(0.866f, 0f, 0.500f), 9f),
            new Spot(new Vector3(13.20f, 12.16f, 2.62f), new Vector3(0.866f, 0f, 0.500f), 6f),
            new Spot(new Vector3(3.08f, 2.57f, 5.18f), new Vector3(0.000f, 0f, -1.000f), 6f),
            new Spot(new Vector3(-8.65f, 9.67f, 6.86f), new Vector3(0.259f, 0f, 0.966f), 6f),
            new Spot(new Vector3(13.02f, 12.29f, 1.19f), new Vector3(0.707f, 0f, -0.707f), 6f),
            new Spot(new Vector3(-14.19f, 7.36f, 5.84f), new Vector3(-0.966f, 0f, 0.259f), 6f),
            new Spot(new Vector3(-17.67f, 6.91f, -4.31f), new Vector3(-0.866f, 0f, 0.500f), 6f),
            new Spot(new Vector3(9.03f, 11.68f, 6.76f), new Vector3(0.259f, 0f, 0.966f), 18f),
            new Spot(new Vector3(7.98f, 2.58f, 4.85f), new Vector3(0.000f, 0f, -1.000f), 12f),
            new Spot(new Vector3(-0.29f, 7.86f, -10.37f), new Vector3(0.259f, 0f, -0.966f), 21f),
            new Spot(new Vector3(-15.69f, 7.96f, 3.02f), new Vector3(-0.500f, 0f, 0.866f), 6f),
            new Spot(new Vector3(6.09f, 2.62f, 4.73f), new Vector3(0.259f, 0f, -0.966f), 12f),
            new Spot(new Vector3(10.54f, 2.46f, 6.66f), new Vector3(0.866f, 0f, -0.500f), 6f),
            new Spot(new Vector3(9.73f, 12.64f, 5.90f), new Vector3(-0.500f, 0f, 0.866f), 15f),
            new Spot(new Vector3(1.19f, 7.75f, -9.39f), new Vector3(0.707f, 0f, -0.707f), 6f),
            new Spot(new Vector3(13.39f, 5.23f, -8.30f), new Vector3(0.500f, 0f, -0.866f), 6f),
            new Spot(new Vector3(14.18f, 2.66f, 6.55f), new Vector3(-0.259f, 0f, -0.966f), 9f),
            new Spot(new Vector3(17.61f, 6.74f, -1.99f), new Vector3(0.966f, 0f, -0.259f), 9f),
            new Spot(new Vector3(-13.59f, 9.68f, 4.13f), new Vector3(-1.000f, 0f, 0.000f), 18f),
            new Spot(new Vector3(-11.49f, 7.76f, 7.91f), new Vector3(-0.500f, 0f, 0.866f), 21f),
            new Spot(new Vector3(-5.78f, 9.93f, 5.71f), new Vector3(0.259f, 0f, 0.966f), 15f),
            new Spot(new Vector3(2.91f, 12.63f, -7.38f), new Vector3(0.866f, 0f, -0.500f), 18f),
            new Spot(new Vector3(-0.62f, 9.85f, 7.67f), new Vector3(-0.259f, 0f, 0.966f), 21f),
            new Spot(new Vector3(-1.57f, 6.43f, -11.35f), new Vector3(-0.500f, 0f, -0.866f), 6f),
            new Spot(new Vector3(5.73f, 11.32f, -8.63f), new Vector3(-0.259f, 0f, -0.966f), 9f),
            new Spot(new Vector3(2.56f, 2.42f, 5.83f), new Vector3(-0.866f, 0f, 0.500f), 6f),
            new Spot(new Vector3(3.58f, 9.81f, 8.95f), new Vector3(0.500f, 0f, 0.866f), 9f),
            new Spot(new Vector3(8.76f, 2.79f, 5.32f), new Vector3(0.966f, 0f, -0.259f), 21f),
            new Spot(new Vector3(13.59f, 12.20f, 3.01f), new Vector3(0.966f, 0f, 0.259f), 21f),
            new Spot(new Vector3(-13.85f, 9.70f, 4.31f), new Vector3(-0.866f, 0f, 0.500f), 21f),
            new Spot(new Vector3(-12.32f, 9.83f, -7.70f), new Vector3(0.000f, 0f, -1.000f), 9f),
            new Spot(new Vector3(-7.28f, 6.41f, -11.35f), new Vector3(-0.500f, 0f, -0.866f), 9f),
            new Spot(new Vector3(-5.32f, 10.74f, 4.53f), new Vector3(0.866f, 0f, 0.500f), 9f),
            new Spot(new Vector3(-7.02f, 6.05f, 11.26f), new Vector3(-0.866f, 0f, 0.500f), 6f),
            new Spot(new Vector3(12.82f, 12.08f, -0.24f), new Vector3(0.966f, 0f, -0.259f), 6f),
            new Spot(new Vector3(11.47f, 12.09f, 5.71f), new Vector3(0.966f, 0f, 0.259f), 9f),
            new Spot(new Vector3(-14.01f, 9.71f, 2.73f), new Vector3(-1.000f, 0f, 0.000f), 9f),
            new Spot(new Vector3(-13.44f, 6.62f, 7.91f), new Vector3(-0.500f, 0f, 0.866f), 6f),
            new Spot(new Vector3(0.81f, 12.92f, 4.75f), new Vector3(-0.259f, 0f, 0.966f), 18f),
            new Spot(new Vector3(12.10f, 4.77f, -8.85f), new Vector3(0.500f, 0f, -0.866f), 6f),
            new Spot(new Vector3(-13.09f, 6.26f, 8.07f), new Vector3(-0.866f, 0f, 0.500f), 6f),
            new Spot(new Vector3(16.92f, 5.45f, -6.39f), new Vector3(0.866f, 0f, -0.500f), 6f),
            new Spot(new Vector3(0.22f, 12.66f, -8.15f), new Vector3(0.866f, 0f, -0.500f), 6f),
            new Spot(new Vector3(-6.32f, 11.33f, -6.67f), new Vector3(-0.707f, 0f, -0.707f), 21f),
            new Spot(new Vector3(-0.71f, 6.35f, -11.21f), new Vector3(0.866f, 0f, -0.500f), 6f),
            new Spot(new Vector3(-4.04f, 6.80f, -11.25f), new Vector3(0.000f, 0f, -1.000f), 6f),
            new Spot(new Vector3(-5.32f, 11.38f, -6.98f), new Vector3(0.000f, 0f, -1.000f), 18f),
            new Spot(new Vector3(8.37f, 2.86f, 5.13f), new Vector3(0.707f, 0f, -0.707f), 6f),
            new Spot(new Vector3(-14.42f, 6.04f, -9.56f), new Vector3(0.000f, 0f, -1.000f), 6f),
            new Spot(new Vector3(13.96f, 2.59f, 6.60f), new Vector3(-0.707f, 0f, -0.707f), 15f),
            new Spot(new Vector3(-16.81f, 7.91f, -1.58f), new Vector3(-0.707f, 0f, 0.707f), 18f),
            new Spot(new Vector3(2.95f, 12.93f, -7.25f), new Vector3(-0.866f, 0f, -0.500f), 12f),
            new Spot(new Vector3(-16.19f, 6.90f, -7.44f), new Vector3(-0.707f, 0f, -0.707f), 9f),
            new Spot(new Vector3(-10.69f, 6.45f, 8.83f), new Vector3(-0.966f, 0f, 0.259f), 9f),
            new Spot(new Vector3(-14.12f, 7.46f, 5.92f), new Vector3(-0.707f, 0f, 0.707f), 12f),
            new Spot(new Vector3(12.18f, 2.31f, 6.80f), new Vector3(0.000f, 0f, -1.000f), 6f),
            new Spot(new Vector3(17.76f, 6.67f, -1.57f), new Vector3(0.866f, 0f, -0.500f), 6f),
            new Spot(new Vector3(10.51f, 12.62f, 5.96f), new Vector3(0.000f, 0f, 1.000f), 21f),
            new Spot(new Vector3(-15.40f, 8.04f, 3.29f), new Vector3(-0.866f, 0f, 0.500f), 6f),
            new Spot(new Vector3(-11.86f, 7.71f, 7.83f), new Vector3(-0.259f, 0f, 0.966f), 21f),
            new Spot(new Vector3(-5.36f, 6.28f, -11.32f), new Vector3(-0.707f, 0f, -0.707f), 21f),
        };

        private static readonly Spot[] Cliff2 =
        {
            new Spot(new Vector3(-13.86f, 10.21f, -5.93f), new Vector3(0.500f, 0f, -0.866f), 12f),
            new Spot(new Vector3(-17.71f, 9.66f, -0.63f), new Vector3(-0.966f, 0f, 0.259f), 6f),
            new Spot(new Vector3(-0.46f, 14.19f, -7.98f), new Vector3(0.500f, 0f, -0.866f), 12f),
            new Spot(new Vector3(-17.85f, 9.14f, -4.44f), new Vector3(-0.707f, 0f, -0.707f), 6f),
            new Spot(new Vector3(-5.60f, 13.67f, -6.49f), new Vector3(0.000f, 0f, -1.000f), 15f),
            new Spot(new Vector3(-16.34f, 9.01f, 3.32f), new Vector3(-0.259f, 0f, 0.966f), 6f),
            new Spot(new Vector3(0.59f, 13.57f, 4.15f), new Vector3(-0.500f, 0f, 0.866f), 21f),
            new Spot(new Vector3(15.71f, 10.87f, -1.99f), new Vector3(1.000f, 0f, 0.000f), 6f),
            new Spot(new Vector3(7.83f, 11.02f, 6.75f), new Vector3(-0.866f, 0f, 0.500f), 21f),
            new Spot(new Vector3(-1.90f, 14.37f, -7.81f), new Vector3(0.000f, 0f, -1.000f), 21f),
            new Spot(new Vector3(8.60f, 10.76f, 7.36f), new Vector3(0.000f, 0f, 1.000f), 12f),
            new Spot(new Vector3(-9.11f, 12.88f, -6.09f), new Vector3(-0.259f, 0f, -0.966f), 6f),
            new Spot(new Vector3(-15.48f, 8.46f, 4.82f), new Vector3(-0.259f, 0f, 0.966f), 21f),
            new Spot(new Vector3(-3.05f, 14.64f, 2.66f), new Vector3(-0.259f, 0f, 0.966f), 9f),
            new Spot(new Vector3(-17.40f, 8.97f, 1.80f), new Vector3(-0.707f, 0f, 0.707f), 12f),
            new Spot(new Vector3(-0.85f, 14.24f, 3.02f), new Vector3(0.259f, 0f, 0.966f), 6f),
            new Spot(new Vector3(-1.95f, 14.37f, -7.44f), new Vector3(-0.707f, 0f, -0.707f), 12f),
            new Spot(new Vector3(-16.35f, 9.00f, -5.74f), new Vector3(-0.707f, 0f, -0.707f), 6f),
            new Spot(new Vector3(-15.20f, 7.97f, 5.45f), new Vector3(0.000f, 0f, 1.000f), 6f),
            new Spot(new Vector3(1.94f, 10.49f, 6.50f), new Vector3(0.259f, 0f, 0.966f), 9f),
            new Spot(new Vector3(-14.50f, 8.37f, 5.95f), new Vector3(-0.500f, 0f, 0.866f), 18f),
            new Spot(new Vector3(2.53f, 14.17f, 4.14f), new Vector3(-0.259f, 0f, 0.966f), 21f),
            new Spot(new Vector3(-17.43f, 9.23f, 1.86f), new Vector3(-0.866f, 0f, 0.500f), 9f),
            new Spot(new Vector3(-6.99f, 13.49f, -6.18f), new Vector3(-0.707f, 0f, -0.707f), 9f),
            new Spot(new Vector3(-5.83f, 13.35f, -6.29f), new Vector3(0.500f, 0f, -0.866f), 9f),
            new Spot(new Vector3(-2.73f, 10.38f, -9.28f), new Vector3(-0.259f, 0f, -0.966f), 6f),
            new Spot(new Vector3(-7.05f, 9.81f, -7.12f), new Vector3(-0.500f, 0f, -0.866f), 6f),
            new Spot(new Vector3(8.37f, 10.58f, 7.40f), new Vector3(0.259f, 0f, 0.966f), 21f),
        };

        // 돌산 기둥: IslandCliff1을 세운 것(모델 +X가 위). 좌표와 방향은 세우기 전 모델 기준이다.
        private static readonly Spot[] Cliff1Upright =
        {
            new Spot(new Vector3(17.48f, 7.03f, -1.44f), new Vector3(0.000f, 0.866f, 0.500f), 6f),
            new Spot(new Vector3(0.57f, -0.46f, 8.72f), new Vector3(0.000f, -0.707f, -0.707f), 6f),
            new Spot(new Vector3(-0.79f, 1.20f, -8.12f), new Vector3(0.000f, -0.500f, 0.866f), 6f),
            new Spot(new Vector3(-2.43f, 8.18f, 6.58f), new Vector3(0.000f, -0.966f, 0.259f), 6f),
            new Spot(new Vector3(0.21f, 7.18f, -10.55f), new Vector3(0.000f, 0.866f, -0.500f), 9f),
            new Spot(new Vector3(2.64f, 2.03f, 8.60f), new Vector3(0.000f, -0.866f, 0.500f), 12f),
            new Spot(new Vector3(13.80f, 5.51f, 7.93f), new Vector3(0.000f, 0.500f, 0.866f), 6f),
            new Spot(new Vector3(-1.87f, 10.44f, 5.33f), new Vector3(0.000f, 0.259f, -0.966f), 6f),
            new Spot(new Vector3(2.59f, 0.22f, 5.34f), new Vector3(0.000f, -0.707f, -0.707f), 6f),
            new Spot(new Vector3(0.12f, -0.19f, 10.47f), new Vector3(0.000f, -0.866f, 0.500f), 6f),
            new Spot(new Vector3(-2.67f, 11.01f, -7.43f), new Vector3(0.000f, -0.866f, 0.500f), 9f),
            new Spot(new Vector3(13.59f, 2.71f, 7.96f), new Vector3(0.000f, -0.866f, 0.500f), 6f),
            new Spot(new Vector3(-12.48f, 10.55f, 2.12f), new Vector3(0.000f, -0.500f, -0.866f), 6f),
            new Spot(new Vector3(-0.49f, 4.93f, -11.43f), new Vector3(0.000f, 0.500f, -0.866f), 6f),
            new Spot(new Vector3(-10.46f, 10.75f, 3.90f), new Vector3(0.000f, -0.966f, -0.259f), 15f),
            new Spot(new Vector3(9.63f, 13.16f, -5.91f), new Vector3(0.000f, 0.966f, -0.259f), 6f),
            new Spot(new Vector3(2.74f, 1.96f, 7.47f), new Vector3(0.000f, -0.707f, 0.707f), 6f),
            new Spot(new Vector3(0.12f, 1.80f, -7.73f), new Vector3(0.000f, 0f, 1.000f), 15f),
            new Spot(new Vector3(-0.25f, 8.80f, 7.57f), new Vector3(0.000f, 0f, -1.000f), 12f),
            new Spot(new Vector3(2.75f, 2.01f, 7.76f), new Vector3(0.000f, -0.966f, 0.259f), 9f),
            new Spot(new Vector3(-4.57f, 11.48f, 3.12f), new Vector3(0.000f, 0.500f, -0.866f), 6f),
            new Spot(new Vector3(-0.29f, 0.20f, 11.17f), new Vector3(0.000f, -0.259f, 0.966f), 12f),
            new Spot(new Vector3(10.02f, 1.56f, 5.33f), new Vector3(0.000f, -0.259f, -0.966f), 12f),
            new Spot(new Vector3(7.13f, 3.08f, 9.51f), new Vector3(0.000f, -0.866f, 0.500f), 6f),
            new Spot(new Vector3(6.63f, 8.69f, 8.67f), new Vector3(0.000f, 0.966f, 0.259f), 6f),
            new Spot(new Vector3(6.85f, 7.71f, 8.86f), new Vector3(0.000f, 0.500f, 0.866f), 9f),
            new Spot(new Vector3(9.48f, 13.95f, -3.04f), new Vector3(0.000f, 0.707f, 0.707f), 6f),
            new Spot(new Vector3(-0.06f, 8.34f, 8.06f), new Vector3(0.000f, -0.866f, -0.500f), 9f),
            new Spot(new Vector3(11.78f, 13.12f, 3.83f), new Vector3(0.000f, 1.000f, 0.000f), 6f),
            new Spot(new Vector3(-2.83f, 8.60f, 5.32f), new Vector3(0.000f, -0.707f, -0.707f), 6f),
            new Spot(new Vector3(-0.96f, 3.06f, -11.43f), new Vector3(0.000f, -0.866f, -0.500f), 9f),
            new Spot(new Vector3(-2.67f, 11.99f, -7.10f), new Vector3(0.000f, 0.500f, 0.866f), 21f),
            new Spot(new Vector3(-2.20f, 8.06f, 7.06f), new Vector3(0.000f, -0.866f, 0.500f), 6f),
            new Spot(new Vector3(-5.70f, 10.94f, 4.55f), new Vector3(0.000f, 0.866f, 0.500f), 12f),
            new Spot(new Vector3(-6.22f, 8.95f, 6.48f), new Vector3(0.000f, 0.500f, 0.866f), 12f),
            new Spot(new Vector3(0.84f, -0.12f, 6.92f), new Vector3(0.000f, -0.866f, -0.500f), 6f),
            new Spot(new Vector3(2.44f, 0.21f, 6.09f), new Vector3(0.000f, -0.966f, -0.259f), 6f),
            new Spot(new Vector3(0.40f, 6.92f, -10.70f), new Vector3(0.000f, 0.259f, -0.966f), 12f),
            new Spot(new Vector3(-2.63f, 11.60f, -7.27f), new Vector3(0.000f, 0f, 1.000f), 18f),
            new Spot(new Vector3(12.83f, 7.67f, 7.77f), new Vector3(0.000f, 0.259f, 0.966f), 12f),
            new Spot(new Vector3(-0.42f, 4.72f, -11.44f), new Vector3(0.000f, -0.500f, -0.866f), 6f),
            new Spot(new Vector3(-0.44f, 0.99f, -7.35f), new Vector3(0.000f, -0.259f, 0.966f), 6f),
            new Spot(new Vector3(-2.14f, 8.19f, 7.09f), new Vector3(0.000f, -0.966f, 0.259f), 6f),
            new Spot(new Vector3(-0.22f, 1.73f, -7.94f), new Vector3(0.000f, 0.966f, -0.259f), 6f),
            new Spot(new Vector3(-0.27f, 7.99f, 8.33f), new Vector3(0.000f, -1.000f, 0.000f), 12f),
            new Spot(new Vector3(15.51f, -0.24f, -5.97f), new Vector3(0.000f, -0.966f, 0.259f), 6f),
            new Spot(new Vector3(-9.62f, 10.51f, 4.72f), new Vector3(0.000f, -0.966f, -0.259f), 6f),
            new Spot(new Vector3(11.38f, 13.19f, 5.00f), new Vector3(0.000f, 0.500f, 0.866f), 6f),
            new Spot(new Vector3(14.98f, -0.38f, -7.92f), new Vector3(0.000f, -0.707f, -0.707f), 9f),
            new Spot(new Vector3(11.10f, 13.36f, 3.64f), new Vector3(0.000f, 0.707f, 0.707f), 6f),
            new Spot(new Vector3(9.66f, 3.12f, 6.72f), new Vector3(0.000f, 0.966f, 0.259f), 6f),
            new Spot(new Vector3(11.70f, 11.23f, 6.02f), new Vector3(0.000f, 0.259f, 0.966f), 18f),
            new Spot(new Vector3(-4.95f, 1.33f, -6.14f), new Vector3(0.000f, 0.707f, 0.707f), 15f),
            new Spot(new Vector3(-2.41f, 9.09f, 5.39f), new Vector3(0.000f, -0.259f, -0.966f), 18f),
            new Spot(new Vector3(15.91f, -0.53f, 1.57f), new Vector3(0.000f, -0.966f, 0.259f), 6f),
            new Spot(new Vector3(0.54f, -0.48f, 9.85f), new Vector3(0.000f, -0.707f, 0.707f), 6f),
            new Spot(new Vector3(-2.58f, 8.17f, 6.15f), new Vector3(0.000f, -0.866f, -0.500f), 6f),
            new Spot(new Vector3(0.79f, -0.49f, 9.14f), new Vector3(0.000f, -0.707f, 0.707f), 6f),
        };

        /// <summary>절벽 고원(CE_CliffPlateau): 땅에서 1단으로 두 곳.</summary>
        public static readonly IReadOnlyList<Spot> PlateauLower = new[]
        {
            new Spot(new Vector3(22.306f, 8.176f, 4.660f), new Vector3(0.966f, 0f, 0.259f), 8f),
            new Spot(new Vector3(11.341f, 7.645f, 12.830f), new Vector3(0.707f, 0f, 0.707f), 8f),
        };

        /// <summary>절벽 고원: 1단에서 2단으로 두 곳.</summary>
        public static readonly IReadOnlyList<Spot> PlateauUpper = new[]
        {
            new Spot(new Vector3(14.005f, 15.753f, -4.269f), new Vector3(0.000f, 0f, -1.000f), 8f),
            new Spot(new Vector3(9.505f, 15.292f, 8.346f), new Vector3(0.000f, 0f, 1.000f), 8f),
        };

        // 프리팹 이름 → 자리. 모래용 프리팹은 같은 모델에 재질만 다르다(IslandClif2는 에셋 이름의 오타 그대로).
        private static readonly Dictionary<string, Spot[]> Rocks = new Dictionary<string, Spot[]>
        {
            { "IslandCliff1", Cliff1 },
            { "IslandCliff1_Sand", Cliff1 },
            { "IslandCliff2", Cliff2 },
            { "IslandClif2_Sand", Cliff2 },
        };

        /// <summary>세운 바위(돌산 기둥)의 자리. 세워 쓰는 것은 IslandCliff1뿐이다.</summary>
        public static bool TryGetUprightRock(string prefabName, out Spot[] spots)
        {
            spots = prefabName == "IslandCliff1" || prefabName == "IslandCliff1_Sand" ? Cliff1Upright : null;
            return spots != null;
        }

        public static bool TryGetRock(string prefabName, out Spot[] spots) => Rocks.TryGetValue(prefabName, out spots);
    }
}
