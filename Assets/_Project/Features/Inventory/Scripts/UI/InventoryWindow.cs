using System;
using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// Tab(또는 I)으로 여닫는 가방 창.
    /// 왼쪽은 내 캐릭터(CharacterPreview, 드래그로 돌려 보기)와 상태 수치(ISurvivalStatus), 그 오른쪽은 장비(복장) 칸(PlayerEquipment),
    /// 오른쪽은 가방 칸(PlayerInventory)과 그 아래 장면의 다른 IInventorySection(식량·사냥감 등).
    /// 제작 탭(맨손, 땅바닥)과 작업대 탭(작업대에서 E) 모두 조립 패널(WorkbenchAssemblyPanel, 12-10·12-11)입니다.
    /// 칸에 커서를 올리면 정보 카드(이름·종류·개수·효과)만 보이고(12-11 사용자: 정보만, 먹기·놓기·제작 메뉴는 없앰), 우클릭하면 그 칸을 통째로 앞쪽 바닥에 버립니다.
    /// 드래그 앤 드롭(12-08, ItemDrag): 가방·퀵슬롯(화면 아래 10칸도 가방의 칸)·장비·보관 상자 사이로 옮긴다.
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
        private static readonly Color HeaderColor = new Color(.11f, .14f, .13f, 1);
        private static readonly Color SlotColor = GameUi.Slot;
        private static readonly Color SlotHover = GameUi.SlotHover;
        private static readonly Color Accent = GameUi.Gold;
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
        private GUIStyle _big, _title, _name, _value, _muted, _footer, _footerInfo, _count, _slotName, _slotHint;
        private float _nextRefresh;
        // 커서를 올린 칸의 정보 카드: 그 칸 번호(없으면 -1), 아이템, 칸 자리, 보여 줄 줄들.
        private int _menuSlot = -1;
        private ResourceType _menuType;
        private Rect _menuSlotRect;
        private readonly List<string> _infoLines = new List<string>();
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
        // 작업대 탭에서 옆 상자 칸을 눌러 재료로 넣을 때(12-18): 상자 → 가방으로 꺼낸 뒤 가방에 들어오면 조립 패널에 넣는다.
        // 멀티에서는 꺼내기가 방장을 거쳐 늦게 들어오므로 잠깐 기다린다.
        private const float ChestMaterialWait = 2f;
        private ResourceType _chestMaterial;
        private int _chestMaterialAmount;
        private float _chestMaterialUntil = -1f;
        // 드래그를 놓을 곳 판정용: 이번에 그린 가방 칸(PlayerInventory 칸 번호별)과 장비 칸 자리.
        private Rect[] _slotRects = new Rect[0];
        private readonly Rect[] _equipRects = new Rect[PlayerEquipment.All.Length];

        public bool IsOpen { get; private set; }

        // ---- 보관 상자(StorageChestWindow)와 같이 열 때 쓰는 것. 상자 창이 없으면 아무 일도 하지 않는다.
        /// <summary>가방 칸 좌클릭을 가로챈다(상자에 넣기). true를 돌려주면 그 클릭은 다른 동작을 하지 않는다.</summary>
        public static Func<PlayerInventory, int, bool> BagSlotClick { get; set; }
        /// <summary>가방 칸 우클릭을 가로챈다(상자에 1개 넣기). true를 돌려주면 버리지 않는다.</summary>
        public static Func<PlayerInventory, int, bool> BagSlotRightClick { get; set; }
        /// <summary>오른쪽에 붙일 창 너비(픽셀). 가방 창을 그만큼 왼쪽으로 민다.</summary>
        public static float ExtraWidth { get; set; }
        /// <summary>
        /// 모닥불·증류기 창과 같이 열렸는지(ProcessStationWindow가 켜고 끈다). 12-11 사용자: 이때는 제작 탭을 띄우지 않고,
        /// 가방은 가방 칸만 화면 오른쪽에 두며 시설 창이 화면 가운데에 온다.
        /// </summary>
        public static bool StationMode { get; set; }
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

        private float Scale => BaseScale * _fit;
        private static float BaseScale => Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);
        // 가방 창과 오른쪽에 붙는 창(보관 상자)을 합친 너비가 화면보다 넓으면 둘 다 이만큼 줄인다(12-18). 넉넉하면 1.
        private float _fit = 1f;
        // 화면 양쪽에 남길 여백(배율 1 기준).
        private const float SideMargin = 16f;
        /// <summary>가방 창이 지금 쓰는 배율. 오른쪽에 붙는 창도 이 값으로 그려야 너비가 맞는다.</summary>
        public static float WindowScale { get; private set; } = 1f;

        private void Awake()
        {
            _inventory = GetComponent<PlayerInventory>();
            _gatherer = GetComponent<ResourceGatherer>();
            // 예전에 만든 씬에는 Crafter가 없으므로 여기서 붙인다.
            _crafter = GetComponent<Crafter>();
            if (_crafter == null) _crafter = gameObject.AddComponent<Crafter>();
            _quickbar = GetComponent<Quickbar>();
            if (_quickbar == null) _quickbar = gameObject.AddComponent<Quickbar>();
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
            if (keyboard != null && !PlayerFocus.Typing && keyboard.tabKey.wasPressedThisFrame)
            {
                if (IsOpen) SetOpen(false);
                else Open();
            }
            if (keyboard != null && IsOpen && keyboard.escapeKey.wasPressedThisFrame) SetOpen(false);
            if (IsOpen && Time.unscaledTime >= _nextRefresh) Refresh();
            PlaceChestMaterial();
        }

        /// <summary>작업대·제작 탭이 열려 있는지(옆 상자 창이 칸 클릭을 재료 넣기로 안내할 때 씀).</summary>
        public bool CraftTabOpen => IsOpen && CraftTab;

        // 옆 상자 칸 좌클릭(작업대 탭): 고른 제작법에 모자란 만큼만 상자에서 꺼내고, 가방에 들어오면 조립 패널에 넣는다.
        private void TakeChestMaterial(int index, bool one)
        {
            var chest = _chestWindow != null ? _chestWindow.Current : null;
            if (chest == null || !(ActivePanel is WorkbenchAssemblyPanel assembly)) return;
            var slot = chest.GetSlot(index);
            if (slot.Empty) return;
            int take = Mathf.Min(one ? 1 : int.MaxValue, assembly.Missing(slot.Type), slot.Count);
            if (take <= 0)
            {
                // 재료가 아니거나 다 넣었으면 그 안내만 띄운다.
                assembly.Explain(slot.Type);
                return;
            }
            _chestMaterial = slot.Type;
            _chestMaterialAmount = take;
            _chestMaterialUntil = Time.unscaledTime + ChestMaterialWait;
            _chestWindow.TakeDragged(index, take);
            PlaceChestMaterial();
        }

        private void PlaceChestMaterial()
        {
            if (_chestMaterialUntil < 0) return;
            if (!IsOpen || !CraftTab || Time.unscaledTime > _chestMaterialUntil)
            {
                // 못 넣은 것은 가방에 남는다(꺼내기는 이미 됨).
                _chestMaterialUntil = -1f;
                return;
            }
            if (_inventory.Get(_chestMaterial) <= 0) return;
            _chestMaterialUntil = -1f;
            ActivePanel?.Add(_chestMaterial, _chestMaterialAmount);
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
            WindowScale = s;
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
            bool station = StationMode;
            if (station) _tab = Tab.Bag;
            bool craftTab = CraftTab;
            float tabsHeight = station ? 0f : TabsHeight * s;
            float craftWidth = WorkbenchAssemblyPanel.PreferredWidth * s;
            float width = station ? pad * 2 + bagWidth : craftTab ? pad * 3 + craftWidth + bagWidth : pad * 5 + characterWidth + cell + bagWidth;
            // 오른쪽 창까지 합쳐 화면에 들어가는 배율을 다음 그리기부터 쓴다(오른쪽 창 너비는 그 창이 그릴 때 정해져 한 번 늦다).
            // 크기는 모두 배율에 비례하므로 배율 1 너비로 바꿔 잰다.
            if (!station)
            {
                float units = (width + ExtraWidth) / s;
                float room = Screen.width - 2 * SideMargin * BaseScale;
                _fit = units * BaseScale > room ? Mathf.Max(.5f, room / (units * BaseScale)) : 1f;
            }
            else _fit = 1f;
            float characterHeight = header + previewHeight + 6 * s + (StatRows + TagRows) * statRow;
            int equipCount = PlayerEquipment.All.Length;
            float equipHeight = header + equipCount * cell + (equipCount - 1) * gap;
            float bagHeight = header + rows * cell + (rows - 1) * gap;
            float sideHeight = 0;
            foreach (var section in _sections) sideHeight += header + Mathf.Max(1, section.Lines.Count) * row + 8 * s;
            float rightHeight = bagHeight + (sideHeight > 0 ? 10 * s + sideHeight : 0);
            float leftHeight = station ? 0f : craftTab ? WorkbenchAssemblyPanel.PreferredHeight(s) : Mathf.Max(characterHeight, equipHeight);
            float height = pad * 2 + tabsHeight + Mathf.Max(leftHeight, rightHeight) + footerHeight;
            // 아래 퀵슬롯·생존 HUD 위 공간 안에서 가운데.
            float available = AvailableHeight(s);
            height = Mathf.Min(height, available);
            // 시설 창과 같이 열면 가방은 화면 오른쪽 끝에 붙인다(시설 창이 가운데).
            float panelX = station ? Screen.width - width - 24 * s : (Screen.width - width - ExtraWidth) * .5f;
            var panel = new Rect(panelX, TopMargin * s + (available - height) * .5f, width, height);
            LastPanel = panel;
            GameUi.Panel(panel); // 시안 상자(그라데이션 + 금색 테두리)
            // 탭을 바꾼 이벤트에서는 여기서 멈춘다. 위에서 잰 크기와 craftTab은 이전 탭 것이라, 제작 → 가방이면 그릴 패널(ActivePanel)이 없다.
            if (!station && DrawTabs(new Rect(panel.x, panel.y + pad, width, 32 * s))) return;
            float top = panel.y + pad + tabsHeight;
            float contentBottom = panel.yMax - pad - footerHeight;

            var e = Event.current;
            var mouse = e.mousePosition;
            if (e.type == EventType.MouseDrag) ItemDrag.Move(mouse);
            // 제작 메뉴 위에 있으면 그 아래 칸은 가리킨 것으로 치지 않는다(메뉴가 다른 칸으로 옮겨 가지 않게).
            bool inMenu = false;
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
            else if (station)
            {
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
            string controls = station
                ? "드래그: 옮기기 (Shift 절반)  ·  우클릭: 버리기\n칸 위에서 1~0: 퀵슬롯으로  ·  Tab 닫기"
                : craftTab
                ? "왼쪽 목록: 만들 것 고르기  ·  가방 칸 좌클릭·드래그: 재료 1개 넣기 (Shift+클릭: 모두)\n넣은 재료 우클릭: 가방으로 빼기  ·  모델 드래그: 돌려 보기  ·  만들기: 바로 가방에  ·  닫으면 재료는 가방으로"
                : "드래그: 옮기기 (Shift 절반)  ·  퀵슬롯 칸에 놓기: 등록  ·  창 밖에 놓기·우클릭: 버리기\n칸 위에서 1~0: 그 퀵슬롯으로  ·  캐릭터 드래그: 돌려 보기  ·  Tab 닫기  ·  C 제작";
            float footerTop = panel.yMax - pad - footerHeight + 4 * s;
            _footerInfo.fontSize = Mathf.RoundToInt(13 * s);
            GUI.Label(new Rect(panel.x + pad, footerTop, width - pad * 2, 20 * s), info, _footerInfo);
            GUI.Label(new Rect(panel.x + pad, footerTop + 22 * s, width - pad * 2, 36 * s), controls, _footer);

            HandleDrop(e);
            DrawDragGhost(e);
        }

        // 창 위쪽의 "가방 / 제작" 탭. 누르면 탭을 바꾸고 true.
        private bool DrawTabs(Rect area)
        {
            bool changed = false;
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
                    changed = true;
                    e.Use();
                }
            }
            _big.normal.textColor = Accent;
            return changed;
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
            float headIcon = GameUi.HeaderIcon(new Rect(area.x, area.y, area.width, header - 6 * s), "Backpack");
            GUI.Label(new Rect(area.x + 10 * s + headIcon, area.y, area.width - 20 * s - headIcon, header - 6 * s), title, _title);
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
                DurabilityBar.Draw(rect, slot.Type, slot.Durability, s);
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
            string wear = DurabilityBar.Text(slot.Type, slot.Durability);
            if (wear != null) text += "  ·  " + wear;
            if (PlayerInventory.IsQuickSlot(index)) text = "퀵슬롯 " + (index + 1) + "번  ·  " + text;
            if (CraftTab) text += "   ·   좌클릭: 재료 1개 넣기 (Shift: 모두)";
            else if (BagSlotClick != null) text += "   ·   좌클릭: 상자에 넣기   ·   우클릭: 1개 넣기";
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
            // 상자가 열려 있으면 우클릭은 버리기 대신 상자에 1개 넣기(상자 칸 우클릭 = 1개 꺼내기와 짝).
            if (e.type == EventType.MouseDown && e.button == 1 && BagSlotRightClick != null && BagSlotRightClick(_inventory, index))
            {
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
                    // 제작·작업대 탭: 재료 칸에 1개(Shift+클릭이면 가진 만큼 모두) 올리기. 드래그는 1개씩(12-11 사용자).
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
                    // 작업대·제작 탭: 옆 상자의 재료를 조립 패널에 1개(Shift+클릭이면 모자란 만큼) 넣기(12-18). 아니면 모두 꺼내기.
                    if (CraftTab) TakeChestMaterial(index, ItemDrag.Whole);
                    else _chestWindow?.TakeDragged(index, int.MaxValue);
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
                    // 제작 패널에 놓으면 1개만 넣는다(12-11 사용자: 끌어 놓을 때도 하나씩).
                    else if (CraftTab && ActivePanel.Contains(at)) ActivePanel.Add(ItemDrag.Type, 1);
                    else if (equipTarget >= 0) _equipment?.TryEquip(_inventory, index);
                    else if (onChest) _chestWindow?.PutDragged(index, amount);
                    else if (onStation) _stationWindow?.PutDragged(index, amount);
                    else if (!LastPanel.Contains(at) && !onStation && !Quickbar.BarRect.Contains(at) && _gatherer != null)
                        _gatherer.DropSlot(_inventory, index, amount);
                    break;
                case ItemDrag.Source.Chest:
                    if (target >= 0) _chestWindow?.TakeDragged(index, ItemDrag.Amount);
                    // 조립 패널에 끌어 놓으면 가방 칸처럼 1개만 넣는다.
                    else if (CraftTab && ActivePanel.Contains(at)) TakeChestMaterial(index, true);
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

        // 커서를 올린 칸의 정보 카드를 띄운다(12-11 사용자: 정보만 보여 주기).
        private void UpdateMenu(int materialSlot, Rect materialRect, bool inMenu, Vector2 mouse)
        {
            if (materialSlot < 0)
            {
                _menuSlot = -1;
                return;
            }
            _menuSlot = materialSlot;
            _menuType = _inventory.GetSlot(materialSlot).Type;
            _menuSlotRect = materialRect;
        }

        private string DrawRecipeMenu() => _menuSlot < 0 ? null : DrawInfo();

        // 정보 카드: 이름, 종류, 가진 수, 음식 효과, 내구도, 놓을 수 있는지·입을 수 있는지. 누를 것은 없다.
        private string DrawInfo()
        {
            var slot = _inventory.GetSlot(_menuSlot);
            if (slot.Empty) return null;
            var type = slot.Type;
            _infoLines.Clear();
            string kind = CategoryName(type);
            if (kind != null) _infoLines.Add(kind);
            _infoLines.Add("가진 수 " + slot.Count + " / " + _inventory.StackFor(type));
            if (Food.IsFood(type))
            {
                string food = Food.Describe(type);
                if (!string.IsNullOrEmpty(food)) _infoLines.Add(food);
            }
            string durability = DurabilityBar.Text(type, slot.Durability);
            if (durability != null) _infoLines.Add(durability);
            if (PlayerEquipment.CanEquip(type)) _infoLines.Add("입을 수 있어요");
            var effect = TravelWear.EffectText(type);
            if (!string.IsNullOrEmpty(effect)) _infoLines.Add(effect);

            float s = Scale, line = 20 * s, width = 240 * s, head = 28 * s;
            float height = head + _infoLines.Count * line + 8 * s;
            float x = _menuSlotRect.xMax + 2 * s, y = _menuSlotRect.y;
            if (x + width > Screen.width) x = _menuSlotRect.x - width - 2 * s;
            if (y + height > Screen.height) y = Screen.height - height;
            var card = new Rect(x, y, width, height);
            Draw(new Rect(x - 1 * s, y - 1 * s, width + 2 * s, height + 2 * s), Accent * new Color(1, 1, 1, .6f));
            Draw(card, new Color(.07f, .09f, .09f, .96f));
            GUI.Label(new Rect(x + 10 * s, y, width - 20 * s, head), ResourceTypeNames.Korean(type), _title);
            float rowY = y + head;
            foreach (var text in _infoLines)
            {
                GUI.Label(new Rect(x + 10 * s, rowY, width - 20 * s, line), text, _slotName);
                rowY += line;
            }
            return null;
        }

        // items.json의 category를 한국어로. 모르는 종류면 null(줄을 빼 둔다).
        private static string CategoryName(ResourceType type)
        {
            var def = ItemDatabase.Find(type);
            if (def == null) return null;
            switch (def.Category.ToString())
            {
                case "Material": return "재료";
                case "Tool": return "도구";
                case "Equipment": return "장비";
                case "Food": return "음식";
                case "Drink": return "마실 것";
                case "Placeable": return "설치물";
                case "Misc": return "기타";
                default: return null;
            }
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
                    DurabilityBar.Draw(rect, type, _equipment.DurabilityOf(slot), s);
                }
                else GUI.Label(rect, PlayerEquipment.Korean(slot), _slotHint);
                if (!over || ItemDrag.Active) continue;
                string wear = worn ? DurabilityBar.Text(type, _equipment.DurabilityOf(slot)) : null;
                var effect = worn ? TravelWear.EffectText(type) : null;
                hover = !worn ? PlayerEquipment.Korean(slot) + " · 비어 있음 (가방의 복장을 끌어다 놓거나 좌클릭하면 입어요)"
                    : PlayerEquipment.Korean(slot) + " · " + ResourceTypeNames.Korean(type) + (wear != null ? "  ·  " + wear : "") + (effect != null ? "   ·   " + effect : "") + "   ·   우클릭 또는 가방으로 드래그: 벗기";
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
            // 시안 모양(둥근 칸, 머리줄 금색 밑줄)은 Shared GameUi에서 그린다.
            GameUi.WindowFill(rect, color, color == HeaderColor, color == SlotColor || color == SlotHover);
        }
    }
}
