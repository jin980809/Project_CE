using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>가축 규칙의 수치와, 지금 섬의 가축 우리(<see cref="ILivestockYard"/>)를 찾는 곳(12-29).</summary>
    public static class Livestock
    {
        /// <summary>한 우리와 섬 전체에 둘 수 있는 가축 수(새끼 포함). 너무 늘어 게임이 느려지지 않게 한다.</summary>
        public const int PerPen = 6, PerIsland = 12;

        /// <summary>같은 종류 둘 이상이 먹이가 있는 우리에서 새끼를 낳기까지와, 새끼가 다 자라기까지의 게임 속 날수.</summary>
        public const float BreedDays = 2f, GrowDays = 2f;

        /// <summary>막 태어난 새끼의 크기(다 자란 몸 = 1).</summary>
        public const float BabyScale = .5f;

        /// <summary>한 마리가 하루에 먹는 먹이 개수.</summary>
        public const float FeedPerDay = .5f;

        /// <summary>우리 밖에서 이만큼(일) 지나면 다시 야생이 된다.</summary>
        public const float StrayDays = 1f;

        public static ILivestockYard Yard { get; set; }

        /// <summary>섬 시계를 날수로. 자고 일어나 시계가 건너뛴 만큼도 지난 것으로 친다.</summary>
        public static float WorldDays => WorldClock.Day + WorldClock.Time / WorldClock.CycleSeconds;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Yard = null;
    }
}
