using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 보관 상자 창. 상자 가까이서 E를 짧게 누르면 가방 창과 함께 열려, 가방 오른쪽에 상자 칸이 붙는다.
    /// - 가방 칸 좌클릭: 그 칸을 통째로 상자에 넣기, 우클릭: 1개만 넣기 (또는 상자 창으로 드래그, Shift는 절반)
    /// - 상자 칸 좌클릭: 통째로 가방에 꺼내기, 우클릭: 1개만 꺼내기 (또는 가방·퀵슬롯으로 드래그)
    ///   드래그를 놓는 판정은 InventoryWindow가 한다(ItemDrag).
    /// - 가방 창을 닫거나 상자에서 멀어지면 닫힌다.
    /// E는 여러 기능이 같이 쓰므로, 이 상자가 E 대상으로 골라졌을 때만(InteractArbiter) 연다.
    /// </summary>
    [RequireComponent(typeof(InventoryWindow))]
    public class StorageChestWindow : MonoBehaviour
    {
        private const int Columns = 4;
        // 짧게 눌렀다 뗐을 때만 연다(길게 누르기는 손질이 쓴다).
        private const float TapSeconds = .35f;
        // 열린 상자에서 이만큼 멀어지면 닫는다(상자 가장자리에서, m).
        private const float CloseRange = 3f;
        private static readonly Color HeaderColor = new Color(.17f, .115f, .075f, 1);
        private static readonly Color SlotColor = GameUi.Slot;
        private static readonly Color SlotHover = GameUi.SlotHover;

        private InventoryWindow _window;
        private PlayerInventory _bag;
        private IConstructionWorker _worker;
        private StorageChest _chest;
        private float _pressedAt = -1;
        private GUIStyle _title, _count, _footer;

        public StorageChest Current => _chest;
        /// <summary>마지막으로 그린 상자 창 자리. 열려 있지 않으면 크기 0.</summary>
        public static Rect PanelRect { get; private set; }

        // 커서를 올린 상자 칸(없으면 -1)과 그 자리. 정보 카드는 InventoryWindow가 그린다.
        private int _hoverSlot = -1;
        private Rect _hoverRect;

        /// <summary>커서를 올린 상자 칸의 아이템과 화면 자리. 빈 칸이거나 가리킨 칸이 없으면 false.</summary>
        public bool TryGetHover(out PlayerInventory.Slot slot, out Rect rect)
        {
            slot = default;
            rect = _hoverRect;
            if (_chest == null || _hoverSlot < 0) return false;
            slot = _chest.GetSlot(_hoverSlot);
            return !slot.Empty;
        }

        private float Scale => Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);

        private void Awake()
        {
            _window = GetComponent<InventoryWindow>();
            _bag = GetComponent<PlayerInventory>();
            _worker = GetComponent<IConstructionWorker>();
            StorageChest.LocalBag = _bag;
        }

        private void OnDisable()
        {
            _outline.Clear();
            Close();
        }

        // E로 열 수 있는 가장 가까운 보관 상자에 흰 테두리(12-11). 열려 있거나 E를 다른 데서 쓰는 중이면 뗀다.
        private readonly OutlineMarker _outline = new OutlineMarker();

        private void LateUpdate()
        {
            _outline.Set(Offered != null ? Offered.gameObject : null);
        }

        private readonly InteractOffer _offer = new InteractOffer(InteractKind.Facility);
        private StorageChest _near;
        private WorkbenchWindow _benchWindow;

        // 지금 E로 열 상자. E가 다른 것 몫이면 null.
        private StorageChest Offered => _near != null && _offer.Wins ? _near : null;

        private void Update()
        {
            // 사냥 쪽 일꾼은 시작 뒤에 붙을 수 있어 늦게 찾는다.
            if (_worker == null) _worker = GetComponent<IConstructionWorker>();
            _near = null;
            // 철거된 상자는 Unity에서 null처럼 보이므로 참조 자체로 열려 있는지 본다.
            if (!ReferenceEquals(_chest, null))
            {
                if (_chest == null || !_window.IsOpen || _chest.DistanceTo(transform.position) > CloseRange) Close();
                return;
            }
            // 작업대가 옆에 있어도 상자를 보고 있으면 상자를 연다(12-23 사용자). 작업대를 열면 이 상자도 옆에 붙는 것(12-18)은 그대로다.
            if (!PlayerFocus.InteractTaken && !(_worker != null && _worker.IsBusy))
                _near = StorageChest.Nearest(transform.position);
            if (_near != null)
            {
                InteractFacing.FrontOf(_near.transform, StorageChest.Size, out float angle);
                _offer.Show(angle, _near.DistanceTo(transform.position));
            }
            if (GameKeys.Pressed(GameAction.Interact)) _pressedAt = Time.unscaledTime;
            if (!GameKeys.Released(GameAction.Interact) || _pressedAt < 0) return;
            bool tap = Time.unscaledTime - _pressedAt <= TapSeconds;
            _pressedAt = -1;
            if (tap && Offered != null) Open(_near);
        }

        private void Open(StorageChest chest)
        {
            Attach(chest);
            _window.Open();
        }

        /// <summary>가방 창 탭은 그대로 두고 상자 칸만 붙인다(작업대를 열 때 옆 상자를 같이 띄우는 데 씀).</summary>
        public void Attach(StorageChest chest)
        {
            if (chest == null) return;
            _chest = chest;
            StorageChest.LocalBag = _bag;
            InventoryWindow.BagSlotClick = PutFromBag;
            InventoryWindow.BagSlotRightClick = PutOneFromBag;
        }

        private void Close()
        {
            _chest = null;
            _hoverSlot = -1;
            if (InventoryWindow.BagSlotClick == (System.Func<PlayerInventory, int, bool>)PutFromBag) InventoryWindow.BagSlotClick = null;
            if (InventoryWindow.BagSlotRightClick == (System.Func<PlayerInventory, int, bool>)PutOneFromBag) InventoryWindow.BagSlotRightClick = null;
            InventoryWindow.ExtraWidth = 0;
        }

        private bool PutFromBag(PlayerInventory bag, int index)
        {
            if (_chest == null) return false;
            _chest.PutFromBag(bag, index);
            return true;
        }

        private bool PutOneFromBag(PlayerInventory bag, int index)
        {
            if (_chest == null) return false;
            _chest.PutFromBag(bag, index, 1);
            return true;
        }

        /// <summary>드래그로 가방 칸의 amount개(0이면 통째로)를 상자에 넣는다.</summary>
        public void PutDragged(int index, int amount)
        {
            if (_chest != null) _chest.PutFromBag(_bag, index, amount);
        }

        /// <summary>드래그로 상자 칸에서 amount개를 가방에 꺼낸다(가방의 자리는 정하지 않음: 같은 칸 → 퀵슬롯 → 가방 순서).</summary>
        public void TakeDragged(int index, int amount)
        {
            if (_chest != null) _chest.TakeToBag(_bag, index, amount);
        }

        private void OnGUI()
        {
            if (ProjectCE.Shared.UI.GameUi.Covered) return;
            // 상자 가까이 있으면 화면 아래에 알려 준다(창이 닫혀 있을 때).
            if (_chest == null || !_window.IsOpen) PanelRect = default;
            if (_chest == null)
            {
                if (!ReferenceEquals(_chest, null)) return;
                if (Event.current.type != EventType.Repaint) return;
                if (_benchWindow == null) _benchWindow = GetComponent<WorkbenchWindow>();
                // 12-21 피드백: 화면 아래 "[E 짧게] 작업대 쓰기" 글자 대신 E로 열릴 작업대·상자 옆에 동그란 E와 짧은 설명을 띄운다.
                var bench = _benchWindow != null ? _benchWindow.Offered : null;
                Transform target = bench != null ? bench.transform : Offered != null ? Offered.transform : null;
                if (target != null) GameUi.WorldKey(target, label: bench != null ? "작업대 쓰기" : "상자 열기");
                return;
            }
            if (!_window.IsOpen) return;
            MakeStyles();
            // 가방 창과 같은 배율(화면이 좁으면 가방 창이 둘 다 들어가게 줄인 값)로 그린다.
            float s = InventoryWindow.WindowScale;
            _title.fontSize = Mathf.RoundToInt(18 * s);
            _count.fontSize = Mathf.RoundToInt(15 * s);
            _footer.fontSize = Mathf.RoundToInt(13 * s);

            float pad = 16 * s, cell = 62 * s, gap = 6 * s, header = 34 * s, between = 12 * s;
            int rows = Mathf.CeilToInt(StorageChest.SlotCount / (float)Columns);
            float gridWidth = Columns * cell + (Columns - 1) * gap;
            float width = pad * 2 + gridWidth;
            // 가방 창을 이만큼 왼쪽으로 밀고, 그 오른쪽에 붙인다.
            InventoryWindow.ExtraWidth = width + between;
            var bagPanel = InventoryWindow.LastPanel;
            float height = pad * 2 + header + rows * cell + (rows - 1) * gap + 50 * s;
            var panel = new Rect(bagPanel.xMax + between, bagPanel.y > 0 ? bagPanel.y : (Screen.height - height) * .5f, width, height);
            PanelRect = panel;
            GameUi.Panel(panel); // 시안 상자(그라데이션 + 금색 테두리)

            var head = new Rect(panel.x + pad, panel.y + pad, gridWidth, header - 6 * s);
            Draw(head, HeaderColor);
            float headIcon = GameUi.HeaderIcon(head, "Chest");
            GUI.Label(new Rect(head.x + 10 * s + headIcon, head.y, head.width - 20 * s - headIcon, head.height),
                _chest.DisplayName + "  " + _chest.UsedSlots + " / " + StorageChest.SlotCount + "칸", _title);

            var e = Event.current;
            string hover = null;
            _hoverSlot = -1;
            float top = panel.y + pad + header;
            for (int i = 0; i < StorageChest.SlotCount; i++)
            {
                int c = i % Columns, r = i / Columns;
                var rect = new Rect(panel.x + pad + c * (cell + gap), top + r * (cell + gap), cell, cell);
                bool over = rect.Contains(e.mousePosition);
                var slot = _chest.GetSlot(i);
                Draw(rect, over ? SlotHover : SlotColor);
                if (slot.Empty) continue;
                ItemIcons.Draw(new Rect(rect.x + 8 * s, rect.y + 9 * s, rect.width - 16 * s, rect.height - 18 * s), slot.Type,
                    ItemDrag.IsDragging(ItemDrag.Source.Chest, i) ? .3f : 1f);
                GUI.Label(new Rect(rect.x, rect.yMax - 22 * s, rect.width - 5 * s, 20 * s), slot.Count.ToString(), _count);
                DurabilityBar.Draw(rect, slot.Type, slot.Durability, s);
                if (!over) continue;
                _hoverSlot = i;
                _hoverRect = rect;
                string wear = DurabilityBar.Text(slot.Type, slot.Durability);
                hover = ResourceTypeNames.Korean(slot.Type) + " " + slot.Count + (wear != null ? "  ·  " + wear : "")
                    + (_window.CraftTabOpen ? "   ·   좌클릭: 재료 1개 넣기 (Shift: 모자란 만큼)" : "   ·   좌클릭: 모두 꺼내기")
                    + "   ·   우클릭: 1개 꺼내기   ·   드래그: 가방으로";
                if (e.type != EventType.MouseDown || (e.button != 0 && e.button != 1)) continue;
                // 좌클릭은 눌러 두고 뗄 때 판정한다(그냥 떼면 모두 꺼내기, 끌면 드래그). 우클릭은 바로 1개.
                if (e.button == 0) ItemDrag.Press(ItemDrag.Source.Chest, i, slot.Type, slot.Count, e.shift, e.mousePosition);
                else _chest.TakeToBag(_bag, i, 1);
                e.Use();
            }
            GUI.Label(new Rect(panel.x, panel.yMax - pad - 34 * s, width, 40 * s),
                hover ?? "가방 칸 좌클릭·드래그: 상자에 넣기 · 우클릭: 1개 넣기\n상자에서 멀어지거나 " + GameKeys.Name(GameAction.Bag) + ": 닫기", _footer);
        }

        private void MakeStyles()
        {
            if (_title != null) return;
            _title = new GUIStyle(GUI.skin.label) { font = GameUi.BoldFont, alignment = TextAnchor.MiddleLeft };
            _title.normal.textColor = GameUi.Paper;
            _count = new GUIStyle(GUI.skin.label) { font = GameUi.BoldFont, alignment = TextAnchor.MiddleRight };
            _count.normal.textColor = Color.white;
            _footer = new GUIStyle(GUI.skin.label) { font = GameUi.Font, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            _footer.normal.textColor = GameUi.Muted;
        }

        private static void Draw(Rect rect, Color color)
        {
            // 시안 모양(둥근 칸, 머리줄 금색 밑줄)은 Shared GameUi에서 그린다.
            GameUi.WindowFill(rect, color, color == HeaderColor, color == SlotColor || color == SlotHover);
        }
    }
}
