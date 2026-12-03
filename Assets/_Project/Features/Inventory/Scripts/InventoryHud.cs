using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>왼쪽 위 기본 재료 개수, 채집 안내와 나무 베기·제작 진행 바를 그립니다. 가방 전체와 제작은 InventoryWindow(Tab)가 보여 줍니다.</summary>
    public class InventoryHud : MonoBehaviour
    {
        [SerializeField] private PlayerInventory _inventory;
        [SerializeField] private ResourceGatherer _gatherer;
        [SerializeField] private Font _font;
        private static readonly Color PanelColor = new Color(.055f, .075f, .075f, .88f);
        private static readonly Color Accent = new Color(.93f, .76f, .42f, 1);
        private static readonly ResourceType[] Materials = { ResourceType.Wood, ResourceType.Stone, ResourceType.Cloth, ResourceType.Herb };
        private readonly string[] _lines = new string[Materials.Length];
        private Crafter _crafter;
        private GUIStyle _label;
        private GUIStyle _left;
        private bool _dirty = true;

        private float Scale => Mathf.Clamp(Screen.width / 1280f, .6f, 1.5f);

        private void Awake() => _crafter = GetComponent<Crafter>();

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
                for (int i = 0; i < Materials.Length; i++)
                    _lines[i] = ResourceTypeNames.Korean(Materials[i]) + "   " + _inventory.Get(Materials[i]);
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

            float centerY = Screen.height * .5f + 90 * s;
            // 제작 중이면 가방 창을 닫아도 진행 바가 보이게 한다.
            if (_crafter == null) _crafter = GetComponent<Crafter>();
            if (_crafter != null && _crafter.Current != null)
            {
                Rect box = new Rect(Screen.width * .5f - 170 * s, centerY, 340 * s, 30 * s);
                Draw(box, new Color(.03f, .04f, .04f, .75f));
                GUI.Label(box, _crafter.Current.Name + " 만드는 중 " + Mathf.RoundToInt(_crafter.Progress * 100) + "%", _label);
                Rect craftBar = new Rect(Screen.width * .5f - 120 * s, centerY + 36 * s, 240 * s, 10 * s);
                Draw(craftBar, new Color(.17f, .21f, .2f, 1));
                Draw(new Rect(craftBar.x, craftBar.y, craftBar.width * _crafter.Progress, craftBar.height), Accent);
                return;
            }
            if (_gatherer == null) return;
            string prompt = _gatherer.Prompt;
            if (string.IsNullOrEmpty(prompt) && _crafter != null) prompt = _crafter.Message;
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
