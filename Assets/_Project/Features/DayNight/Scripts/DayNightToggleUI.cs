using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine.InputSystem;
#endif

namespace ProjectCE.Features.DayNight
{
    /// <summary>게임 시각을 표시하고 개발 환경에서는 낮밤 전환을 제공합니다.</summary>
    public sealed class DayNightToggleUI : MonoBehaviour
    {
        [SerializeField] private DayNightCycle _cycle;
        [SerializeField] private Font _font;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [SerializeField] private Key _switchKey = Key.T;
        private GUIStyle _button;
#endif
        private GUIStyle _box;

        private void Awake()
        {
            if (_cycle == null) _cycle = FindFirstObjectByType<DayNightCycle>();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void Update()
        {
            var keyboard = Keyboard.current;
            // 시설을 놓는 중에는 T가 판자 눕히기·세우기라 낮밤을 바꾸지 않는다(12-10).
            if (_cycle != null && keyboard != null && !ProjectCE.Core.PlayerFocus.Placing && !ProjectCE.Core.PlayerFocus.Typing && keyboard[_switchKey].wasPressedThisFrame) _cycle.ToggleDayNight();
        }

#endif

        private void OnGUI()
        {
            if (_cycle == null) return;
            if (_box == null)
            {
                _box = new GUIStyle(GUI.skin.box) { font = _font, fontSize = 18, alignment = TextAnchor.MiddleCenter };
            }
            const float W = 170f;
            var area = new Rect(Screen.width - W - 16f, 16f, W, 76f);
            GUI.Box(new Rect(area.x, area.y, W, 32f), (_cycle.IsNight ? "밤 " : "낮 ") + _cycle.ClockText, _box);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _button ??= new GUIStyle(GUI.skin.button) { font = _font, fontSize = 16 };
            string label = (_cycle.IsNight ? "낮으로" : "밤으로") + " (" + _switchKey + ")";
            if (GUI.Button(new Rect(area.x, area.y + 38f, W, 34f), label, _button)) _cycle.ToggleDayNight();
#endif
        }
    }
}
