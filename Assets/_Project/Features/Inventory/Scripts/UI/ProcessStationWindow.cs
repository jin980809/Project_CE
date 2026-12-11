using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 모닥불·증류기 창(12-10 사용자 요청: "모닥불은 창고처럼"). 시설 가까이서 E를 짧게 누르면 가방 창과 같이 열리고,
    /// 가방 오른쪽에 시설 칸이 붙는다(보관 상자 창과 같은 자리).
    /// - 가방 칸 좌클릭·드래그: 그 칸을 통째로 시설 빈 칸에 넣기(넣을 수 없는 것이면 안내만).
    /// - 시설 칸 좌클릭: 다 됐으면 나온 것을 모두 가방에, 아직이면 넣은 것을 그대로 돌려받기.
    /// - 시간은 칸마다 넣은 때부터 잰다(ProcessStation).
    /// 모닥불은 걸이 아래 칸과 불, 증류기는 위에 넣는 칸·아래에 나오는 것(정제수·소금)을 그린다(사용자 스케치).
    /// E는 사냥(손질·다 끓은 물 꺼내기)·건설도 쓰므로 보관 상자 창과 같은 조건으로 양보한다. 상자·작업대가 더 가까우면 그쪽이 먼저다.
    /// </summary>
    [RequireComponent(typeof(InventoryWindow))]
    public class ProcessStationWindow : MonoBehaviour
    {
        private const float TapSeconds = .35f;
        private const float CloseRange = 3f;
        private static readonly Color PanelColor = new Color(.055f, .075f, .075f, .92f);
        private static readonly Color HeaderColor = new Color(.11f, .14f, .13f, 1);
        private static readonly Color SlotColor = new Color(.13f, .16f, .15f, 1);
        private static readonly Color SlotHover = new Color(.22f, .26f, .24f, 1);
        private static readonly Color Accent = new Color(1f, .78f, .45f);
        private static readonly Color Ready = new Color(.55f, .86f, .52f, 1f);
        private static readonly Color Burning = new Color(.85f, .25f, .15f, 1f);
        private static readonly Color Wood = new Color(.42f, .27f, .15f);
        private static readonly Color Ash = new Color(.25f, .23f, .22f);

        private InventoryWindow _window;
        private PlayerInventory _bag;
        private IConstructionWorker _worker;
        private ProcessStation _station;
        private float _pressedAt = -1;
        private string _notice;
        private float _noticeUntil;
        private GUIStyle _title, _count, _name, _footer, _prompt, _center;
        private readonly List<ResourceCost> _preview = new List<ResourceCost>();

        public ProcessStation Current => _station;
        /// <summary>마지막으로 그린 창 자리(드래그를 놓았는지 볼 때). 열려 있지 않으면 크기 0.</summary>
        public static Rect PanelRect { get; private set; }

        private float Scale => Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);

        private void Awake()
        {
            _window = GetComponent<InventoryWindow>();
            _bag = GetComponent<PlayerInventory>();
            _worker = GetComponent<IConstructionWorker>();
        }

        private void OnDisable()
        {
            _outline.Clear();
            Close();
        }

        // E로 열 수 있는 가장 가까운 시설(모닥불·증류기 등)에 흰 테두리(12-11). 보관 상자·작업대가 가까우면 E는 그쪽 몫이라 그리지 않는다.
        // 모닥불은 화덕만(ProcessStation.OutlineBody).
        private readonly OutlineMarker _outline = new OutlineMarker();

        private void LateUpdate()
        {
            bool can = ReferenceEquals(_station, null) && !PlayerFocus.CursorWanted && !PlayerFocus.InteractTaken && !(_worker != null && _worker.IsBusy)
                && StorageChest.Nearest(transform.position) == null && WorkbenchWindow.Nearest(transform.position) == null;
            var station = can ? ProcessStation.Nearest(transform.position) : null;
            _outline.Set(station == null ? null : station.OutlineBody != null ? station.OutlineBody : station.gameObject);
        }

        private void Update()
        {
            if (_worker == null) _worker = GetComponent<IConstructionWorker>();
            if (!ReferenceEquals(_station, null))
            {
                if (_station == null || !_station.isActiveAndEnabled || !_window.IsOpen || _station.DistanceTo(transform.position) > CloseRange) Close();
                return;
            }
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.eKey.wasPressedThisFrame) _pressedAt = Time.unscaledTime;
            if (!keyboard.eKey.wasReleasedThisFrame || _pressedAt < 0) return;
            bool tap = Time.unscaledTime - _pressedAt <= TapSeconds;
            _pressedAt = -1;
            if (!tap || PlayerFocus.CursorWanted || PlayerFocus.InteractTaken || (_worker != null && _worker.IsBusy)) return;
            if (StorageChest.Nearest(transform.position) != null || WorkbenchWindow.Nearest(transform.position) != null) return;
            var station = ProcessStation.Nearest(transform.position);
            if (station != null) Open(station);
        }

        private void Open(ProcessStation station)
        {
            _station = station;
            InventoryWindow.BagSlotClick = PutFromBag;
            _window.Open();
        }

        private void Close()
        {
            _station = null;
            if (InventoryWindow.BagSlotClick == (System.Func<PlayerInventory, int, bool>)PutFromBag) InventoryWindow.BagSlotClick = null;
            if (PanelRect.width > 0) InventoryWindow.ExtraWidth = 0;
            PanelRect = default;
        }

        private bool PutFromBag(PlayerInventory bag, int index)
        {
            if (_station == null) return false;
            Put(index, 0);
            return true;
        }

        /// <summary>드래그로 가방 칸의 amount개(0이면 통째로)를 시설에 넣는다.</summary>
        public void PutDragged(int index, int amount)
        {
            if (_station != null) Put(index, amount);
        }

        private void Put(int index, int amount)
        {
            var slot = _bag.GetSlot(index);
            if (slot.Empty) return;
            var recipe = _station.RecipeFor(slot.Type);
            if (recipe == null)
            {
                Notice(ResourceTypeNames.Korean(slot.Type) + "은(는) 넣을 수 없어요 · " + _station.Accepts);
                return;
            }
            int want = amount <= 0 ? slot.Count : Mathf.Min(amount, slot.Count);
            want = Mathf.Min(want, _station.SlotStack);
            want -= want % recipe.InputCount;
            if (want <= 0)
            {
                Notice(ResourceTypeNames.Korean(slot.Type) + "은(는) " + recipe.InputCount + "개씩 넣어요");
                return;
            }
            if (!_station.HasFreeSlot())
            {
                Notice("빈 칸이 없어요");
                return;
            }
            int taken = _bag.TakeFrom(index, want);
            // 멀티: 가방에서 먼저 빼고 방장에게 맡긴다. 못 들어간 것은 방장이 돌려준다(보관 상자와 같은 길).
            if (ProcessStation.Net != null)
            {
                ProcessStation.Net.RequestPut(_station, slot.Type, taken);
                return;
            }
            int put = _station.Put(slot.Type, taken);
            if (put < taken) Return(slot.Type, taken - put);
            if (put <= 0) Notice("빈 칸이 없어요");
        }

        private void TakeOut(int index)
        {
            if (ProcessStation.Net != null)
            {
                ProcessStation.Net.RequestTake(_station, index);
                return;
            }
            bool done = _station.Done(index);
            var got = _station.Take(index);
            if (got.Count == 0) return;
            var text = new System.Text.StringBuilder();
            foreach (var c in got)
            {
                if (c.Amount <= 0) continue;
                Return(c.Type, c.Amount);
                if (text.Length > 0) text.Append(", ");
                text.Append(ResourceTypeNames.Korean(c.Type)).Append(' ').Append(c.Amount);
            }
            Notice((done ? "+" : "돌려받음: ") + text);
        }

        private void Return(ResourceType type, int amount)
        {
            int added = _bag.Add(type, amount);
            if (added < amount)
                GroundItem.Spawn(type, amount - added, transform.position + transform.forward * .4f + Vector3.up, Vector3.up * 2);
        }

        private void Notice(string text)
        {
            _notice = text;
            _noticeUntil = Time.unscaledTime + 2.5f;
        }

        private void OnGUI()
        {
            if (_station == null || !_window.IsOpen) PanelRect = default;
            if (_station == null)
            {
                if (!ReferenceEquals(_station, null)) return;
                if (Event.current.type != EventType.Repaint || PlayerFocus.CursorWanted || (_worker != null && _worker.IsBusy)) return;
                if (StorageChest.Nearest(transform.position) != null || Workbench.Near(transform.position)) return;
                var near = ProcessStation.Nearest(transform.position);
                if (near == null) return;
                MakeStyles();
                float u = Scale;
                _prompt.fontSize = Mathf.RoundToInt(15 * u);
                string prompt = "[E 짧게] " + near.Title + " 열기";
                var rect = new Rect(0, Screen.height - 96 * u, Screen.width, 24 * u);
                GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), "<color=#000000BB>" + prompt + "</color>", _prompt);
                GUI.Label(rect, prompt, _prompt);
                return;
            }
            if (!_window.IsOpen) return;
            MakeStyles();
            float s = Scale;
            _title.fontSize = Mathf.RoundToInt(18 * s);
            _count.fontSize = Mathf.RoundToInt(15 * s);
            _name.fontSize = Mathf.RoundToInt(12 * s);
            _footer.fontSize = Mathf.RoundToInt(13 * s);
            _center.fontSize = Mathf.RoundToInt(13 * s);

            int n = _station.SlotCount;
            float pad = 16 * s, cell = 62 * s, gap = 8 * s, header = 34 * s, between = 12 * s;
            float gridWidth = n * cell + (n - 1) * gap;
            float width = pad * 2 + Mathf.Max(gridWidth, 4 * cell + 3 * gap);
            bool still = _station.Style == ProcessStation.Look.Still;
            float bodyHeight = still ? cell * 2 + 70 * s : cell + 120 * s;
            float height = pad * 2 + header + bodyHeight + 60 * s;
            InventoryWindow.ExtraWidth = width + between;
            var bagPanel = InventoryWindow.LastPanel;
            var panel = new Rect(bagPanel.xMax + between, bagPanel.y > 0 ? bagPanel.y : (Screen.height - height) * .5f, width, height);
            PanelRect = panel;
            Fill(panel, PanelColor);
            var head = new Rect(panel.x + pad, panel.y + pad, width - pad * 2, header - 6 * s);
            Fill(head, HeaderColor);
            GUI.Label(new Rect(head.x + 10 * s, head.y, head.width - 20 * s, head.height), _station.Title, _title);

            var e = Event.current;
            float left = panel.x + (width - gridWidth) * .5f, top = panel.y + pad + header + 8 * s;
            string hover = still ? DrawStill(left, top, cell, gap, s, e) : DrawFire(left, top, cell, gap, gridWidth, s, e);
            string message = Time.unscaledTime < _noticeUntil ? _notice : null;
            GUI.Label(new Rect(panel.x + pad * .5f, panel.yMax - pad - 44 * s, width - pad, 44 * s),
                message ?? hover ?? (_station.Accepts + "\n가방 칸 좌클릭·드래그: 넣기  ·  멀어지거나 Tab: 닫기"), _footer);
        }

        // 모닥불: 걸이(가로대) 아래에 칸이 매달려 있고 그 밑에 장작과 불꽃.
        private string DrawFire(float left, float top, float cell, float gap, float gridWidth, float s, Event e)
        {
            float barY = top + 6 * s;
            Fill(new Rect(left - 14 * s, barY, gridWidth + 28 * s, 7 * s), Wood);
            Fill(new Rect(left - 16 * s, barY - 4 * s, 6 * s, cell + 70 * s), Wood * .85f);
            Fill(new Rect(left + gridWidth + 10 * s, barY - 4 * s, 6 * s, cell + 70 * s), Wood * .85f);
            string hover = null;
            float slotTop = barY + 18 * s;
            for (int i = 0; i < _station.SlotCount; i++)
            {
                var rect = new Rect(left + i * (cell + gap), slotTop, cell, cell);
                // 걸이에서 칸까지 줄
                Fill(new Rect(rect.center.x - 1 * s, barY + 7 * s, 2 * s, slotTop - barY - 7 * s), new Color(.75f, .7f, .6f));
                hover = DrawSlot(rect, i, s, e) ?? hover;
            }
            // 장작과 불꽃(흔들리는 막대 몇 개)
            float fireTop = slotTop + cell + 22 * s, fireWidth = gridWidth * .7f, fx = left + (gridWidth - fireWidth) * .5f;
            float t = Time.unscaledTime;
            // 불이 꺼져 있으면 불꽃 대신 꺼졌다고 쓴다(굽기가 멈춤).
            for (int k = 0; k < 7 && _station.IsRunning; k++)
            {
                float h = (18 + 14 * Mathf.Abs(Mathf.Sin(t * 3.1f + k * 1.7f))) * s;
                float w = fireWidth / 9f;
                var flame = new Rect(fx + w * (k + 1), fireTop + 30 * s - h, w * .8f, h);
                Fill(flame, Color.Lerp(new Color(1f, .45f, .1f, .9f), new Color(1f, .85f, .3f, .9f), (k % 3) / 2f));
            }
            Fill(new Rect(fx, fireTop + 30 * s, fireWidth, 8 * s), Wood);
            Fill(new Rect(fx + 10 * s, fireTop + 38 * s, fireWidth - 20 * s, 6 * s), Ash);
            if (!_station.IsRunning)
            {
                _center.normal.textColor = new Color(1f, .6f, .5f, .9f);
                GUI.Label(new Rect(fx, fireTop, fireWidth, 30 * s), _station.PausedText, _center);
            }
            return hover;
        }

        // 증류기: 위 줄은 넣는 칸(바닷물), 아래 줄은 나올 것(정제수 · 옆에 소금).
        private string DrawStill(float left, float top, float cell, float gap, float s, Event e)
        {
            string hover = null;
            for (int i = 0; i < _station.SlotCount; i++)
            {
                var rect = new Rect(left + i * (cell + gap), top, cell, cell);
                hover = DrawSlot(rect, i, s, e) ?? hover;
                // 관(아래로) 과 나올 것
                Fill(new Rect(rect.center.x - 2 * s, rect.yMax + 14 * s, 4 * s, 18 * s), new Color(.62f, .5f, .32f));
                var outRect = new Rect(rect.x, rect.yMax + 34 * s, cell, cell);
                Fill(outRect, new Color(.1f, .13f, .13f, 1));
                _station.Preview(i, _preview);
                bool done = _station.Done(i);
                for (int k = 0; k < _preview.Count && k < 3; k++)
                {
                    var c = _preview[k];
                    var icon = k == 0
                        ? new Rect(outRect.x + 4 * s, outRect.y + 4 * s, cell * .6f, cell * .6f)
                        : new Rect(outRect.xMax - cell * .36f - 2 * s, outRect.y + 2 * s + (k - 1) * cell * .38f, cell * .34f, cell * .34f);
                    ItemIcons.Draw(icon, c.Type, done ? 1f : .3f);
                }
                if (_preview.Count == 0)
                {
                    _center.normal.textColor = new Color(1, 1, 1, .25f);
                    GUI.Label(outRect, "정제수\n소금", _center);
                }
            }
            return hover;
        }

        private string DrawSlot(Rect rect, int i, float s, Event e)
        {
            bool over = rect.Contains(e.mousePosition);
            var slot = _station.GetSlot(i);
            Fill(rect, over && ItemDrag.Active ? new Color(Accent.r, Accent.g, Accent.b, .35f) : over ? SlotHover : SlotColor);
            if (slot.Empty)
            {
                _center.normal.textColor = new Color(1, 1, 1, .25f);
                GUI.Label(rect, "빈 칸", _center);
                return over && !ItemDrag.Pending ? "빈 칸 · 가방 칸을 좌클릭하거나 끌어다 놓으세요" : null;
            }
            bool done = _station.Done(i);
            var shown = slot.Type;
            if (done)
            {
                _station.Preview(i, _preview);
                if (_preview.Count > 0) shown = _preview[0].Type;
            }
            ItemIcons.Draw(new Rect(rect.x + 8 * s, rect.y + 6 * s, rect.width - 16 * s, rect.height - 28 * s), shown);
            GUI.Label(new Rect(rect.x, rect.yMax - 22 * s, rect.width - 5 * s, 20 * s), slot.Count.ToString(), _count);
            // 진행 막대(칸 아래)
            var bar = new Rect(rect.x, rect.yMax + 3 * s, rect.width, 6 * s);
            Fill(bar, new Color(0, 0, 0, .5f));
            var stage = _station.StageOf(i);
            Fill(new Rect(bar.x, bar.y, bar.width * _station.Progress(i), bar.height), done ? Ready : Accent);
            // 다 된 뒤 타 들어가는 만큼 빨갛게 덮는다(모닥불 고기).
            float burn = _station.BurnProgress(i);
            if (burn > 0f) Fill(new Rect(bar.x, bar.y, bar.width * burn, bar.height), Burning);
            if (!over || ItemDrag.Pending) return null;
            string name = ResourceTypeNames.Korean(slot.Type) + " " + slot.Count;
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                TakeOut(i);
                e.Use();
            }
            string paused = _station.IsRunning ? "" : " · " + _station.PausedText;
            switch (stage)
            {
                case ProcessStation.Stage.Burnt:
                    return name + " · 탔어요 · 좌클릭: 꺼내기";
                case ProcessStation.Stage.Done:
                    return _station.GetSlot(i).Recipe.BurnSeconds > 0f
                        ? name + " · 다 됐어요(" + Mathf.CeilToInt(_station.Remaining(i)) + "초 뒤 탐)" + paused + " · 좌클릭: 꺼내기"
                        : name + " · 다 됐어요 · 좌클릭: 꺼내기";
                default:
                    return name + " · " + Mathf.CeilToInt(_station.Remaining(i)) + "초 남음" + paused + " · 좌클릭: 그대로 돌려받기";
            }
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
            _center = new GUIStyle(GUI.skin.label) { font = font, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        }

        private static void Fill(Rect rect, Color color)
        {
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
