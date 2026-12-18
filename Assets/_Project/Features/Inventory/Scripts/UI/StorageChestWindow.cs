using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 보관 상자 창. 상자 가까이서 E를 짧게 누르면 가방 창과 함께 열려, 가방 오른쪽에 상자 16칸이 붙는다.
    /// - 가방 칸 좌클릭: 그 칸을 통째로 상자에 넣기, 우클릭: 1개만 넣기 (또는 상자 창으로 드래그, Shift는 절반)
    /// - 상자 칸 좌클릭: 통째로 가방에 꺼내기, 우클릭: 1개만 꺼내기 (또는 가방·퀵슬롯으로 드래그)
    ///   드래그를 놓는 판정은 InventoryWindow가 한다(ItemDrag).
    /// - 가방 창을 닫거나 상자에서 멀어지면 닫힌다.
    /// E는 사냥(줍기·손질·모닥불)과 건설도 쓰므로, 그쪽이 E를 쓰려는 중(IConstructionWorker.IsBusy)이면 상자를 열지 않는다.
    /// </summary>
    [RequireComponent(typeof(InventoryWindow))]
    public class StorageChestWindow : MonoBehaviour
    {
        private const int Columns = 4;
        // 짧게 눌렀다 뗐을 때만 연다(길게 누르기는 손질이 쓴다).
        private const float TapSeconds = .35f;
        // 열린 상자에서 이만큼 멀어지면 닫는다(상자 가장자리에서, m).
        private const float CloseRange = 3f;
        private static readonly Color PanelColor = new Color(.055f, .075f, .075f, .92f);
        private static readonly Color HeaderColor = new Color(.11f, .14f, .13f, 1);
        private static readonly Color SlotColor = new Color(.13f, .16f, .15f, 1);
        private static readonly Color SlotHover = new Color(.22f, .26f, .24f, 1);
        private static readonly Color Accent = new Color(1f, .78f, .45f);

        private InventoryWindow _window;
        private PlayerInventory _bag;
        private IConstructionWorker _worker;
        private StorageChest _chest;
        private float _pressedAt = -1;
        private GUIStyle _title, _count, _name, _footer, _prompt;

        public StorageChest Current => _chest;
        /// <summary>마지막으로 그린 상자 창 자리. 열려 있지 않으면 크기 0.</summary>
        public static Rect PanelRect { get; private set; }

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
            bool can = ReferenceEquals(_chest, null) && !PlayerFocus.CursorWanted && !PlayerFocus.InteractTaken && !(_worker != null && _worker.IsBusy);
            var chest = can ? StorageChest.Nearest(transform.position) : null;
            _outline.Set(chest != null ? chest.gameObject : null);
        }

        private void Update()
        {
            // 사냥 쪽 일꾼은 시작 뒤에 붙을 수 있어 늦게 찾는다.
            if (_worker == null) _worker = GetComponent<IConstructionWorker>();
            // 철거된 상자는 Unity에서 null처럼 보이므로 참조 자체로 열려 있는지 본다.
            if (!ReferenceEquals(_chest, null))
            {
                if (_chest == null || !_window.IsOpen || _chest.DistanceTo(transform.position) > CloseRange) Close();
                return;
            }
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.eKey.wasPressedThisFrame) _pressedAt = Time.unscaledTime;
            if (!keyboard.eKey.wasReleasedThisFrame || _pressedAt < 0) return;
            bool tap = Time.unscaledTime - _pressedAt <= TapSeconds;
            _pressedAt = -1;
            // 연료통을 줍거나 들고 있는 중이면 E는 그쪽 것이다.
            if (!tap || PlayerFocus.CursorWanted || PlayerFocus.InteractTaken || (_worker != null && _worker.IsBusy)) return;
            // 작업대도 가까이 있으면 E는 작업대 몫이다. WorkbenchWindow가 작업대를 열면서 이 상자도 옆에 붙인다(12-18).
            if (WorkbenchWindow.Nearest(transform.position) != null) return;
            var chest = StorageChest.Nearest(transform.position);
            if (chest != null) Open(chest);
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
            // 상자 가까이 있으면 화면 아래에 알려 준다(창이 닫혀 있을 때).
            if (_chest == null || !_window.IsOpen) PanelRect = default;
            if (_chest == null)
            {
                if (!ReferenceEquals(_chest, null)) return;
                if (Event.current.type != EventType.Repaint || PlayerFocus.CursorWanted || (_worker != null && _worker.IsBusy)) return;
                bool nearChest = StorageChest.Nearest(transform.position) != null;
                var bench = WorkbenchWindow.Nearest(transform.position);
                bool nearBench = bench != null;
                bool besideChest = nearBench && WorkbenchWindow.ChestBeside(bench, transform.position) != null;
                string prompt = nearBench ? (besideChest ?"[E 짧게] 작업대 쓰기 (옆 보관 상자도 같이 열림)" : "[E 짧게] 작업대 쓰기")
                    : nearChest ? "[E 짧게] 보관 상자 열기"
                    : Workbench.Near(transform.position) ? "[E 짧게] 작업대 쓰기" : null;
                if (prompt == null) return;
                MakeStyles();
                float u = Scale;
                _prompt.fontSize = Mathf.RoundToInt(15 * u);
                var rect = new Rect(0, Screen.height - 96 * u, Screen.width, 24 * u);
                GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), "<color=#000000BB>" + prompt + "</color>", _prompt);
                GUI.Label(rect, prompt, _prompt);
                return;
            }
            if (!_window.IsOpen) return;
            MakeStyles();
            // 가방 창과 같은 배율(화면이 좁으면 가방 창이 둘 다 들어가게 줄인 값)로 그린다.
            float s = InventoryWindow.WindowScale;
            _title.fontSize = Mathf.RoundToInt(18 * s);
            _count.fontSize = Mathf.RoundToInt(15 * s);
            _name.fontSize = Mathf.RoundToInt(12 * s);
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
            Draw(panel, PanelColor);

            var head = new Rect(panel.x + pad, panel.y + pad, gridWidth, header - 6 * s);
            Draw(head, HeaderColor);
            GUI.Label(new Rect(head.x + 10 * s, head.y, head.width - 20 * s, head.height),
                _chest.DisplayName + "  " + _chest.UsedSlots + " / " + StorageChest.SlotCount + "칸", _title);

            var e = Event.current;
            string hover = null;
            float top = panel.y + pad + header;
            for (int i = 0; i < StorageChest.SlotCount; i++)
            {
                int c = i % Columns, r = i / Columns;
                var rect = new Rect(panel.x + pad + c * (cell + gap), top + r * (cell + gap), cell, cell);
                bool over = rect.Contains(e.mousePosition);
                var slot = _chest.GetSlot(i);
                Draw(rect, over ? SlotHover : SlotColor);
                if (slot.Empty) continue;
                ItemIcons.Draw(new Rect(rect.x + 8 * s, rect.y + 8 * s, rect.width - 16 * s, rect.height - 30 * s), slot.Type,
                    ItemDrag.IsDragging(ItemDrag.Source.Chest, i) ? .3f : 1f);
                GUI.Label(new Rect(rect.x, rect.yMax - 22 * s, rect.width - 5 * s, 20 * s), slot.Count.ToString(), _count);
                GUI.Label(new Rect(rect.x + 5 * s, rect.yMax - 22 * s, rect.width, 20 * s), ResourceTypeNames.Korean(slot.Type), _name);
                DurabilityBar.Draw(rect, slot.Type, slot.Durability, s);
                if (!over) continue;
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
                hover ?? "가방 칸 좌클릭·드래그: 상자에 넣기 · 우클릭: 1개 넣기\n상자에서 멀어지거나 Tab: 닫기", _footer);
        }

        private void MakeStyles()
        {
            if (_title != null) return;
            var font = _window != null ? _window.Font : null;
            _title = new GUIStyle(GUI.skin.label) { font = font, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _title.normal.textColor = Accent;
            _count = new GUIStyle(GUI.skin.label) { font = font, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight };
            _count.normal.textColor = Color.white;
            _name = new GUIStyle(GUI.skin.label) { font = font, alignment = TextAnchor.MiddleLeft };
            _name.normal.textColor = new Color(1, 1, 1, .75f);
            _footer = new GUIStyle(GUI.skin.label) { font = font, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            _footer.normal.textColor = new Color(.7f, .74f, .72f);
            _prompt = new GUIStyle(GUI.skin.label) { font = font, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true };
            _prompt.normal.textColor = Color.white;
        }

        private static void Draw(Rect rect, Color color)
        {
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
