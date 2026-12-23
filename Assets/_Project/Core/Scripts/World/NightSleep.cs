using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 밤에 침대에서 자고 아침으로 넘기기(12-23, 마인크래프트처럼).
    /// - 혼자: 생존자 쪽(IslandField.Bed)이 직접 센다.
    /// - 멀티: 방장(LocalBedSync)이 기절하지 않은 사람이 모두 누웠는지 보고 넘긴다. 그동안 <see cref="Shared"/>가 켜져 있다.
    /// 건너뛴 시간에는 아무것도 흐르지 않는다(포만감·수분·불 연료·굽기 그대로, 시각만 아침).
    /// </summary>
    public static class NightSleep
    {
        /// <summary>모두 누운 뒤 아침이 되기까지(초). 화면이 다 어두워지는 시간보다 조금 길다.</summary>
        public const float SkipSeconds = 4f;

        /// <summary>멀티라서 넘기는 것을 방장이 정한다.</summary>
        public static bool Shared { get; set; }

        /// <summary>이 PC의 생존자가 침대에서 자는 중(밤에 누워 있음).</summary>
        public static bool Mine { get; set; }

        /// <summary>자는 사람 수와, 넘기려면 자야 하는 사람 수(기절한 사람은 뺀다).</summary>
        public static int Asleep { get; set; }
        public static int Needed { get; set; }
        public static bool Everyone => Needed > 0 && Asleep >= Needed;

        /// <summary>화면이 어두운 정도 0~1.</summary>
        public static float Dark { get; set; }

        /// <summary>마지막으로 밤을 넘긴 때(unscaledTime). 늦게 온 옛 시각 메시지를 거르는 데 쓴다.</summary>
        public static float DawnAt { get; private set; } = float.NegativeInfinity;

        /// <summary>시각을 다음 날 아침(해 뜸)으로 옮긴다.</summary>
        public static void Dawn() => Dawn(WorldClock.Day + 1);

        public static void Dawn(int day)
        {
            WorldClock.Day = day;
            WorldClock.Time = 0f;
            DawnAt = Time.unscaledTime;
            Asleep = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Shared = Mine = false;
            Asleep = Needed = 0;
            Dark = 0f;
            DawnAt = float.NegativeInfinity;
        }
    }
}
