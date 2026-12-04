using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.DayNight
{
    /// <summary>화면 오른쪽 위에 시각과 낮/밤 전환 버튼을 그립니다. T 키로도 바꿉니다. (테스트용 IMGUI)
    /// N은 전체 지도 키라서 T로 옮겼습니다. 필드 이름을 바꿔 프리팹에 저장된 예전 값(N)은 쓰지 않습니다.</summary>
    public sealed class DayNightToggleUI : MonoBehaviour
    {
        [SerializeField] private DayNightCycle _cycle;
        [SerializeField] private Font _font;
        [SerializeField] private Key _switchKey = Key.T;
        private GUIStyle _box, _button;

        private void Awake()
        {
            if (_cycle == null) _cycle = FindFirstObjectByType<DayNightCycle>();
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (_cycle != null && keyboard != null && keyboard[_switchKey].wasPressedThisFrame) _cycle.ToggleDayNight();
        }

        private void OnGUI()
        {
            if (_cycle == null) return;
            if (_box == null)
            {
                _box = new GUIStyle(GUI.skin.box) { font = _font, fontSize = 18, alignment = TextAnchor.MiddleCenter };
                _button = new GUIStyle(GUI.skin.button) { font = _font, fontSize = 16 };
            }
            const float W = 170f;
            var area = new Rect(Screen.width - W - 16f, 16f, W, 76f);
            GUI.Box(new Rect(area.x, area.y, W, 32f), (_cycle.IsNight ? "밤 " : "낮 ") + _cycle.ClockText, _box);
            string label = (_cycle.IsNight ? "낮으로" : "밤으로") + " (" + _switchKey + ")";
            if (GUI.Button(new Rect(area.x, area.y + 38f, W, 34f), label, _button)) _cycle.ToggleDayNight();
        }
    }
}
