using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>채집 안내와 나무 베기·제작 진행 바를 그립니다. 재료 개수·가방 전체와 제작은 InventoryWindow(Tab)가 보여 줍니다.</summary>
    public class InventoryHud : MonoBehaviour
    {
        [SerializeField] private PlayerInventory _inventory;
        [SerializeField] private ResourceGatherer _gatherer;
        [SerializeField] private Font _font;
        private static readonly Color Accent = new Color(.93f, .76f, .42f, 1);
        private Crafter _crafter;
        private ShovelDigger _digger;
        private GUIStyle _label;

        private float Scale => Mathf.Clamp(Screen.width / 1280f, .6f, 1.5f);

        private void Awake() => _crafter = GetComponent<Crafter>();

        private void OnGUI()
        {
            if (_inventory == null || Event.current.type != EventType.Repaint) return;
            if (_label == null)
            {
                _label = new GUIStyle(GUI.skin.label) { font = _font, alignment = TextAnchor.MiddleCenter };
                _label.normal.textColor = Color.white;
            }
            float s = Scale;
            _label.fontSize = Mathf.RoundToInt(16 * s);

            float centerY = Screen.height * .5f + 90 * s;
            // 제작 중이면 가방 창을 닫아도 진행 바가 보이게 한다.
            if (_crafter == null) _crafter = GetComponent<Crafter>();
            if (_crafter != null && _crafter.Current != null)
            {
                float craftBottom = DrawMessage(_crafter.Current.Name + " 만드는 중 " + Mathf.RoundToInt(_crafter.Progress * 100) + "%", centerY, s);
                Rect craftBar = new Rect(Screen.width * .5f - 120 * s, craftBottom + 6 * s, 240 * s, 10 * s);
                Draw(craftBar, new Color(.17f, .21f, .2f, 1));
                Draw(new Rect(craftBar.x, craftBar.y, craftBar.width * _crafter.Progress, craftBar.height), Accent);
                return;
            }
            if (PlayerFocus.CursorWanted) return;
            if (_digger == null) _digger = _gatherer != null ? _gatherer.GetComponent<ShovelDigger>() : GetComponent<ShovelDigger>();
            bool digging = _digger != null && _digger.Digging;
            // 땅을 파는 중이면 삽 안내가 먼저, 아니면 채집 → 제작 → 삽(들고 있을 때) 순서.
            string prompt = digging ? _digger.Prompt : _gatherer != null ? _gatherer.Prompt : null;
            if (string.IsNullOrEmpty(prompt) && _crafter != null) prompt = _crafter.Message;
            if (string.IsNullOrEmpty(prompt) && _digger != null) prompt = _digger.Prompt;
            float bottom = centerY + 30 * s;
            if (!string.IsNullOrEmpty(prompt)) bottom = DrawMessage(prompt, centerY, s);
            var tree = _gatherer != null ? _gatherer.Chopping : null;
            if (tree == null && !digging) return;
            float progress = digging ? _digger.Progress : _gatherer.ChopProgress;
            Rect bar = new Rect(Screen.width * .5f - 120 * s, bottom + 6 * s, 240 * s, 10 * s);
            Draw(bar, new Color(.17f, .21f, .2f, 1));
            Draw(new Rect(bar.x, bar.y, bar.width * progress, bar.height), Accent);
            // 나무·통나무·바위는 찍는 횟수만큼 칸을 나눠, 한 번 찍을 때마다 한 칸씩 찬다(12-15). 맨손이면 칸이 2배(12-21).
            int segments = digging ? 0 : _gatherer.ChopSegments;
            if (segments > 1 && segments <= 32)
            {
                float gap = Mathf.Max(1f, 2f * s);
                for (int i = 1; i < segments; i++)
                    Draw(new Rect(bar.x + bar.width * i / segments - gap * .5f, bar.y, gap, bar.height), new Color(.03f, .04f, .04f, 1));
            }
        }

        // 배경과 글자를 가운데에 그리고 아래쪽 y를 돌려준다. 폭이 고정이면 긴 안내가 두 줄로 넘어가 위아래가 잘리므로 글자 길이에 맞춘다.
        // 화면보다 길 때만 줄을 바꾸고 그만큼 높인다(아래 진행 바도 밀려 내려감).
        private float DrawMessage(string text, float y, float s)
        {
            var content = new GUIContent(text);
            _label.wordWrap = false;
            float width = Mathf.Max(340 * s, Mathf.Ceil(_label.CalcSize(content).x) + 24 * s);
            float height = 30 * s;
            float widest = Screen.width - 40 * s;
            if (width > widest)
            {
                width = widest;
                _label.wordWrap = true;
                height = Mathf.Max(height, _label.CalcHeight(content, width) + 8 * s);
            }
            var box = new Rect((Screen.width - width) * .5f, y, width, height);
            Draw(box, new Color(.03f, .04f, .04f, .75f));
            GUI.Label(box, content, _label);
            return y + height;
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
