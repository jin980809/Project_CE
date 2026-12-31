using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine.InputSystem;
#endif

namespace ProjectCE.Features.DayNight
{
    /// <summary>
    /// 개발 환경에서 Shift+T로 낮밤을 바꾼다.
    /// 12-21 피드백: 오른쪽 위 시각 상자와 "밤으로 (T)" 버튼은 로딩·아웃게임 화면에도 떠서 지웠다. 시각은 미니맵 위 해·달이 보여 준다.
    /// </summary>
    public sealed class DayNightToggleUI : MonoBehaviour
    {
        [SerializeField] private DayNightCycle _cycle;
        // 예전 상자 글꼴. 씬·프리팹 참조가 깨지지 않게 칸만 남겨 둔다.
        [SerializeField] private Font _font;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [SerializeField] private Key _switchKey = Key.T;
#endif

        private void Awake()
        {
            if (_cycle == null) _cycle = FindFirstObjectByType<DayNightCycle>();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void Update()
        {
            var keyboard = Keyboard.current;
            // T만으로는 실수로 눌러 모두의 시간이 바뀌었다(12-31 테스트). Shift와 함께 눌러야 한다.
            // 시설을 놓는 중에는 T가 판자 눕히기·세우기라 낮밤을 바꾸지 않는다(12-10).
            if (_cycle != null && keyboard != null && keyboard.shiftKey.isPressed && !ProjectCE.Core.PlayerFocus.Placing && !ProjectCE.Core.PlayerFocus.Typing && keyboard[_switchKey].wasPressedThisFrame) _cycle.ToggleDayNight();
        }
#endif
    }
}
