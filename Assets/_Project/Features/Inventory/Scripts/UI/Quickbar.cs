using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 퀵슬롯 10칸(인게임 시안 13, 화면 아래 가운데). 12-08부터 바로가기가 아니라 가방(PlayerInventory)의 앞쪽 칸 자체다.
    /// - 새로 얻은 아이템은 같은 아이템 칸 → 퀵슬롯 빈 칸(1번부터) → 가방 순서로 들어간다(PlayerInventory.Add).
    /// - 숫자키 1~0이나 마우스 휠로 그 칸을 고른다(들기만 한다). 빈 칸을 고르면 맨손. 같은 숫자를 다시 누르면 선택 해제(맨손).
    ///   휠은 빈 칸도 들르며 1~0을 돈다. X를 누르면 선택을 풀고 맨손(12-08).
    /// - 모든 아이템을 넣고 들 수 있다. 다 써서 0개가 되면 칸은 비고 선택은 그대로라 맨손이 된다.
    /// - 든 채로 좌클릭: 플레이어의 IHeldItemUse(모닥불에 넣기·치료·물 뜨기 등)가 먼저, 아무도 안 쓰면 먹기·마시기·설치.
    ///   도끼·곡괭이·망치·활·칼은 채집·사냥 쪽이 좌클릭을 직접 쓰므로 여기서는 아무것도 하지 않는다.
    /// - 횃불을 들면 불이 붙는다(사냥 쪽 IslandField가 TryGetHeld로 본다). 좌클릭으로 땅에 세우거나 벽에 건다.
    /// - 가방 창이 열려 있을 때는 숫자키·휠·좌클릭을 쓰지 않는다(칸 드래그·옮기기는 InventoryWindow가 한다).
    /// 손에 든 모양과 몸에 붙는 도구는 HeldItemView가 그린다.
    /// </summary>
    public class Quickbar : MonoBehaviour, IHeldItem
    {
        public const int Count = PlayerInventory.QuickCount;
        // 안내 문구를 다시 만드는 간격(초). 매 프레임 문자열을 만들지 않으려고 둔다.
        [SerializeField, Min(.05f)] private float _hintSeconds = .15f;
        private static readonly Color Accent = GameUi.Gold;
        private static readonly string[] Numbers = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0" };
        private PlayerInventory _inventory;
        private IEater _eater;
        private FacilityPlacement _placement;
        private readonly List<IHeldItemUse> _uses = new List<IHeldItemUse>();
        private int _selected = -1;
        private GUIStyle _number, _name, _count;
        private string _hint;
        private float _nextHint;

        public int Selected => _selected;
        public ResourceType? SlotType(int index)
        {
            if (_inventory == null) return null;
            var slot = _inventory.GetSlot(index);
            return slot.Empty ? (ResourceType?)null : slot.Type;
        }

        /// <summary>퀵슬롯에는 모든 아이템을 넣을 수 있다(12-08).</summary>
        public static bool CanSlot(ResourceType type) => true;

        // 좌클릭을 채집·사냥 쪽이 직접 쓰는 도구(여기서는 들기만).
        public static bool UsedByOthers(ResourceType type) =>
            ResourceTypeNames.IsAxe(type) || type == ResourceType.StonePickaxe
            || ResourceTypeNames.IsKnife(type) || type == ResourceType.Bow || type == ResourceType.Spear || type == ResourceType.FishingRod
            || type == ResourceType.Shovel || type == ResourceType.Hoe || type == ResourceType.Lasso;

        private void Awake()
        {
            _inventory = GetComponent<PlayerInventory>();
            _eater = GetComponent<IEater>();
            _placement = GetComponent<FacilityPlacement>();
            if (GetComponent<HeldItemView>() == null) gameObject.AddComponent<HeldItemView>();
            // 든 도구의 내구도(12-14).
            if (GetComponent<HeldItemWear>() == null) gameObject.AddComponent<HeldItemWear>();
            // 삽 들고 좌클릭 = 땅 파기(12-10).
            if (GetComponent<ShovelDigger>() == null) gameObject.AddComponent<ShovelDigger>();
            // 농사·목축(12-29): 밭 갈기, 심기·물 주기·거두기, 올가미, 들작물 채우기.
            if (GetComponent<Farming.HoeTiller>() == null) gameObject.AddComponent<Farming.HoeTiller>();
            if (GetComponent<Farming.FarmHands>() == null) gameObject.AddComponent<Farming.FarmHands>();
            if (GetComponent<Farming.LassoThrower>() == null) gameObject.AddComponent<Farming.LassoThrower>();
            if (GetComponent<Farming.FarmKeeper>() == null) gameObject.AddComponent<Farming.FarmKeeper>();
        }

        private void Start()
        {
            // 사냥 쪽 작업자는 시작 뒤에 붙을 수 있어 여기서 모은다.
            _uses.Clear();
            GetComponents(_uses);
        }

        public bool TryGetHeld(out ResourceType type)
        {
            type = default;
            if (_selected < 0 || _inventory == null) return false;
            var slot = _inventory.GetSlot(_selected);
            if (slot.Empty) return false;
            type = slot.Type;
            return true;
        }

        public void PutAway() => _selected = -1;

        /// <summary>
        /// 가방의 index 칸을 손에 든다(가방 창 "손에 들기"). 퀵슬롯 칸이면 그 칸을 고르고, 가방 칸이면
        /// 빈 퀵슬롯(없으면 지금 든 칸, 그것도 없으면 1번)과 자리를 바꾼 뒤 그 칸을 고른다. 고른 퀵슬롯 번호(0~9)를 돌려준다.
        /// </summary>
        public int Hold(int index)
        {
            if (_inventory == null || _inventory.GetSlot(index).Empty) return -1;
            int quick = index < Count ? index : -1;
            for (int i = 0; i < Count && quick < 0; i++)
                if (_inventory.GetSlot(i).Empty) quick = i;
            if (quick < 0) quick = _selected >= 0 ? _selected : 0;
            if (quick != index) _inventory.Move(index, quick);
            _selected = quick;
            return quick;
        }

        /// <summary>가방의 index 칸을 퀵슬롯 quick 칸(0~9)으로 옮긴다. 원래 있던 것은 그 자리와 바꾼다.</summary>
        public void Assign(int quick, int index)
        {
            if (_inventory == null || quick < 0 || quick >= Count) return;
            _inventory.Move(index, quick);
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            // 가방 창이 열려 있으면 숫자키는 가방 창이 칸 옮기기에 쓴다. 건설·설치 중에는 바꾸지 않는다.
            // 연료통을 두 손으로 들고 있는 동안은 퀵슬롯 아이템을 들 수 없다(시트 Item 6101 Slot Hand).
            bool free = !PlayerFocus.CursorWanted && !PlayerFocus.HandsFull && !PlayerFocus.Typing;
            if (keyboard != null && free)
                for (int i = 0; i < Count; i++)
                {
                    if (!NumberKey(keyboard, i).wasPressedThisFrame) continue;
                    _selected = _selected == i ? -1 : i;
                }
            // 휠: 아래로 굴리면 다음 칸, 위로 굴리면 앞 칸(빈 칸도 들름, 0번 다음은 1번). 활 조준(우클릭) 중에는 바꾸지 않는다.
            if (mouse != null && free && !mouse.rightButton.isPressed)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (scroll < 0) Cycle(1);
                else if (scroll > 0) Cycle(-1);
            }
            UpdatePlacement(free);
            if (mouse != null && free && !PlayerFocus.LeftClickTaken && mouse.leftButton.wasPressedThisFrame && TryGetHeld(out var held))
                UseHeld(held);
            if (Time.unscaledTime >= _nextHint)
            {
                _nextHint = Time.unscaledTime + _hintSeconds;
                // 사냥 쪽 작업자가 늦게 붙는 씬도 있어 비어 있으면 다시 모은다.
                if (_uses.Count == 0) GetComponents(_uses);
                _hint = free && TryGetHeld(out var type) ? HintFor(type) : null;
            }
        }

        private void Cycle(int step)
        {
            int start = _selected < 0 ? (step > 0 ? -1 : Count) : _selected;
            _selected = ((start + step) % Count + Count) % Count;
        }

        // 든 채 좌클릭. 모닥불·치료·물 뜨기 같은 곳이 먼저, 아니면 먹기·마시기·설치.
        private void UseHeld(ResourceType type)
        {
            if (UsedByOthers(type)) return;
            foreach (var use in _uses)
                if (use != null && use.UseHeld(type)) return;
            if (Food.IsFood(type))
            {
                EatFrom(type);
                return;
            }
            // 미리보기가 떠 있는 설치물은 FacilityPlacement가 좌클릭을 받는다(놓을 수 없는 곳이면 아무것도 하지 않음).
            if (AutoPlaced(type)) return;
            if (Facilities.KindFor(type) != FacilityKind.None)
            {
                if (_placement == null) _placement = GetComponent<FacilityPlacement>();
                _placement?.BeginItem(type);
            }
        }

        // 12-18 사용자(마인크래프트처럼): 설치물을 들면 바로 미리보기가 뜨고, 내려놓거나 다른 것을 들면 사라진다.
        // 정해진 자리에만 놓는 것(사다리)은 그쪽 기능이 따로 고른다.
        private void UpdatePlacement(bool free)
        {
            if (_placement == null) _placement = GetComponent<FacilityPlacement>();
            if (_placement == null || _placement.Installing) return;
            if (!free || !TryGetHeld(out var type) || !AutoPlaced(type))
            {
                if (_placement.Active) _placement.Cancel();
                return;
            }
            if (!_placement.Active || _placement.Item != type) _placement.BeginItem(type);
        }

        private static bool AutoPlaced(ResourceType type) =>
            Facilities.KindFor(type) is var kind && kind != FacilityKind.None && Facilities.TryGet(kind, out var builder) && !(builder is IFacilityFixedSpot);

        // 지금 든 것으로 좌클릭하면 무엇을 하는지(화면 아래 안내). 할 것이 없으면 null.
        private string HintFor(ResourceType type)
        {
            if (UsedByOthers(type)) return null;
            foreach (var use in _uses)
                if (use != null && use.CanUseHeld(type, out var hint)) return hint;
            if (Food.IsFood(type)) return Food.IsDrink(type) ? "[좌클릭 길게] 마시기" : "[좌클릭 길게] 먹기";
            var facility = Facilities.KindFor(type);
            if (facility != FacilityKind.None)
                return Facilities.TryGet(facility, out var builder) && builder is IFacilityFixedSpot spot ? spot.Guide : null; // 미리보기 안내는 FacilityPlacement가 띄운다
            return null;
        }

        public static UnityEngine.InputSystem.Controls.KeyControl NumberKey(Keyboard keyboard, int index)
        {
            switch (index)
            {
                case 0: return keyboard.digit1Key;
                case 1: return keyboard.digit2Key;
                case 2: return keyboard.digit3Key;
                case 3: return keyboard.digit4Key;
                case 4: return keyboard.digit5Key;
                case 5: return keyboard.digit6Key;
                case 6: return keyboard.digit7Key;
                case 7: return keyboard.digit8Key;
                case 8: return keyboard.digit9Key;
                default: return keyboard.digit0Key;
            }
        }

        // 1개 먹기(마시기) 시작한다. 가방에서 빼는 것은 삼키는 순간 생존자 쪽이 한다. 못 먹으면 까닭을 잠깐 보여 준다.
        private void EatFrom(ResourceType food)
        {
            if (_eater == null || _inventory == null || _inventory.Get(food) <= 0) return;
            if (!_eater.CanEat(food, out var reason))
            {
                ShowMessage(reason);
                return;
            }
            _eater.Eat(food);
        }

        internal void ShowMessage(string text)
        {
            // 12-21: 퀵슬롯 알림(부서짐 등)도 다른 알림과 같은 자리·모양(Shared GameNotice).
            GameNotice.Post(text);
        }

        // ---- 그리기. 칸 자리는 가방 창의 드래그 앤 드롭도 같이 쓴다.

        public static float Scale => Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);

        // 12-22: 아래 HUD 줄 맞춤. 판 아래 여백 20(생존 HUD와 같음), 판 안쪽 여백 8(통나무 틀에 칸이 붙지 않게).
        private const float BarBottom = 20, BarPad = 8;

        /// <summary>퀵슬롯 i번 칸의 화면 자리(GUI 좌표).</summary>
        public static Rect SlotRect(int index)
        {
            // 10칸이 체력 상자와 겹치지 않게 칸을 조금 줄였다(12-21).
            float s = Scale, cell = 52 * s, gap = 5 * s, width = Count * cell + (Count - 1) * gap;
            return new Rect((Screen.width - width) * .5f + index * (cell + gap), Screen.height - cell - (BarBottom + BarPad) * s, cell, cell);
        }

        /// <summary>퀵슬롯 판(배경 포함)의 화면 자리.</summary>
        public static Rect BarRect
        {
            get
            {
                float s = Scale;
                Rect first = SlotRect(0), last = SlotRect(Count - 1);
                return new Rect(first.x - BarPad * s, first.y - BarPad * s, last.xMax - first.x + BarPad * 2 * s, first.height + BarPad * 2 * s);
            }
        }

        private void OnGUI()
        {
            if (ProjectCE.Shared.UI.GameUi.Covered || FaintScreen.Active) return;
            if (Event.current.type != EventType.Repaint || PlayerFocus.BuildMenuOpen) return;
            float s = Scale;
            if (_number == null)
            {
                _number = new GUIStyle(GUI.skin.label) { font = GameUi.BoldFont, alignment = TextAnchor.UpperLeft };
                _name = new GUIStyle(GUI.skin.label) { font = GameUi.Font, alignment = TextAnchor.LowerCenter };
                _count = new GUIStyle(GUI.skin.label) { font = GameUi.BoldFont, alignment = TextAnchor.UpperRight };
            }
            _number.fontSize = Mathf.RoundToInt(13 * s);
            _name.fontSize = Mathf.RoundToInt(12 * s);
            _count.fontSize = Mathf.RoundToInt(12 * s);
            var bar = BarRect;
            if (_hint != null && !PlayerFocus.CursorWanted)
            {
                GameUi.HintPrompt("quickbar", new Vector2(Screen.width * .5f, bar.y - 36 * s), _hint, 11);
            }
            // 시안 23: 금색 테두리 상자 안에 움푹한 칸, 고른 칸은 금색 테두리.
            GameUi.Panel(bar);
            HudAreas.Mark(HudAreas.Part.Quickbar, bar);
            for (int i = 0; i < Count; i++)
            {
                var rect = SlotRect(i);
                bool selected = i == _selected;
                // 고른 칸은 리소스의 금테 칸(SlotSelected). 리소스가 없을 때만 금색 테를 따로 두른다.
                GameUi.Well(rect, false, selected);
                if (selected && GameSkin.SlotSelected == null) GameUi.Rounded(new Rect(rect.x - 2 * s, rect.y - 2 * s, rect.width + 4 * s, rect.height + 4 * s), Texture2D.whiteTexture, Accent, 7 * s, 2 * s);
                var slot = _inventory != null ? _inventory.GetSlot(i) : default;
                // 가방 창에서 이 칸을 끌고 있는 동안은 흐리게.
                bool dragged = ItemDrag.IsDragging(ItemDrag.Source.Inventory, i);
                if (!slot.Empty)
                {
                    // 시안 13: 칸에는 그림만 크게, 개수는 오른쪽 아래. 이름을 칸 안에 쓰면 그림을 가려서 고른 칸 이름만 칸 위에 띄운다.
                    ItemIcons.Draw(new Rect(rect.x + 8 * s, rect.y + 9 * s, rect.width - 16 * s, rect.height - 18 * s), slot.Type, dragged ? .3f : 1f, DurabilityBar.Low(slot.Type, slot.Durability) ? DurabilityBar.LowTint : (Color?)null);
                    if (selected && !dragged)
                    {
                        string itemName = ResourceTypeNames.Korean(slot.Type);
                        float w = GameUi.TextWidth(itemName, 11, true) + 16 * s;
                        GameUi.Text(new Rect(rect.center.x - w * .5f, bar.y - 18 * s, w, 16 * s), itemName, 11, GameUi.Paper, TextAnchor.MiddleCenter, true);
                    }
                    // 여러 개 쌓이는 것은 개수, 활은 남은 화살 수.
                    int shown = slot.Type == ResourceType.Bow ? _inventory.Get(ResourceType.Arrow) : _inventory.StackFor(slot.Type) > 1 ? slot.Count : -1;
                    if (shown >= 0)
                    {
                        _count.alignment = TextAnchor.LowerRight;
                        _count.normal.textColor = new Color(0, 0, 0, .8f);
                        GUI.Label(new Rect(rect.x, rect.y, rect.width - 5 * s, rect.height - 3 * s), shown.ToString(), _count);
                        _count.normal.textColor = Color.white;
                        GUI.Label(new Rect(rect.x, rect.y, rect.width - 6 * s, rect.height - 4 * s), shown.ToString(), _count);
                    }
                    DurabilityBar.Draw(rect, slot.Type, slot.Durability, s);
                }
                _number.normal.textColor = selected ? Accent : new Color(1, 1, 1, .7f);
                GUI.Label(new Rect(rect.x + 4 * s, rect.y + 2 * s, 20 * s, 18 * s), Numbers[i], _number);
            }
            DrawBagKey(bar, s);
        }

        // 미니맵 원판 왼쪽 끝(MapHud: 오른쪽 여백 16 + 지름 180, 720 기준). 기능끼리 참조하지 않으므로 값만 맞춘다.
        private const float MinimapLeftFromRight = 16 + 180;
        private InventoryWindow _window;
        private bool _windowLooked;

        // 12-21 피드백: 퀵슬롯 오른쪽과 미니맵 사이에 가방 그림과 [Tab] 키를 띄워 가방 여는 키를 알려 준다.
        // 퀵슬롯에서 24 띄워 붙이고(체력 상자와 같은 간격), 좁으면 12까지 줄인다. 그래도 자리가 없으면 그리지 않는다.
        private void DrawBagKey(Rect bar, float s)
        {
            var bag = GameSkin.Header("Backpack");
            float size = bar.height;
            float left = Mathf.Min(bar.xMax + 24 * s, Screen.width - (MinimapLeftFromRight + 8) * s - size);
            if (left < bar.xMax + 12 * s) return;
            var box = new Rect(left, bar.y, size, size);
            // 가방 창은 같은 오브젝트에 붙는다(InventoryWindow가 Quickbar를 붙임). 처음 한 번만 찾는다.
            if (_window == null && !_windowLooked) { _window = GetComponent<InventoryWindow>(); _windowLooked = true; }
            bool open = _window != null && _window.IsOpen;
            GameUi.Panel(box);
            HudAreas.Mark(HudAreas.Part.BagKey, box);
            var inner = new Rect(box.x + BarPad * s, box.y + BarPad * s, box.width - BarPad * 2 * s, box.height - BarPad * 2 * s);
            GameUi.Well(inner, false, open);
            if (bag != null) GUI.DrawTexture(new Rect(inner.x + 6 * s, inner.y + 4 * s, inner.width - 12 * s, inner.height - 12 * s), bag, ScaleMode.ScaleToFit);
            // 키는 상자 위 가장자리 가운데에 걸쳐 그린다(아래는 화면 끝이라 자리가 없다).
            float keyWidth = GameUi.KeyCapWidth("Tab", 11);
            GameUi.KeyCap(new Vector2(box.center.x - keyWidth * .5f, box.y), "Tab", 11);
        }
    }
}
