using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// Tab(또는 I)으로 여닫는 인벤토리 창. 장면에 있는 IInventorySection(재료, 식량·사냥감 등)을 모두 모아 칸별로 보여 줍니다.
    /// 보기 전용이라 커서를 풀지 않고, 창이 열려 있어도 움직일 수 있습니다.
    /// </summary>
    public class InventoryWindow : MonoBehaviour
    {
        [SerializeField] private Font _font;
        // 목록을 다시 모으는 간격(초). 매 프레임 문자열을 만들지 않으려고 둡니다.
        [SerializeField, Min(.05f)] private float _refreshSeconds = .2f;
        private static readonly Color PanelColor = new Color(.055f, .075f, .075f, .92f);
        private static readonly Color HeaderColor = new Color(.11f, .14f, .13f, 1);
        private static readonly Color Accent = new Color(.93f, .76f, .42f, 1);
        private static readonly Color Muted = new Color(1, 1, 1, .45f);

        private sealed class Section
        {
            public IInventorySection Source;
            public string Title;
            public readonly List<InventoryLine> Lines = new List<InventoryLine>();
        }

        private readonly List<Section> _sections = new List<Section>();
        private GUIStyle _big, _title, _name, _value, _muted, _footer;
        private float _nextRefresh;

        public bool IsOpen { get; private set; }

        private float Scale => Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && (keyboard.tabKey.wasPressedThisFrame || keyboard.iKey.wasPressedThisFrame))
                SetOpen(!IsOpen);
            if (keyboard != null && IsOpen && keyboard.escapeKey.wasPressedThisFrame) SetOpen(false);
            if (IsOpen && Time.unscaledTime >= _nextRefresh) Refresh();
        }

        private void SetOpen(bool open)
        {
            IsOpen = open;
            if (!open) return;
            FindSections();
            Refresh();
        }

        // 여는 순간 한 번만 찾습니다(사냥 쪽은 Start 뒤에 생기므로 Awake에서 찾으면 놓칠 수 있습니다).
        private void FindSections()
        {
            _sections.Clear();
            foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                if (behaviour is IInventorySection source && behaviour.isActiveAndEnabled)
                    _sections.Add(new Section { Source = source });
            _sections.Sort((a, b) => a.Source.Order.CompareTo(b.Source.Order));
        }

        private void Refresh()
        {
            _nextRefresh = Time.unscaledTime + _refreshSeconds;
            foreach (var section in _sections)
            {
                section.Lines.Clear();
                section.Title = section.Source.Title;
                section.Source.Fill(section.Lines);
            }
        }

        private void OnGUI()
        {
            if (!IsOpen) return;
            if (_title == null)
            {
                _title = new GUIStyle(GUI.skin.label) { font = _font, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
                _title.normal.textColor = Accent;
                _name = new GUIStyle(GUI.skin.label) { font = _font, alignment = TextAnchor.MiddleLeft };
                _name.normal.textColor = Color.white;
                _value = new GUIStyle(_name) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold };
                _footer = new GUIStyle(_name) { alignment = TextAnchor.MiddleCenter };
                _footer.normal.textColor = Muted;
                _muted = new GUIStyle(_name);
                _big = new GUIStyle(_title) { alignment = TextAnchor.MiddleCenter };
            }
            float s = Scale;
            _title.fontSize = Mathf.RoundToInt(18 * s);
            _name.fontSize = _value.fontSize = Mathf.RoundToInt(16 * s);
            _footer.fontSize = Mathf.RoundToInt(13 * s);
            _muted.fontSize = _name.fontSize;
            _big.fontSize = Mathf.RoundToInt(22 * s);

            float row = 26 * s, header = 34 * s, pad = 16 * s, width = 380 * s;
            float height = pad * 2 + 40 * s + 24 * s;
            foreach (var section in _sections) height += header + Mathf.Max(1, section.Lines.Count) * row + 8 * s;
            height = Mathf.Min(height, Screen.height - 40 * s);
            var panel = new Rect((Screen.width - width) * .5f, (Screen.height - height) * .5f, width, height);
            Draw(panel, PanelColor);

            float x = panel.x + pad, inner = width - pad * 2, y = panel.y + pad;
            GUI.Label(new Rect(x, y, inner, 32 * s), "인벤토리", _big);
            y += 40 * s;

            if (_sections.Count == 0)
            {
                GUI.Label(new Rect(x, y, inner, row), "보여 줄 물건이 없습니다", _footer);
                y += row;
            }
            foreach (var section in _sections)
            {
                if (y > panel.yMax - pad - 24 * s) break;
                Draw(new Rect(x, y, inner, header - 6 * s), HeaderColor);
                GUI.Label(new Rect(x + 10 * s, y, inner - 20 * s, header - 6 * s), section.Title, _title);
                y += header;
                if (section.Lines.Count == 0)
                {
                    GUI.Label(new Rect(x + 10 * s, y, inner - 20 * s, row), "없음", _muted);
                    y += row;
                }
                foreach (var line in section.Lines)
                {
                    GUI.Label(new Rect(x + 10 * s, y, inner - 20 * s, row), line.Name, _name);
                    GUI.Label(new Rect(x + 10 * s, y, inner - 20 * s, row), line.Value, _value);
                    y += row;
                }
                y += 8 * s;
            }
            GUI.Label(new Rect(panel.x, panel.yMax - pad - 20 * s, width, 20 * s), "Tab / I  닫기", _footer);
        }

        private static void Draw(Rect rect, Color color)
        {
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
