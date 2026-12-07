using System;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 섬의 하루 시계(기획서 7-1, 기능 B-03·E-01: 낮 10분 + 밤 7분 = 17분, 날짜는 끝없이 이어짐).
    /// 낮밤 기능(DayNightCycle)이 매 프레임 Advance로 시간을 흘리고, 다른 기능(불·밤 생물·HUD·채집물 재생성)은 읽거나 이벤트를 듣기만 합니다.
    /// 낮밤 기능이 없는 씬에서는 늘 한낮입니다.
    ///
    /// 네트워크: 시간의 기준은 호스트입니다. 호스트가 아닌 참가자는 IsAuthority가 false가 되고,
    /// 네트워크 쪽(NetworkWorldClock)이 호스트 시간을 받아 Sync로 맞춥니다. 참가자도 그 사이에는 스스로 시간을 흘려 화면이 끊기지 않게 합니다.
    /// 이벤트는 모든 컴퓨터에서 한 번씩 발생합니다. 게임 상태를 바꾸는 일(재생성, 저장)은 듣는 쪽에서 IsAuthority를 확인하고 호스트에서만 합니다.
    /// </summary>
    public static class WorldClock
    {
        public const float DaySeconds = 600, NightSeconds = 420, CycleSeconds = DaySeconds + NightSeconds;

        // 참가자가 호스트 시간과 이보다 적게 어긋나면 그대로 둡니다(매번 맞추면 해·달이 떨립니다).
        private const float SyncTolerance = .5f;

        // 같은 날의 아침·밤 이벤트를 두 번 보내지 않으려고 마지막으로 보낸 날을 기억합니다.
        // 참가자가 날짜 경계에서 호스트 시간으로 살짝 되돌아갔다가 다시 넘어가도 이벤트는 한 번만 갑니다.
        private static int _lastMorningDay, _lastNightDay;

        /// <summary>며칠째(1부터). 바꿀 때는 Begin·Sync를 씁니다(직접 넣으면 이벤트가 가지 않습니다).</summary>
        public static int Day { get; set; } = 1;

        /// <summary>오늘 아침부터 지난 시간(초, 0 ~ CycleSeconds). 0 = 해 뜸, DaySeconds = 해 짐.</summary>
        public static float Time { get; set; } = DaySeconds * .25f;

        /// <summary>낮밤 기능이 돌고 있는지.</summary>
        public static bool Running { get; set; }

        /// <summary>이 컴퓨터가 시간의 기준인지(싱글·호스트 true, 참가자 false). 참가자에서는 시간 건너뛰기 같은 디버그 조작을 막습니다.</summary>
        public static bool IsAuthority { get; set; } = true;

        public static bool IsNight => Time >= DaySeconds;

        /// <summary>해 질 때까지(낮) 또는 해 뜰 때까지(밤) 남은 시간(초).</summary>
        public static float Left => IsNight ? CycleSeconds - Time : DaySeconds - Time;

        /// <summary>판이 시작된 뒤 지난 섬 시간(초). 일차를 넘어 이어지는 타이머(부패, 재생성)에 씁니다.</summary>
        public static double TotalSeconds => (Day - 1) * (double)CycleSeconds + Time;

        /// <summary>아침(해 뜸)이 되면 그날 일차와 함께. 판 시작이 낮이면 시작할 때도 한 번 옵니다.</summary>
        public static event Action<int> MorningStarted;

        /// <summary>밤(해 짐)이 되면 그날 일차와 함께. 판 시작이 밤이면 시작할 때도 한 번 옵니다.</summary>
        public static event Action<int> NightStarted;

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

        /// <summary>판을 시작합니다. 지금 시각에 맞는 이벤트(아침 또는 밤)를 한 번 보냅니다.</summary>
        public static void Begin(int day, float time)
        {
            _lastMorningDay = _lastNightDay = 0;
            Day = Mathf.Max(1, day);
            Time = Mathf.Clamp(time, 0, CycleSeconds - .001f);
            Running = true;
            RaisePending();
        }

        /// <summary>시간을 seconds만큼 흘립니다. 해 짐·해 뜸을 지나면 이벤트를 보냅니다(한 번에 여러 날을 넘어도 날마다).</summary>
        public static void Advance(float seconds)
        {
            if (seconds <= 0) return;
            float time = Time + seconds;
            while (true)
            {
                if (Time < DaySeconds && time >= DaySeconds)
                {
                    Time = DaySeconds;
                    RaisePending();
                }
                if (time < CycleSeconds) break;
                time -= CycleSeconds;
                Day++;
                Time = 0;
                RaisePending();
            }
            Time = time;
            RaisePending();
        }

        /// <summary>
        /// 다른 시각으로 바로 옮깁니다(참가자가 호스트 시간을 받을 때, 디버그 시간 건너뛰기).
        /// 앞으로 옮기면 그 사이 지난 아침·밤 이벤트를 보내고, 뒤로 옮기면 이벤트를 보내지 않습니다.
        /// 저장본을 불러와 날짜를 되돌릴 때는 Begin을 씁니다(그 아침 이벤트를 다시 보내야 하므로).
        /// </summary>
        public static void Sync(int day, float time)
        {
            day = Mathf.Max(1, day);
            time = Mathf.Clamp(time, 0, CycleSeconds - .001f);
            double target = (day - 1) * (double)CycleSeconds + time;
            double delta = target - TotalSeconds;
            if (Math.Abs(delta) < SyncTolerance) return;
            if (delta > 0 && delta < CycleSeconds * 2)
            {
                Advance((float)delta);
                return;
            }
            Day = day;
            Time = time;
            RaisePending();
        }

        // 지금 날짜·시각까지 아직 보내지 않은 아침·밤 이벤트를 보냅니다.
        private static void RaisePending()
        {
            if (!Running) return;
            if (_lastMorningDay < Day && !IsNight)
            {
                _lastMorningDay = Day;
                MorningStarted?.Invoke(Day);
            }
            if (_lastNightDay < Day && IsNight)
            {
                // 밤으로 바로 건너뛴 날은 아침 이벤트도 건너뜁니다(그날 아침은 이미 지났으므로).
                _lastMorningDay = Day;
                _lastNightDay = Day;
                NightStarted?.Invoke(Day);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Day = 1;
            Time = DaySeconds * .25f;
            Running = false;
            IsAuthority = true;
            _lastMorningDay = _lastNightDay = 0;
            MorningStarted = null;
            NightStarted = null;
        }
    }
}
