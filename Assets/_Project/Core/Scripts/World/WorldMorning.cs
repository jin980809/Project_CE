using System;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 밤이 지나 아침이 된 순간을 한 번 알린다(12-28 상한 음식). 침대에서 자고 넘긴 밤도 같다.
    /// 저장본을 되살리거나 늦게 들어와 날짜가 건너뛴 것은 아침으로 치지 않는다. 밤에서 바로 다음 날 낮으로 넘어간 때만이다.
    ///
    /// 낮밤 기능이 시각을 바꾼 뒤 매 프레임 <see cref="Tick"/>을 부른다. 아침 저장도 저장하기 직전에 부른다:
    /// 두 Update 중 무엇이 먼저 돌든 아침에 바뀌는 것이 모두 바뀐 뒤의 섬이 저장되게 하려고.
    /// </summary>
    public static class WorldMorning
    {
        public static event Action Came;

        private static bool _known, _wasNight;
        private static int _lastDay;

        public static void Tick()
        {
            bool night = WorldClock.IsNight;
            int day = WorldClock.Day;
            bool came = _known && _wasNight && !night && day == _lastDay + 1;
            _known = true;
            _wasNight = night;
            _lastDay = day;
            if (came) Came?.Invoke();
        }

        /// <summary>섬이 새로 열렸다. 앞 섬의 밤에서 이어진 것으로 보지 않게 잊는다.</summary>
        public static void Forget() => _known = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Came = null;
            _known = false;
        }
    }
}
