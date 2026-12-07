using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.DayNight
{
    /// <summary>
    /// 화면 오른쪽 위에 일차와 시각을 그립니다. (테스트용 IMGUI)
    /// 낮밤은 실시간으로만 흐르고(B-03), 바로 건너뛰는 버튼과 T 키는 에디터·개발 빌드의 디버그용으로만 남겼습니다.
    /// N은 전체 지도 키라서 T로 옮겼습니다. 필드 이름을 바꿔 프리팹에 저장된 예전 값(N)은 쓰지 않습니다.
    /// </summary>
    public sealed class DayNightToggleUI : MonoBehaviour
    {
        [SerializeField] private DayNightCycle _cycle;
        [SerializeField] private Font _font;
        [SerializeField] private Key _switchKey = Key.T;
        private GUIStyle _box, _button;

        // 출시 빌드에서는 시간을 건너뛸 수 없고, 참가자는 호스트 시간을 따르므로 건너뛸 수 없습니다.
        private static bool DebugAllowed => (Application.isEditor || Debug.isDebugBuild) && WorldClock.IsAuthority;

        private void Awake()
        {
            if (_cycle == null) _cycle = FindFirstObjectByType<DayNightCycle>();
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (_cycle != null && DebugAllowed && keyboard != null && keyboard[_switchKey].wasPressedThisFrame) _cycle.ToggleDayNight();
        }

        private void OnGUI()
        {
            if (_cycle == null) return;
            if (_box == null)
            {
                _box = new GUIStyle(GUI.skin.box) { font = _font, fontSize = 18, alignment = TextAnchor.MiddleCenter };
                _button = new GUIStyle(GUI.skin.button) { font = _font, fontSize = 16 };
            }
            const float W = 190f;
            var area = new Rect(Screen.width - W - 16f, 16f, W, 76f);
            GUI.Box(new Rect(area.x, area.y, W, 32f), WorldClock.Day + "일차  " + (_cycle.IsNight ? "밤 " : "낮 ") + _cycle.ClockText, _box);
            if (!DebugAllowed) return;
            string label = (_cycle.IsNight ? "다음 날 아침으로" : "밤으로") + " (" + _switchKey + ")";
            if (GUI.Button(new Rect(area.x, area.y + 38f, W, 34f), label, _button)) _cycle.ToggleDayNight();
        }
    }
}
