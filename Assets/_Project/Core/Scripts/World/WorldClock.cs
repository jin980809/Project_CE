using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 섬의 하루 시계(낮·밤 길이는 DayPhase 표, 지금은 낮 10분 + 밤 7분 = 17분. 날짜는 끝없이 이어짐).
    /// 낮밤 기능이 매 프레임 적고, 다른 기능(불·밤 생물·HUD)은 읽기만 합니다. 낮밤 기능이 없는 씬에서는 늘 한낮입니다.
    /// </summary>
    public static class WorldClock
    {
        // 낮·밤 길이는 기획 DayPhase 표(7001 낮, 7002 밤)에서 읽는다. 표가 바뀌면 코드 수정 없이 따라간다.
        public static float DaySeconds => Tables.DayPhase[7001].DurationSeconds;
        public static float NightSeconds => Tables.DayPhase[7002].DurationSeconds;
        public static float CycleSeconds => DaySeconds + NightSeconds;

        /// <summary>며칠째(1부터).</summary>
        public static int Day { get; set; } = 1;

        /// <summary>오늘 아침부터 지난 시간(초, 0 ~ CycleSeconds). 0 = 해 뜸, DaySeconds = 해 짐.</summary>
        public static float Time { get; set; } = DaySeconds * .25f;

        /// <summary>낮밤 기능이 돌고 있는지.</summary>
        public static bool Running { get; set; }

        public static bool IsNight => Time >= DaySeconds;

        /// <summary>해 질 때까지(낮) 또는 해 뜰 때까지(밤) 남은 시간(초).</summary>
        public static float Left => IsNight ? CycleSeconds - Time : DaySeconds - Time;

        /// <summary>어두운 정도 0(한낮) ~ 1(한밤). 해 지기 전 1분부터 어두워지기 시작해 해 지고 30초 뒤 가장 어둡고, 해 뜨기 전 1분 동안 밝아집니다.</summary>
        public static float Darkness
        {
            get
            {
                if (!Running) return 0;
                const float Fade = 60;
                if (Time < DaySeconds - Fade) return 0;
                if (Time < DaySeconds + Fade * .5f) return Mathf.InverseLerp(DaySeconds - Fade, DaySeconds + Fade * .5f, Time);
                if (Time < CycleSeconds - Fade) return 1;
                return 1 - Mathf.InverseLerp(CycleSeconds - Fade, CycleSeconds, Time);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Day = 1;
            Time = DaySeconds * .25f;
            Running = false;
        }
    }
}
