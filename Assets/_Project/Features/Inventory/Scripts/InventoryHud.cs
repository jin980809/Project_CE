using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>왼쪽 위 재료 개수, 재료 줍기 안내와 나무 베기 진행 바를 그립니다. 전체 목록은 InventoryWindow(Tab)가 보여 줍니다.</summary>
    public class InventoryHud : MonoBehaviour
    {
        [SerializeField] private PlayerInventory _inventory;
        [SerializeField] private ResourceGatherer _gatherer;
        [SerializeField] private Font _font;
        private static readonly Color PanelColor = new Color(.055f, .075f, .075f, .88f);
        private static readonly Color Accent = new Color(.93f, .76f, .42f, 1);
        private readonly string[] _lines = new string[PlayerInventory.Types.Count];
        private GUIStyle _label;
        private GUIStyle _left;
        private bool _dirty = true;

        private float Scale => Mathf.Clamp(Screen.width / 1280f, .6f, 1.5f);

        private void OnEnable()
        {
            if (_inventory != null) _inventory.Changed += MarkDirty;
        }

        private void OnDisable()
        {
            if (_inventory != null) _inventory.Changed -= MarkDirty;
        }

        private void MarkDirty() => _dirty = true;

        private void OnGUI()
        {
            if (_inventory == null) return;
            if (_label == null)
            {
                _label = new GUIStyle(GUI.skin.label) { font = _font, alignment = TextAnchor.MiddleCenter };
                _label.normal.textColor = Color.white;
                _left = new GUIStyle(_label) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold };
            }
            if (_dirty)
            {
                // 개수가 바뀔 때만 문자열을 다시 만들어 OnGUI 할당을 줄입니다.
                var types = PlayerInventory.Types;
                for (int i = 0; i < types.Count && i < _lines.Length; i++)
                    _lines[i] = ResourceTypeNames.Korean(types[i]) + "   " + _inventory.Get(types[i]);
                _dirty = false;
            }
            float s = Scale;
            _label.fontSize = Mathf.RoundToInt(16 * s);
            _left.fontSize = Mathf.RoundToInt(17 * s);

            Rect panel = new Rect(16 * s, 16 * s, 150 * s, (14 + _lines.Length * 28) * s);
            Draw(panel, PanelColor);
            for (int i = 0; i < _lines.Length; i++)
                GUI.Label(new Rect(panel.x + 14 * s, panel.y + (7 + i * 28) * s, 130 * s, 28 * s), _lines[i], _left);
#if UNITY_EDITOR
            GUI.Label(new Rect(panel.x, panel.yMax + 2 * s, 220 * s, 22 * s), "F9  재료 +20 (에디터 테스트)", _left);
#endif

            if (_gatherer == null) return;
            string prompt = _gatherer.Prompt;
            float centerY = Screen.height * .5f + 90 * s;
            if (!string.IsNullOrEmpty(prompt))
            {
                Rect box = new Rect(Screen.width * .5f - 170 * s, centerY, 340 * s, 30 * s);
                Draw(box, new Color(.03f, .04f, .04f, .75f));
                GUI.Label(box, prompt, _label);
            }
            var tree = _gatherer.Chopping;
            if (tree == null) return;
            Rect bar = new Rect(Screen.width * .5f - 120 * s, centerY + 36 * s, 240 * s, 10 * s);
            Draw(bar, new Color(.17f, .21f, .2f, 1));
            Draw(new Rect(bar.x, bar.y, bar.width * tree.ChopProgress, bar.height), Accent);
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
