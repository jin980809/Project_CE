using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 퀵슬롯 5칸(기획서 7-3, 화면 아래 가운데, 숫자키 1~5). 칸에 도구 종류를 넣어 두고 숫자키로 손에 든다.
    /// - 같은 숫자를 다시 누르면 넣고 맨손이 된다. 손에는 한 번에 하나만 든다.
    /// - 손에 들 수 있는 것(돌도끼·돌곡괭이·돌망치·활)을 처음 얻으면 빈 칸에 자동으로 들어간다.
    /// - 가방 창에서 칸에 커서를 올리고 숫자키를 누르면 그 퀵슬롯에 넣는다(바꾸기).
    /// - 칸은 종류만 기억한다. 가방에 그 물건이 없으면 흐리게 보이고 들 수 없다(죽어서 잃었을 때 등).
    /// - 음식도 넣을 수 있다(가방 창에서 넣기). 음식 칸의 숫자를 누르면 손에 들지 않고 바로 1개 먹는다.
    /// - 횃불(F)을 들고 있는 동안은 도구·활을 들 수 없다(F로 횃불을 넣어야 함). 음식은 먹을 수 있다.
    /// 칼+방패, 삽, 건설 재료(나무판자 등)도 나중에 같은 칸에 들어간다.
    /// </summary>
    public class Quickbar : MonoBehaviour, IHeldItem
    {
        public const int Count = 5;
        [SerializeField] private Font _font;
        private static readonly Color PanelColor = new Color(.055f, .075f, .075f, .82f);
        private static readonly Color Accent = new Color(.93f, .76f, .42f, 1);
        private static readonly string[] Numbers = { "1", "2", "3", "4", "5" };
        private readonly ResourceType?[] _slots = new ResourceType?[Count];
        private PlayerInventory _inventory;
        private IEater _eater;
        private int _selected = -1;
        private GUIStyle _number, _name, _count, _note;
        private string _message;
        private float _messageUntil;

        public int Selected => _selected;
        public ResourceType? SlotType(int index) => _slots[index];

        /// <summary>퀵슬롯에 넣을 수 있는 것: 손에 드는 도구·활과 음식.</summary>
        public static bool CanSlot(ResourceType type) => ResourceTypeNames.IsHoldable(type) || Food.IsFood(type) || Facilities.KindFor(type) != FacilityKind.None;

        private void Awake()
        {
            _inventory = GetComponent<PlayerInventory>();
            _eater = GetComponent<IEater>();
        }

        private void OnEnable()
        {
            if (_inventory != null) _inventory.Changed += AutoFill;
        }

        private void OnDisable()
        {
            if (_inventory != null) _inventory.Changed -= AutoFill;
        }

        private void Start() => AutoFill();

        public bool TryGetHeld(out ResourceType type)
        {
            type = default;
            if (_selected < 0 || _slots[_selected] == null || !Has(_slots[_selected].Value)) return false;
            type = _slots[_selected].Value;
            return true;
        }

        public void PutAway() => _selected = -1;

        /// <summary>type을 index 칸에 넣는다. 다른 칸에 있던 같은 종류는 그 칸과 자리를 바꾼다.</summary>
        public void Assign(int index, ResourceType type)
        {
            if (!CanSlot(type)) return;
            for (int i = 0; i < Count; i++)
                if (i != index && _slots[i] == type) _slots[i] = _slots[index];
            _slots[index] = type;
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            // 가방 창이 열려 있으면 숫자키는 가방 창이 칸 바꾸기에 쓴다. 건설 모드 동안에는 숨는다.
            if (keyboard == null || PlayerFocus.CursorNeeded || PlayerFocus.BuildMenuOpen) return;
            for (int i = 0; i < Count; i++)
            {
                if (!NumberKey(keyboard, i).wasPressedThisFrame) continue;
                if (_slots[i] != null && Food.IsFood(_slots[i].Value))
                {
                    EatFrom(_slots[i].Value);
                    continue;
                }
                if (_slots[i] is ResourceType item && Facilities.KindFor(item) != FacilityKind.None)
                {
                    GetComponent<FacilityPlacement>()?.BeginItem(item);
                    continue;
                }
                if (PlayerFocus.TorchHeld && _slots[i] != null)
                {
                    _message = "횃불을 들고 있어요. F로 횃불을 넣어야 다른 도구를 쓸 수 있어요";
                    _messageUntil = Time.unscaledTime + 2.5f;
                    continue;
                }
                _selected = _selected == i || _slots[i] == null || !Has(_slots[i].Value) ? -1 : i;
            }
            // 횃불을 든 동안은 손이 비어 있지 않다.
            if (PlayerFocus.TorchHeld) _selected = -1;
            // 들고 있던 것을 잃으면(버림·사망) 맨손이 된다.
            if (_selected >= 0 && (_slots[_selected] == null || !Has(_slots[_selected].Value))) _selected = -1;
        }

        public static UnityEngine.InputSystem.Controls.KeyControl NumberKey(Keyboard keyboard, int index)
        {
            switch (index)
            {
                case 0: return keyboard.digit1Key;
                case 1: return keyboard.digit2Key;
                case 2: return keyboard.digit3Key;
                case 3: return keyboard.digit4Key;
                default: return keyboard.digit5Key;
            }
        }

        // 음식 칸: 들지 않고 바로 1개 먹는다. 못 먹으면(다른 동작 중 등) 그대로 둔다.
        private void EatFrom(ResourceType food)
        {
            if (_eater == null || !Has(food) || !_eater.CanEat(food, out _)) return;
            if (_inventory.TrySpend(new[] { new ResourceCost(food, 1) }, null)) _eater.Eat(food);
        }

        private bool Has(ResourceType type) => _inventory != null && _inventory.Get(type) > 0;

        // 가방에 새로 생긴 손에 드는 물건을 빈 칸에 넣는다(이미 칸이 있으면 그대로).
        private void AutoFill()
        {
            if (_inventory == null) return;
            for (int s = 0; s < _inventory.SlotCount; s++)
            {
                var slot = _inventory.GetSlot(s);
                if (slot.Empty || !ResourceTypeNames.IsHoldable(slot.Type) || InBar(slot.Type)) continue;
                for (int i = 0; i < Count; i++)
                {
                    if (_slots[i] != null) continue;
                    _slots[i] = slot.Type;
                    break;
                }
            }
        }

        private bool InBar(ResourceType type)
        {
            foreach (var t in _slots) if (t == type) return true;
            return false;
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || PlayerFocus.BuildMenuOpen) return;
            float s = Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);
            if (_number == null)
            {
                _number = new GUIStyle(GUI.skin.label) { font = _font, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft };
                _name = new GUIStyle(GUI.skin.label) { font = _font, alignment = TextAnchor.LowerCenter };
                _count = new GUIStyle(GUI.skin.label) { font = _font, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperRight };
            }
            _number.fontSize = Mathf.RoundToInt(13 * s);
            _name.fontSize = Mathf.RoundToInt(12 * s);
            _count.fontSize = Mathf.RoundToInt(12 * s);
            float cell = 58 * s, gap = 6 * s, width = Count * cell + (Count - 1) * gap;
            var bar = new Rect((Screen.width - width) * .5f, Screen.height - cell - 16 * s, width, cell);
            if (Time.unscaledTime < _messageUntil && _message != null)
            {
                if (_note == null) _note = new GUIStyle(GUI.skin.label) { font = _font, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                _note.fontSize = Mathf.RoundToInt(15 * s);
                _note.normal.textColor = new Color(1, .75f, .5f);
                GUI.Label(new Rect(0, bar.y - 60 * s, Screen.width, 24 * s), _message, _note);
            }
            Draw(new Rect(bar.x - 6 * s, bar.y - 6 * s, bar.width + 12 * s, bar.height + 12 * s), PanelColor);
            for (int i = 0; i < Count; i++)
            {
                var rect = new Rect(bar.x + i * (cell + gap), bar.y, cell, cell);
                bool selected = i == _selected;
                if (selected) Draw(new Rect(rect.x - 2 * s, rect.y - 2 * s, rect.width + 4 * s, rect.height + 4 * s), Accent);
                Draw(rect, new Color(.13f, .16f, .15f, 1));
                var type = _slots[i];
                bool owned = type != null && Has(type.Value);
                if (type != null)
                {
                    ItemIcons.Draw(new Rect(rect.x + 10 * s, rect.y + 10 * s, rect.width - 20 * s, rect.height - 28 * s), type.Value, owned ? 1f : .35f);
                    _name.normal.textColor = owned ? Color.white : new Color(1, 1, 1, .4f);
                    GUI.Label(new Rect(rect.x, rect.y, rect.width, rect.height - 2 * s), ResourceTypeNames.Korean(type.Value), _name);
                    // 활은 남은 화살 수, 음식은 남은 개수를 보여 준다.
                    if ((type == ResourceType.Bow || Food.IsFood(type.Value)) && owned)
                    {
                        _count.normal.textColor = Color.white;
                        var shown = type == ResourceType.Bow ? ResourceType.Arrow : type.Value;
                        GUI.Label(new Rect(rect.x, rect.y + 2 * s, rect.width - 4 * s, 16 * s), _inventory.Get(shown).ToString(), _count);
                    }
                }
                _number.normal.textColor = selected ? Accent : new Color(1, 1, 1, .7f);
                GUI.Label(new Rect(rect.x + 4 * s, rect.y + 2 * s, 20 * s, 18 * s), Numbers[i], _number);
            }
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
