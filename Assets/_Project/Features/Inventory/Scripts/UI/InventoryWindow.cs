using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// Tab(또는 I)으로 여닫는 가방 창.
    /// 왼쪽은 내 캐릭터(CharacterPreview, 드래그로 돌려 보기)와 상태 수치(ISurvivalStatus), 그 오른쪽은 장비(복장) 칸(PlayerEquipment),
    /// 오른쪽은 가방 칸(PlayerInventory)과 그 아래 장면의 다른 IInventorySection(식량·사냥감 등).
    /// 가방 탭에서 재료 칸에 커서를 올리면 그 재료로 만들 수 있는 맨손 제작이 옆에 뜨고, 좌클릭하면 만들기 시작합니다.
    /// 제작 탭(맨손, 땅바닥)과 작업대 탭(작업대에서 E) 모두 조립 패널(WorkbenchAssemblyPanel, 12-10·12-11)입니다.
    /// 칸에 커서를 올리면 이름과 개수, 우클릭하면 그 칸을 통째로 앞쪽 바닥에 버립니다.
    /// 드래그 앤 드롭(12-08, ItemDrag): 가방·퀵슬롯(화면 아래 5칸도 가방의 칸)·장비·보관 상자 사이로 옮긴다.
    /// 빈 칸이면 옮기고, 같은 아이템이면 합치고, 다르면 자리를 바꾼다. Shift를 누르고 잡으면 절반, 창 밖에 놓으면 바닥에 버린다.
    /// 창은 아래 퀵슬롯·생존 HUD와 겹치지 않게 그 위 공간에 놓고, 모자라면 캐릭터 미리보기를 줄인다.
    /// 창이 열려 있는 동안 커서가 보이고(PlayerFocus.CursorNeeded), 걸어 다닐 수는 있습니다.
    /// </summary>
    public class InventoryWindow : MonoBehaviour
    {
        [SerializeField] private Font _font;
        // 오른쪽 목록을 다시 모으는 간격(초). 매 프레임 문자열을 만들지 않으려고 둡니다.
        [SerializeField, Min(.05f)] private float _refreshSeconds = .2f;
        private const int Columns = 5;
        private static readonly Color PanelColor = new Color(.055f, .075f, .075f, .92f);
        private static readonly Color HeaderColor = new Color(.11f, .14f, .13f, 1);
        private static readonly Color SlotColor = new Color(.13f, .16f, .15f, 1);
        private static readonly Color SlotHover = new Color(.22f, .26f, .24f, 1);
        private static readonly Color Accent = new Color(.93f, .76f, .42f, 1);
        private static readonly Color Muted = new Color(1, 1, 1, .45f);

        private sealed class Section
        {
            public IInventorySection Source;
            public string Title;
            public readonly List<InventoryLine> Lines = new List<InventoryLine>();
        }

        private readonly List<Section> _sections = new List<Section>();
        private PlayerInventory _inventory;
        private ResourceGatherer _gatherer;
        private Crafter _crafter;
        private Quickbar _quickbar;
        private FacilityPlacement _placement;
        private readonly System.Text.StringBuilder _text = new System.Text.StringBuilder();
        private GUIStyle _big, _title, _name, _value, _muted, _footer, _footerInfo, _count, _slotName, _slotHint;
        private float _nextRefresh;
        // 재료 칸 위에 뜨는 제작 메뉴: 그 칸 번호(없으면 -1), 재료, 칸·메뉴 자리, 보여 줄 제작법.
        private int _menuSlot = -1;
        private ResourceType _menuType;
        private Rect _menuSlotRect, _menuRect;
        private bool _menuNeedsBench;
        private readonly List<CraftingRecipe> _menuRecipes = new List<CraftingRecipe>();
        // 제작법 말고 그 물건으로 바로 하는 일(12-09: 모든 아이템에 적용).
        // Use: 든 채 좌클릭으로 하던 일(치료·물 뜨기·모닥불에 올리기 등, IHeldItemUse), Eat: 먹기·마시기, Feed: 장작 넣기,
        // Light: 시설 놓기, Hold: 퀵슬롯으로 옮겨 손에 들기(도구·무기·횃불을 포함한 모든 아이템).
        private enum ItemAction { Use, Eat, Feed, Light, Hold }
        private readonly List<ItemAction> _menuActions = new List<ItemAction>();
        private readonly List<IHeldItemUse> _uses = new List<IHeldItemUse>();
        private string _useHint;
        private IEater _eater;
        // 모닥불에 장작을 넣을 수 있는 거리(m).
        private const float FeedReach = 2.5f;
        // 캐릭터 미리보기와 상태, 장비 칸.
        private CharacterPreview _preview;
        private PlayerEquipment _equipment;
        private ISurvivalStatus _status;
        private readonly List<StatusTag> _tags = new List<StatusTag>();
        private const int StatRows = 5, TagRows = 3;

        // 위쪽 탭: 가방(Tab·I) / 제작 / 작업대(작업대에서 E로 열었을 때만). 제작·작업대 탭은 왼쪽 캐릭터·장비 자리에
        // "ㅁ + ㅁ = ㅇ" 제작 패널을 그리고 가방은 오른쪽에 그대로 둔다(가방 칸을 클릭·드래그해 재료를 넣게).
        // 제작 탭은 맨손 제작법만, 작업대 탭은 작업대 제작법만 만든다.
        private enum Tab { Bag, Craft, Bench }
        private Tab _tab;
        // 12-11 사용자: 손 제작도 작업대와 같은 조립 방식(땅바닥 위).
        private WorkbenchAssemblyPanel _craftPanel;
        private WorkbenchAssemblyPanel _benchPanel;
        private ProcessStationWindow _stationWindow;
        private bool _benchOpen;
        private StorageChestWindow _chestWindow;
        // 드래그를 놓을 곳 판정용: 이번에 그린 가방 칸(PlayerInventory 칸 번호별)과 장비 칸 자리.
        private Rect[] _slotRects = new Rect[0];
        private readonly Rect[] _equipRects = new Rect[PlayerEquipment.All.Length];

        public bool IsOpen { get; private set; }

        // ---- 보관 상자(StorageChestWindow)와 같이 열 때 쓰는 것. 상자 창이 없으면 아무 일도 하지 않는다.
        /// <summary>가방 칸 좌클릭을 가로챈다(상자에 넣기). true를 돌려주면 그 클릭은 다른 동작을 하지 않는다.</summary>
        public static Func<PlayerInventory, int, bool> BagSlotClick { get; set; }
        /// <summary>오른쪽에 붙일 창 너비(픽셀). 가방 창을 그만큼 왼쪽으로 민다.</summary>
        public static float ExtraWidth { get; set; }
        /// <summary>마지막으로 그린 가방 창 자리.</summary>
        public static Rect LastPanel { get; private set; }

        public Font Font => _font;

        /// <summary>가방 창을 가방 탭으로 연다(보관 상자와 같이 쓸 때).</summary>
        public void Open()
        {
            _tab = Tab.Bag;
            if (!IsOpen) SetOpen(true);
        }

        /// <summary>작업대 탭이 열려 있는지(WorkbenchWindow가 작업대에서 멀어졌는지 볼 때 씀).</summary>
        public bool BenchOpen => IsOpen && _benchOpen;

        /// <summary>가방 창을 작업대 탭으로 연다(작업대에서 E). 작업대 제작법만 만들 수 있다.</summary>
        public void OpenWorkbench()
        {
            _benchOpen = true;
            _tab = Tab.Bench;
            _menuSlot = -1;
            if (!IsOpen) SetOpen(true);
        }

        /// <summary>작업대 탭을 없앤다(작업대에서 멀어짐·철거). 작업대 탭을 보고 있었으면 가방 탭으로.</summary>
        public void CloseWorkbench()
        {
            _benchOpen = false;
            if (_tab == Tab.Bench) _tab = Tab.Bag;
        }

        private bool CraftTab => _tab != Tab.Bag;
        private ICraftPanel ActivePanel => _tab == Tab.Bench ? _benchPanel : _tab == Tab.Craft ? _craftPanel : null;

        private float Scale => Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);

        private void Awake()
        {
            _inventory = GetComponent<PlayerInventory>();
            _gatherer = GetComponent<ResourceGatherer>();
            // 예전에 만든 씬에는 Crafter가 없으므로 여기서 붙인다.
            _crafter = GetComponent<Crafter>();
            if (_crafter == null) _crafter = gameObject.AddComponent<Crafter>();
            _quickbar = GetComponent<Quickbar>();
            if (_quickbar == null) _quickbar = gameObject.AddComponent<Quickbar>();
            _eater = GetComponent<IEater>();
            _placement = GetComponent<FacilityPlacement>();
            if (_placement == null) _placement = gameObject.AddComponent<FacilityPlacement>();
            _equipment = GetComponent<PlayerEquipment>();
            if (_equipment == null) _equipment = gameObject.AddComponent<PlayerEquipment>();
            // 보관 상자 창(상자 가까이서 E). 예전에 만든 씬에도 생기도록 여기서 붙인다.
            _chestWindow = GetComponent<StorageChestWindow>();
            if (_chestWindow == null) _chestWindow = gameObject.AddComponent<StorageChestWindow>();
            // 작업대 창(작업대 가까이서 E). 상자 창처럼 예전에 만든 씬에도 생기도록 여기서 붙인다.
            if (GetComponent<WorkbenchWindow>() == null) gameObject.AddComponent<WorkbenchWindow>();
            // 모닥불·증류기 창(가까이서 E, 12-10). 상자 창처럼 예전에 만든 씬에도 생기도록 여기서 붙인다.
            _stationWindow = GetComponent<ProcessStationWindow>();
            if (_stationWindow == null) _stationWindow = gameObject.AddComponent<ProcessStationWindow>();
            _preview = new CharacterPreview(transform);
            var store = GetComponent<IResourceStore>();
            _craftPanel = new WorkbenchAssemblyPanel(_crafter, store, CraftingRecipe.Place.Hand);
            _benchPanel = new WorkbenchAssemblyPanel(_crafter, store, CraftingRecipe.Place.Workbench);
        }

        private void OnDestroy()
        {
            _preview?.Dispose();
            _benchPanel?.Dispose();
            _craftPanel?.Dispose();
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.tabKey.wasPressedThisFrame)
            {
                if (IsOpen) SetOpen(false);
                else Open();
            }
            if (keyboard != null && IsOpen && keyboard.escapeKey.wasPressedThisFrame) SetOpen(false);
            if (IsOpen && Time.unscaledTime >= _nextRefresh) Refresh();
        }

        private void SetOpen(bool open)
        {
            IsOpen = open;
            PlayerFocus.CursorNeeded = open;
            _menuSlot = -1;
            ItemDrag.Clear();
            if (!open)
            {
                CloseWorkbench();
                _preview?.Hide();
                _benchPanel?.Hide();
                _craftPanel?.Hide();
                return;
            }
            FindSections();
            Refresh();
            // 여는 순간의 모습을 찍어 둔다(크기는 OnGUI의 캐릭터 칸과 같게).
            float s = Scale;
            _preview?.Show(Mathf.RoundToInt(CharacterWidth * s), Mathf.RoundToInt(PreviewHeight() * s));
        }

        private const float CharacterWidth = 200, MaxPreviewHeight = 270, MinPreviewHeight = 120;
        // 창이 쓸 수 있는 세로 공간: 위 여백과, 아래 퀵슬롯·생존 HUD(높이 128 + 여백)를 뺀 곳(배율 1 기준).
        private const float TopMargin = 16, BottomReserve = 136;
        // 창 아래 안내: 윗줄은 커서를 올린 칸 정보, 그 아래 두 줄까지는 늘 보이는 조작법.
        private const float FooterHeight = 62, StatRowHeight = 22, Pad = 16, Header = 34, TabsHeight = 40;

        private static float AvailableHeight(float s) => Screen.height - (TopMargin + BottomReserve) * s;

        // 캐릭터 미리보기 높이(배율 1 기준). 창이 아래 HUD와 겹치지 않을 만큼만 쓴다.
        private float PreviewHeight()
        {
            float s = Scale;
            float other = Pad * 2 + TabsHeight + Header + 6 + (StatRows + TagRows) * StatRowHeight + FooterHeight;
            return Mathf.Clamp(AvailableHeight(s) / s - other, MinPreviewHeight, MaxPreviewHeight);
        }

        private void OnDisable()
        {
            if (IsOpen) SetOpen(false);
        }

        // 여는 순간 한 번만 찾습니다(사냥 쪽은 Start 뒤에 생기므로 Awake에서 찾으면 놓칠 수 있습니다).
        private void FindSections()
        {
            _sections.Clear();
            _status = null;
            foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (!behaviour.isActiveAndEnabled) continue;
                if (behaviour is IInventorySection source) _sections.Add(new Section { Source = source });
                if (_status == null && behaviour is ISurvivalStatus status) _status = status;
            }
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
            _tags.Clear();
            _status?.GetStatusTags(_tags);
        }

        private void OnGUI()
        {
            if (!IsOpen) return;
            // 끌고 있는 아이템이 보관 상자 창 위에도 보이고, 놓기 판정을 먼저 하도록 다른 창보다 위에 둔다.
            GUI.depth = -1;
            if (_title == null) MakeStyles();
            float s = Scale;
            _title.fontSize = Mathf.RoundToInt(18 * s);
            _name.fontSize = _value.fontSize = _muted.fontSize = Mathf.RoundToInt(16 * s);
            _footer.fontSize = Mathf.RoundToInt(13 * s);
            _big.fontSize = Mathf.RoundToInt(22 * s);
            _count.fontSize = Mathf.RoundToInt(15 * s);
            _slotName.fontSize = _slotHint.fontSize = Mathf.RoundToInt(12 * s);

            int bagCount = _inventory != null ? _inventory.BagSlotCount : 0;
            int rows = Mathf.Max(1, Mathf.CeilToInt(bagCount / (float)Columns));
            float pad = Pad * s, cell = 62 * s, gap = 6 * s, row = 26 * s, header = Header * s, statRow = StatRowHeight * s;
            float footerHeight = FooterHeight * s;
            // 왼쪽부터: 캐릭터·상태 | 장비 칸 | 가방(아래에 식량·사냥감 같은 다른 목록).
            float characterWidth = CharacterWidth * s, previewHeight = PreviewHeight() * s;
            float bagWidth = Columns * cell + (Columns - 1) * gap;
            // 여백: 바깥 양쪽 2 + 캐릭터·장비 사이 1 + 장비·가방 사이 2.
            bool craftTab = CraftTab;
            float craftWidth = WorkbenchAssemblyPanel.PreferredWidth * s;
            float width = craftTab ? pad * 3 + craftWidth + bagWidth : pad * 5 + characterWidth + cell + bagWidth;
            float characterHeight = header + previewHeight + 6 * s + (StatRows + TagRows) * statRow;
            int equipCount = PlayerEquipment.All.Length;
            float equipHeight = header + equipCount * cell + (equipCount - 1) * gap;
            float bagHeight = header + rows * cell + (rows - 1) * gap;
            float sideHeight = 0;
            foreach (var section in _sections) sideHeight += header + Mathf.Max(1, section.Lines.Count) * row + 8 * s;
            float rightHeight = bagHeight + (sideHeight > 0 ? 10 * s + sideHeight : 0);
            float leftHeight = craftTab ? WorkbenchAssemblyPanel.PreferredHeight(s) : Mathf.Max(characterHeight, equipHeight);
            float height = pad * 2 + TabsHeight * s + Mathf.Max(leftHeight, rightHeight) + footerHeight;
            // 아래 퀵슬롯·생존 HUD 위 공간 안에서 가운데.
            float available = AvailableHeight(s);
            height = Mathf.Min(height, available);
            var panel = new Rect((Screen.width - width - ExtraWidth) * .5f, TopMargin * s + (available - height) * .5f, width, height);
            LastPanel = panel;
            Draw(panel, PanelColor);
            DrawTabs(new Rect(panel.x, panel.y + pad, width, 32 * s));
            float top = panel.y + pad + TabsHeight * s;
            float contentBottom = panel.yMax - pad - footerHeight;

            var e = Event.current;
            var mouse = e.mousePosition;
            if (e.type == EventType.MouseDrag) ItemDrag.Move(mouse);
            // 제작 메뉴 위에 있으면 그 아래 칸은 가리킨 것으로 치지 않는다(메뉴가 다른 칸으로 옮겨 가지 않게).
            bool inMenu = _menuSlot >= 0 && _menuRect.Contains(mouse);
            float x = panel.x + pad;
            string equipHover = null;
            // 그리지 않는 패널은 놓기 판정에서 빠지게 자리를 지운다.
            if (_tab != Tab.Craft) _craftPanel.Hide();
            if (_tab != Tab.Bench) _benchPanel.Hide();
            if (craftTab)
            {
                equipHover = ActivePanel.Draw(new Rect(x, top, craftWidth, contentBottom - top), s, _font);
                x += craftWidth + pad;
                for (int i = 0; i < _equipRects.Length; i++) _equipRects[i] = default;
            }
            else
            {
                DrawCharacter(new Rect(x, top, characterWidth, characterHeight), header, previewHeight, statRow);
                x += characterWidth + pad;
                equipHover = DrawEquipment(new Rect(x, top, cell, equipHeight), cell, gap, header, inMenu);
                x += cell + pad * 2;
            }
            string hover = DrawBag(new Rect(x, top, bagWidth, bagHeight), cell, gap, header, inMenu, out int materialSlot, out Rect materialRect) ?? equipHover;
            hover = QuickbarHover(inMenu) ?? hover;
            float sideTop = top + bagHeight + 10 * s;
            DrawSections(new Rect(x, sideTop, bagWidth, contentBottom - sideTop), row, header);
            // 끄는 동안과 제작·작업대 탭(가방 칸 클릭이 재료 넣기)에서는 빠른 제작 메뉴를 숨긴다.
            if (ItemDrag.Pending || craftTab) materialSlot = -1;
            UpdateMenu(materialSlot, materialRect, inMenu, mouse);
            if (ItemDrag.Pending || craftTab) _menuSlot = -1;
            string menuHover = DrawRecipeMenu();

            string info = ItemDrag.Active
                ? ResourceTypeNames.Korean(ItemDrag.Type) + " " + ItemDrag.Amount + "개 옮기는 중  ·  칸에 놓기: 옮기기·바꾸기  ·  창 밖에 놓기: 버리기"
                : menuHover ?? hover ?? "";
            string controls = craftTab
                ? "왼쪽 목록: 만들 것 고르기  ·  가방 칸 좌클릭: 재료 1개 넣기 (Shift: 모두)  ·  드래그: 넣기\n재료 칸 좌클릭: 1개 넣기, 우클릭: 가방으로 빼기  ·  모델 드래그: 돌려 보기  ·  만들기: 바로 가방에  ·  닫으면 재료는 가방으로"
                : "드래그: 옮기기 (Shift 절반)  ·  퀵슬롯 칸에 놓기: 등록  ·  창 밖에 놓기·우클릭: 버리기\n칸 위에서 1~5: 그 퀵슬롯으로  ·  캐릭터 드래그: 돌려 보기  ·  Tab 닫기  ·  C 제작";
            float footerTop = panel.yMax - pad - footerHeight + 4 * s;
            _footerInfo.fontSize = Mathf.RoundToInt(13 * s);
            GUI.Label(new Rect(panel.x + pad, footerTop, width - pad * 2, 20 * s), info, _footerInfo);
            GUI.Label(new Rect(panel.x + pad, footerTop + 22 * s, width - pad * 2, 36 * s), controls, _footer);

            HandleDrop(e);
            DrawDragGhost(e);
        }

        // 창 위쪽의 "가방 / 제작" 탭. 누르면 탭을 바꾼다.
        private void DrawTabs(Rect area)
        {
            float s = Scale, tabWidth = 150 * s, gap = 8 * s;
            var e = Event.current;
            // 작업대 탭은 작업대에서 E로 열었을 때만 보인다.
            int count = _benchOpen ? 3 : 2;
            float start = area.center.x - (count * tabWidth + (count - 1) * gap) * .5f;
            for (int i = 0; i < count; i++)
            {
                var tab = i == 0 ? Tab.Bag : i == 1 ? Tab.Craft : Tab.Bench;
                var rect = new Rect(start + i * (tabWidth + gap), area.y, tabWidth, area.height);
                bool on = _tab == tab;
                if (on) Draw(new Rect(rect.x + 20 * s, rect.yMax - 3 * s, rect.width - 40 * s, 3 * s), Accent);
                _big.normal.textColor = on ? Accent : rect.Contains(e.mousePosition) ? Color.white : Muted;
                GUI.Label(rect, i == 0 ? "가방" : i == 1 ? "제작" : "작업대", _big);
                if (!on && rect.Contains(e.mousePosition) && e.type == EventType.MouseDown && e.button == 0)
                {
                    _tab = tab;
                    _menuSlot = -1;
                    e.Use();
                }
            }
            _big.normal.textColor = Accent;
        }

        // 가방 칸을 그리고, 커서가 올라간 칸의 설명을 돌려줍니다. 우클릭한 칸은 버립니다. 좌클릭은 눌러 두고 떼거나 끌 때 판정합니다.
        // 커서가 재료 칸에 있으면 materialSlot에 그 칸 번호(없으면 -1).
        private string DrawBag(Rect area, float cell, float gap, float header, bool blocked, out int materialSlot, out Rect materialRect)
        {
            float s = Scale;
            materialSlot = -1;
            materialRect = default;
            string title = _inventory == null ? "가방 없음" : "가방  " + _inventory.UsedBagSlots + " / " + _inventory.BagSlotCount + "칸";
            Draw(new Rect(area.x, area.y, area.width, header - 6 * s), HeaderColor);
            GUI.Label(new Rect(area.x + 10 * s, area.y, area.width - 20 * s, header - 6 * s), title, _title);
            if (_inventory == null) return null;
            if (_slotRects.Length != _inventory.SlotCount) _slotRects = new Rect[_inventory.SlotCount];
            var e = Event.current;
            string hover = null;
            for (int i = PlayerInventory.QuickCount; i < _inventory.SlotCount; i++)
            {
                int n = i - PlayerInventory.QuickCount;
                int c = n % Columns, r = n / Columns;
                var rect = new Rect(area.x + c * (cell + gap), area.y + header + r * (cell + gap), cell, cell);
                _slotRects[i] = rect;
                bool over = !blocked && rect.Contains(e.mousePosition);
                var slot = _inventory.GetSlot(i);
                bool menuOpen = i == _menuSlot;
                bool target = over && ItemDrag.Active;
                Draw(rect, target ? Accent * new Color(1, 1, 1, .35f) : over || menuOpen ? SlotHover : SlotColor);
                if (slot.Empty) continue;
                bool dragged = ItemDrag.IsDragging(ItemDrag.Source.Inventory, i);
                var icon = new Rect(rect.x + 8 * s, rect.y + 8 * s, rect.width - 16 * s, rect.height - 30 * s);
                ItemIcons.Draw(icon, slot.Type, dragged ? .3f : 1f);
                GUI.Label(new Rect(rect.x, rect.yMax - 22 * s, rect.width - 5 * s, 20 * s), slot.Count.ToString(), _count);
                GUI.Label(new Rect(rect.x + 5 * s, rect.yMax - 22 * s, rect.width, 20 * s), ResourceTypeNames.Korean(slot.Type), _slotName);
                if (!over || ItemDrag.Active) continue;
                // 모든 아이템에 메뉴를 띄운다(적어도 "손에 들기"는 있음).
                materialSlot = i;
                materialRect = rect;
                hover = SlotInfo(i, slot);
                HandleSlotInput(e, i, slot);
            }
            return hover;
        }

        // "구운 고기 3 / 10  ·  드래그: 옮기기  ·  좌클릭: 상자에 넣기"
        private string SlotInfo(int index, PlayerInventory.Slot slot)
        {
            string text = ResourceTypeNames.Korean(slot.Type) + " " + slot.Count + " / " + _inventory.StackFor(slot.Type);
            if (PlayerInventory.IsQuickSlot(index)) text = "퀵슬롯 " + (index + 1) + "번  ·  " + text;
            if (CraftTab) text += "   ·   좌클릭: 재료 칸에 1개 넣기 (Shift: 모두)";
            else if (BagSlotClick != null) text += "   ·   좌클릭: 상자에 넣기";
            else if (_equipment != null && PlayerEquipment.CanEquip(slot.Type)) text += "   ·   좌클릭: 입기";
            return text;
        }

        // 커서가 올라간 가방·퀵슬롯 칸의 입력: 좌클릭 누름(드래그 시작 후보), 우클릭(버리기), 숫자키(그 퀵슬롯으로 옮기기).
        private void HandleSlotInput(Event e, int index, PlayerInventory.Slot slot)
        {
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                ItemDrag.Press(ItemDrag.Source.Inventory, index, slot.Type, slot.Count, e.shift, e.mousePosition);
                e.Use();
                return;
            }
            if (e.type == EventType.MouseDown && e.button == 1 && _gatherer != null)
            {
                _gatherer.DropSlot(_inventory, index);
                e.Use();
                return;
            }
            // 커서를 올린 채 숫자키를 누르면 그 퀵슬롯 칸과 자리를 바꾼다.
            var keyboard = Keyboard.current;
            if (_quickbar == null || keyboard == null || e.type != EventType.Repaint) return;
            for (int k = 0; k < Quickbar.Count; k++)
                if (Quickbar.NumberKey(keyboard, k).wasPressedThisFrame) _quickbar.Assign(k, index);
        }

        // 창이 열려 있는 동안 화면 아래 퀵슬롯 칸도 가방 칸처럼 끌고, 놓고, 버릴 수 있다.
        private string QuickbarHover(bool blocked)
        {
            if (_inventory == null) return null;
            if (_slotRects.Length != _inventory.SlotCount) _slotRects = new Rect[_inventory.SlotCount];
            var e = Event.current;
            string hover = null;
            for (int i = 0; i < Quickbar.Count; i++)
            {
                var rect = Quickbar.SlotRect(i);
                _slotRects[i] = rect;
                if (blocked || !rect.Contains(e.mousePosition)) continue;
                if (ItemDrag.Active)
                {
                    Draw(new Rect(rect.x, rect.y, rect.width, 3 * Scale), Accent);
                    continue;
                }
                var slot = _inventory.GetSlot(i);
                if (slot.Empty)
                {
                    hover = "퀵슬롯 " + (i + 1) + "번  ·  비어 있음 (가방 칸을 끌어다 놓으면 등록)";
                    continue;
                }
                hover = SlotInfo(i, slot);
                HandleSlotInput(e, i, slot);
            }
            return hover;
        }

        // 좌클릭을 뗐을 때: 끌지 않았으면 클릭, 끌었으면 놓은 곳에 따라 옮기기·바꾸기·입기·상자에 넣기·버리기.
        private void HandleDrop(Event e)
        {
            if (!ItemDrag.Pending || e.type != EventType.MouseUp || e.button != 0) return;
            if (!ItemDrag.Active) Click();
            else Drop(e.mousePosition);
            ItemDrag.Clear();
            e.Use();
        }

        private void Click()
        {
            int index = ItemDrag.Index;
            switch (ItemDrag.From)
            {
                case ItemDrag.Source.Inventory:
                    // 제작·작업대 탭: 재료 칸에 1개(Shift로 잡았으면 가진 만큼 모두) 올리기.
                    if (CraftTab)
                    {
                        var clicked = _inventory.GetSlot(index);
                        if (!clicked.Empty) ActivePanel.Add(clicked.Type, ItemDrag.Whole ? 1 : int.MaxValue);
                        return;
                    }
                    if (BagSlotClick != null && BagSlotClick(_inventory, index)) return;
                    // 복장이면 좌클릭으로 입는다(복장 아이템이 생기면 동작, PlayerEquipment.SlotOf).
                    if (_equipment != null && PlayerEquipment.CanEquip(_inventory.GetSlot(index).Type)) _equipment.TryEquip(_inventory, index);
                    break;
                case ItemDrag.Source.Chest:
                    // 상자 칸 클릭: 모두 꺼내기.
                    _chestWindow?.TakeDragged(index, int.MaxValue);
                    break;
            }
        }

        private void Drop(Vector2 at)
        {
            int target = -1;
            for (int i = 0; i < _slotRects.Length; i++)
                if (_slotRects[i].width > 0 && _slotRects[i].Contains(at)) target = i;
            int equipTarget = -1;
            for (int i = 0; i < _equipRects.Length; i++)
                if (_equipRects[i].width > 0 && _equipRects[i].Contains(at)) equipTarget = i;
            bool onChest = StorageChestWindow.PanelRect.width > 0 && StorageChestWindow.PanelRect.Contains(at);
            bool onStation = ProcessStationWindow.PanelRect.width > 0 && ProcessStationWindow.PanelRect.Contains(at);
            int index = ItemDrag.Index, amount = ItemDrag.Whole ? 0 : ItemDrag.Amount;
            switch (ItemDrag.From)
            {
                case ItemDrag.Source.Inventory:
                    if (_inventory.GetSlot(index).Empty || _inventory.GetSlot(index).Type != ItemDrag.Type) return;
                    if (target >= 0) _inventory.Move(index, target, amount);
                    // 제작 패널에 놓으면 그만큼 재료 칸에 올린다(가방에서는 빠지지 않음).
                    else if (CraftTab && ActivePanel.Contains(at)) ActivePanel.Add(ItemDrag.Type, ItemDrag.Amount);
                    else if (equipTarget >= 0) _equipment?.TryEquip(_inventory, index);
                    else if (onChest) _chestWindow?.PutDragged(index, amount);
                    else if (onStation) _stationWindow?.PutDragged(index, amount);
                    else if (!LastPanel.Contains(at) && !onStation && !Quickbar.BarRect.Contains(at) && _gatherer != null)
                        _gatherer.DropSlot(_inventory, index, amount);
                    break;
                case ItemDrag.Source.Chest:
                    if (target >= 0) _chestWindow?.TakeDragged(index, ItemDrag.Amount);
                    break;
                case ItemDrag.Source.Equipment:
                    if (target >= 0 && _equipment != null) _equipment.TryUnequip(_inventory, PlayerEquipment.All[index]);
                    break;
            }
        }

        // 끄는 아이템을 커서에 붙여 그린다.
        private void DrawDragGhost(Event e)
        {
            if (!ItemDrag.Active || e.type != EventType.Repaint) return;
            float s = Scale, size = 54 * s;
            var rect = new Rect(e.mousePosition.x - size * .5f, e.mousePosition.y - size * .5f, size, size);
            Draw(rect, new Color(.07f, .09f, .09f, .85f));
            ItemIcons.Draw(new Rect(rect.x + 6 * s, rect.y + 6 * s, rect.width - 12 * s, rect.height - 18 * s), ItemDrag.Type);
            GUI.Label(new Rect(rect.x, rect.yMax - 20 * s, rect.width - 4 * s, 18 * s), ItemDrag.Amount.ToString(), _count);
        }

        // 재료·음식 칸에 커서를 올리면 그것으로 할 수 있는 것 메뉴를 연다. 커서가 그 칸이나 메뉴 위에 있는 동안 열려 있다.
        private void UpdateMenu(int materialSlot, Rect materialRect, bool inMenu, Vector2 mouse)
        {
            if (materialSlot >= 0)
            {
                var type = _inventory.GetSlot(materialSlot).Type;
                if (materialSlot != _menuSlot || type != _menuType)
                {
                    _menuSlot = materialSlot;
                    _menuType = type;
                    _menuSlotRect = materialRect;
                }
                CollectMenu(_menuType);
                return;
            }
            if (_menuSlot < 0) return;
            var slot = _inventory.GetSlot(_menuSlot);
            bool stillThere = !slot.Empty && slot.Type == _menuType;
            if (!stillThere || !(inMenu || _menuSlotRect.Contains(mouse))) _menuSlot = -1;
            else CollectMenu(_menuType);
        }

        // 위치가 바뀌면(모닥불·작업대·물가에 다가감) 메뉴도 바뀌므로 열려 있는 동안 매번 다시 모은다.
        // 바로 하는 일: 든 채 좌클릭으로 하던 일(퀵슬롯과 같은 순서로 먼저), 먹기·마시기, 장작 넣기, 시설 놓기, 손에 들기.
        // 제작법: 맨손 제작은 늘, 작업대 제작은 작업대 가까이에 있을 때만.
        private void CollectMenu(ResourceType material)
        {
            _menuActions.Clear();
            // 사냥 쪽 작업자(HuntingWorker)가 늦게 붙는 씬도 있어 비어 있으면 다시 모은다.
            if (_uses.Count == 0) GetComponents(_uses);
            _useHint = null;
            bool canUse = !Quickbar.UsedByOthers(material) && UseHint(material, out _useHint);
            // 붕대·바닷물은 피가 나지 않아도 줄을 보여 주고 왜 못 쓰는지 알려 준다.
            if (canUse || material == ResourceType.Bandage) _menuActions.Add(ItemAction.Use);
            if (Food.IsFood(material)) _menuActions.Add(ItemAction.Eat);
            // 모닥불 곁의 장작 넣기는 Use(불 앞에 앉아 넣는 동작)가 하면 그쪽만 보인다.
            if (!canUse && material == ResourceType.Wood && FireSource.NearestFeedable(transform.position, FeedReach) != null) _menuActions.Add(ItemAction.Feed);
            if (Facilities.KindFor(material) != FacilityKind.None) _menuActions.Add(ItemAction.Light);
            if (_quickbar != null) _menuActions.Add(ItemAction.Hold);
            _menuRecipes.Clear();
            _menuNeedsBench = false;
            foreach (var recipe in RecipeDatabase.All)
            {
                bool uses = false;
                foreach (var cost in recipe.Costs) if (cost.Type == material) uses = true;
                if (!uses) continue;
                // 가방에서는 맨손 제작만. 작업대 제작법은 작업대에서 E로 여는 작업대 탭에서 만든다.
                if (recipe.Where == CraftingRecipe.Place.Workbench) _menuNeedsBench = true;
                else _menuRecipes.Add(recipe);
            }
        }

        // 메뉴를 재료 칸 바로 오른쪽(붙여서)에 그린다. 줄을 좌클릭하면 만들기 시작. 커서가 올라간 줄의 설명을 돌려준다.
        private string DrawRecipeMenu()
        {
            if (_menuSlot < 0 || _crafter == null) return null;
            float s = Scale, line = 42 * s, width = 270 * s, head = 28 * s;
            int rows = Mathf.Max(1, _menuActions.Count + _menuRecipes.Count) + (_menuNeedsBench ? 1 : 0);
            float height = head + rows * line + 6 * s;
            float x = _menuSlotRect.xMax, y = _menuSlotRect.y;
            // 화면 밖으로 나가면 칸 왼쪽이나 위로 붙인다.
            if (x + width > Screen.width) x = _menuSlotRect.x - width;
            if (y + height > Screen.height) y = Screen.height - height;
            _menuRect = new Rect(x, y, width, height);
            Draw(new Rect(x - 2 * s, y - 2 * s, width + 4 * s, height + 4 * s), Accent * new Color(1, 1, 1, .9f));
            Draw(_menuRect, new Color(.07f, .09f, .09f, .98f));
            GUI.Label(new Rect(x + 10 * s, y, width - 20 * s, head), ResourceTypeNames.Korean(_menuType), _title);
            var e = Event.current;
            string hover = null;
            float rowY = y + head;
            foreach (var action in _menuActions)
            {
                var rect = new Rect(x + 4 * s, rowY, width - 8 * s, line - 4 * s);
                rowY += line;
                string row = DrawAction(action, rect, e);
                if (row != null) hover = row;
            }
            if (_menuActions.Count + _menuRecipes.Count == 0)
            {
                GUI.Label(new Rect(x + 10 * s, rowY, width - 20 * s, line), _menuNeedsBench ? "맨손으로는 만들 수 없어요" : "지금 할 수 있는 것이 없어요", _muted);
                rowY += line;
            }
            foreach (var recipe in _menuRecipes)
            {
                var rect = new Rect(x + 4 * s, rowY, width - 8 * s, line - 4 * s);
                rowY += line;
                bool can = _crafter.CanCraft(recipe, out var reason);
                bool making = _crafter.Current == recipe;
                bool over = rect.Contains(e.mousePosition);
                Draw(rect, over && can ? SlotHover : SlotColor);
                if (making) Draw(new Rect(rect.x, rect.y, rect.width * _crafter.Progress, rect.height), new Color(Accent.r, Accent.g, Accent.b, .35f));
                float brightness = can || making ? 1f : .45f;
                float icon = rect.height - 10 * s;
                var iconRect = new Rect(rect.x + 5 * s, rect.y + 5 * s, icon, icon);
                ItemIcons.Draw(iconRect, recipe.Output, brightness);
                string label = recipe.Where == CraftingRecipe.Place.Workbench ? recipe.Name + "  (작업대)" : recipe.Name;
                _name.normal.textColor = can || making ? Color.white : Muted;
                GUI.Label(new Rect(rect.x + icon + 12 * s, rect.y, rect.width - icon - 14 * s, 20 * s), label, _name);
                _name.normal.textColor = Color.white;
                GUI.Label(new Rect(rect.x + icon + 12 * s, rect.y + 18 * s, rect.width - icon - 14 * s, 18 * s), CostText(recipe), _slotName);
                if (!over) continue;
                hover = making ? recipe.Name + " 만드는 중 " + Mathf.RoundToInt(_crafter.Progress * 100) + "%  ·  이동 키를 누르면 그만둠(재료 돌려받음)"
                    : can ? "좌클릭: " + recipe.Name + " 만들기 (" + recipe.Seconds + "초, 이동 키로 그만두기)" : reason;
                if (can && e.type == EventType.MouseDown && e.button == 0)
                {
                    _crafter.TryStart(recipe);
                    e.Use();
                }
            }
            if (_menuNeedsBench)
                GUI.Label(new Rect(x + 10 * s, rowY, width - 20 * s, line), "작업대에서 E를 누르면 더 만들 수 있어요", _muted);
            return hover;
        }

        // 먹기·장작 넣기·모닥불 피우기 줄 하나. 좌클릭하면 바로 한다. 커서가 올라가 있으면 설명을 돌려준다.
        private string DrawAction(ItemAction action, Rect rect, Event e)
        {
            float s = Scale;
            string name, detail, reason = null;
            bool can;
            FireSource fire = null;
            switch (action)
            {
                case ItemAction.Use:
                    can = _useHint != null;
                    name = can ? StripKey(_useHint) : "상처 감기";
                    detail = can ? "들고 좌클릭한 것과 같아요" : "";
                    reason = "피가 날 때 쓸 수 있어요";
                    break;
                case ItemAction.Hold:
                    can = true;
                    name = "손에 들기";
                    detail = "퀵슬롯으로 옮겨 들고 창 닫기";
                    break;
                case ItemAction.Eat:
                    name = Food.IsDrink(_menuType) ? "마시기" : "먹기";
                    detail = Food.Describe(_menuType);
                    can = _eater != null && _eater.CanEat(_menuType, out reason);
                    if (_eater == null) reason = "먹을 사람이 없어요";
                    break;
                case ItemAction.Feed:
                    fire = FireSource.NearestFeedable(transform.position, FeedReach);
                    name = "모닥불에 장작 넣기";
                    detail = fire == null ? "" : "+" + FireSource.Duration(FireSource.WoodSeconds) + " · 지금 " + FireSource.Duration(fire.Fuel) + " 남음";
                    can = fire != null && fire.WoodSpace > 0;
                    reason = fire == null ? "모닥불에서 멀어요" : "모닥불에 장작이 가득해요";
                    break;
                default:
                    name = "사용하기 · 배치";
                    detail = "창을 닫고 놓을 자리 고르기";
                    can = Facilities.TryGet(Facilities.KindFor(_menuType), out _);
                    reason = "이 장면에서는 이 시설을 놓을 수 없어요";
                    break;
            }
            bool over = rect.Contains(e.mousePosition);
            Draw(rect, over && can ? SlotHover : SlotColor);
            float icon = rect.height - 10 * s;
            ItemIcons.Draw(new Rect(rect.x + 5 * s, rect.y + 5 * s, icon, icon), _menuType, can ? 1f : .45f);
            _name.normal.textColor = can ? Color.white : Muted;
            GUI.Label(new Rect(rect.x + icon + 12 * s, rect.y, rect.width - icon - 14 * s, 20 * s), name, _name);
            _name.normal.textColor = Color.white;
            GUI.Label(new Rect(rect.x + icon + 12 * s, rect.y + 18 * s, rect.width - icon - 14 * s, 18 * s), detail, _slotName);
            if (!over) return null;
            if (can && e.type == EventType.MouseDown && e.button == 0)
            {
                var one = new[] { new ResourceCost(_menuType, 1) };
                switch (action)
                {
                    case ItemAction.Use:
                        // 재료는 쓰는 쪽(IHeldItemUse)이 가방에서 뺀다(퀵슬롯 좌클릭과 같음).
                        foreach (var use in _uses)
                            if (use != null && use.CanUseHeld(_menuType, out _) && use.UseFromBag(_menuType)) break;
                        break;
                    case ItemAction.Hold:
                        if (_quickbar.Hold(_menuSlot) >= 0) SetOpen(false);
                        break;
                    case ItemAction.Eat:
                        if (_inventory.TrySpend(one, null)) _eater.Eat(_menuType);
                        break;
                    case ItemAction.Feed:
                        if (_inventory.TrySpend(one, null)) fire.AddWood(1);
                        break;
                    default:
                        if (_placement.BeginItem(_menuType)) SetOpen(false);
                        break;
                }
                e.Use();
            }
            return can ? "좌클릭: " + name : reason;
        }

        // 든 채 좌클릭으로 지금 할 수 있는 일의 안내(퀵슬롯과 같은 순서로 처음 것). 없으면 false.
        private bool UseHint(ResourceType type, out string hint)
        {
            hint = null;
            foreach (var use in _uses)
                if (use != null && use.CanUseHeld(type, out hint) && hint != null) return true;
            hint = null;
            return false;
        }

        // "[좌클릭 길게] 붕대로 상처 감기" → "붕대로 상처 감기"
        private static string StripKey(string hint)
        {
            int end = hint.StartsWith("[") ? hint.IndexOf(']') : -1;
            return end >= 0 ? hint.Substring(end + 1).Trim() : hint;
        }

        // "돌 2 · 나무 1 · 풀잎 1 · 2.5초"
        private string CostText(CraftingRecipe recipe)
        {
            _text.Clear();
            foreach (var cost in recipe.Costs)
            {
                if (_text.Length > 0) _text.Append(" · ");
                _text.Append(ResourceTypeNames.Korean(cost.Type)).Append(' ').Append(cost.Amount);
            }
            return _text.Append(" · ").Append(recipe.Seconds).Append("초").ToString();
        }

        // 캐릭터 미리보기(드래그로 돌리기)와 그 아래 상태 수치·상태이상.
        private void DrawCharacter(Rect area, float header, float previewHeight, float statRow)
        {
            float s = Scale;
            Draw(new Rect(area.x, area.y, area.width, header - 6 * s), HeaderColor);
            GUI.Label(new Rect(area.x + 10 * s, area.y, area.width - 20 * s, header - 6 * s), "캐릭터", _title);
            var view = new Rect(area.x, area.y + header, area.width, previewHeight);
            Draw(view, SlotColor);
            if (_preview != null && _preview.Ready && _preview.Texture != null)
            {
                GUI.DrawTexture(view, _preview.Texture, ScaleMode.ScaleAndCrop, false);
                var e = Event.current;
                if (e.type == EventType.MouseDrag && e.button == 0 && !ItemDrag.Pending && view.Contains(e.mousePosition))
                {
                    _preview.Rotate(-e.delta.x * .6f);
                    e.Use();
                }
            }
            else GUI.Label(new Rect(view.x + 10 * s, view.center.y - 10 * s, view.width - 20 * s, 20 * s), "캐릭터 없음", _muted);

            float y = view.yMax + 6 * s;
            if (_status == null)
            {
                GUI.Label(new Rect(area.x + 4 * s, y, area.width - 8 * s, statRow), "상태 정보 없음", _muted);
                return;
            }
            StatRow(area, ref y, statRow, "체력", _status.Health01, Mathf.RoundToInt(_status.Health01 * 100) + "", new Color(.86f, .27f, .24f));
            StatRow(area, ref y, statRow, "스태미나", _status.Stamina01, _status.Exhausted ? "지침" : Mathf.RoundToInt(_status.Stamina01 * 100) + "", new Color(.93f, .76f, .3f));
            StatRow(area, ref y, statRow, "포만감", _status.Hunger01, Mathf.RoundToInt(_status.Hunger01 * 100) + "", new Color(.85f, .55f, .28f));
            StatRow(area, ref y, statRow, "수분", _status.Thirst01, Mathf.RoundToInt(_status.Thirst01 * 100) + "", new Color(.35f, .62f, .9f));
            float t = _status.BodyTemperature;
            // 체온 막대: 33~40°C를 0~1로, 정상(35.5~38) 밖이면 색을 바꾼다.
            var warmColor = t <= 35.5f ? new Color(.4f, .7f, 1f) : t >= 38f ? new Color(1f, .45f, .3f) : new Color(.6f, .85f, .55f);
            StatRow(area, ref y, statRow, "체온", Mathf.InverseLerp(33f, 40f, t), t.ToString("0.0") + "°C", warmColor);
            int shown = 0;
            foreach (var tag in _tags)
            {
                if (shown++ >= TagRows) break;
                _slotName.normal.textColor = tag.Level >= 4 ? new Color(1f, .5f, .45f) : tag.Level >= 3 ? new Color(1f, .8f, .45f) : new Color(1, 1, 1, .75f);
                GUI.Label(new Rect(area.x + 4 * s, y, area.width - 8 * s, statRow), "· " + tag.Text, _slotName);
                y += statRow;
            }
            _slotName.normal.textColor = new Color(1, 1, 1, .75f);
        }

        // 이름 · 값, 그 아래 얇은 막대 하나.
        private void StatRow(Rect area, ref float y, float height, string name, float value01, string value, Color color)
        {
            float s = Scale;
            var line = new Rect(area.x + 4 * s, y, area.width - 8 * s, height - 5 * s);
            GUI.Label(line, name, _slotName);
            GUI.Label(line, value, _count);
            var bar = new Rect(line.x, y + height - 5 * s, line.width, 3 * s);
            Draw(bar, new Color(1, 1, 1, .1f));
            Draw(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(value01), bar.height), color);
            y += height;
        }

        // 장비(복장) 칸: 모자·상의·장갑·하의·신발. 입은 칸을 우클릭하면 벗어서 가방에 넣는다. 커서가 올라간 칸의 설명을 돌려준다.
        private string DrawEquipment(Rect area, float cell, float gap, float header, bool blocked)
        {
            float s = Scale;
            Draw(new Rect(area.x, area.y, area.width, header - 6 * s), HeaderColor);
            GUI.Label(new Rect(area.x + 8 * s, area.y, area.width - 8 * s, header - 6 * s), "장비", _title);
            var e = Event.current;
            string hover = null;
            for (int i = 0; i < PlayerEquipment.All.Length; i++)
            {
                var slot = PlayerEquipment.All[i];
                var rect = new Rect(area.x, area.y + header + i * (cell + gap), cell, cell);
                _equipRects[i] = rect;
                bool over = !blocked && rect.Contains(e.mousePosition);
                Draw(rect, over && ItemDrag.Active ? Accent * new Color(1, 1, 1, .35f) : over ? SlotHover : SlotColor);
                ResourceType type = default;
                bool worn = _equipment != null && _equipment.TryGet(slot, out type);
                if (worn)
                {
                    ItemIcons.Draw(new Rect(rect.x + 8 * s, rect.y + 8 * s, rect.width - 16 * s, rect.height - 30 * s), type);
                    GUI.Label(new Rect(rect.x + 5 * s, rect.yMax - 22 * s, rect.width, 20 * s), ResourceTypeNames.Korean(type), _slotName);
                }
                else GUI.Label(rect, PlayerEquipment.Korean(slot), _slotHint);
                if (!over || ItemDrag.Active) continue;
                hover = !worn ? PlayerEquipment.Korean(slot) + " · 비어 있음 (가방의 복장을 끌어다 놓거나 좌클릭하면 입어요)"
                    : PlayerEquipment.Korean(slot) + " · " + ResourceTypeNames.Korean(type) + "   ·   우클릭 또는 가방으로 드래그: 벗기";
                if (worn && e.type == EventType.MouseDown && e.button == 0)
                {
                    ItemDrag.Press(ItemDrag.Source.Equipment, i, type, 1, false, e.mousePosition);
                    e.Use();
                }
                if (worn && e.type == EventType.MouseDown && e.button == 1)
                {
                    _equipment.TryUnequip(_inventory, slot);
                    e.Use();
                }
            }
            return hover;
        }

        private void DrawSections(Rect area, float row, float header)
        {
            float s = Scale, y = area.y;
            foreach (var section in _sections)
            {
                if (y > area.yMax - row) break;
                Draw(new Rect(area.x, y, area.width, header - 6 * s), HeaderColor);
                GUI.Label(new Rect(area.x + 10 * s, y, area.width - 20 * s, header - 6 * s), section.Title, _title);
                y += header;
                if (section.Lines.Count == 0)
                {
                    GUI.Label(new Rect(area.x + 10 * s, y, area.width - 20 * s, row), "없음", _muted);
                    y += row;
                }
                foreach (var line in section.Lines)
                {
                    GUI.Label(new Rect(area.x + 10 * s, y, area.width - 20 * s, row), line.Name, _name);
                    GUI.Label(new Rect(area.x + 10 * s, y, area.width - 20 * s, row), line.Value, _value);
                    y += row;
                }
                y += 8 * s;
            }
        }

        private void MakeStyles()
        {
            _title = new GUIStyle(GUI.skin.label) { font = _font, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _title.normal.textColor = Accent;
            _name = new GUIStyle(GUI.skin.label) { font = _font, alignment = TextAnchor.MiddleLeft };
            _name.normal.textColor = Color.white;
            _value = new GUIStyle(_name) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold };
            // 늘 보이는 조작법(두 줄까지, 넘치면 줄바꿈).
            _footer = new GUIStyle(_name) { alignment = TextAnchor.UpperCenter, wordWrap = true };
            _footer.normal.textColor = Muted;
            // 커서를 올린 칸 정보(한 줄, 조금 더 밝게).
            _footerInfo = new GUIStyle(_name) { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };
            _footerInfo.normal.textColor = new Color(1, 1, 1, .85f);
            _muted = new GUIStyle(_name);
            _muted.normal.textColor = Muted;
            _big = new GUIStyle(_title) { alignment = TextAnchor.MiddleCenter };
            _count = new GUIStyle(_value) { alignment = TextAnchor.MiddleRight };
            _slotName = new GUIStyle(_name) { alignment = TextAnchor.MiddleLeft };
            _slotName.normal.textColor = new Color(1, 1, 1, .75f);
            // 빈 장비 칸에 흐리게 쓰는 칸 이름.
            _slotHint = new GUIStyle(_name) { alignment = TextAnchor.MiddleCenter };
            _slotHint.normal.textColor = new Color(1, 1, 1, .3f);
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
