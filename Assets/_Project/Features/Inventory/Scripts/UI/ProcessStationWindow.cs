using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 모닥불·증류기 창(12-10 사용자 요청: "모닥불은 창고처럼"). 시설 가까이서 E를 짧게 누르면 가방 창과 같이 열리고,
    /// 시설 창은 화면 가운데, 가방은 제작 탭 없이 가방 칸만 화면 오른쪽에 온다(12-11 사용자).
    /// - 가방 칸 좌클릭·드래그: 그 칸을 통째로 시설 빈 칸에 넣기(넣을 수 없는 것이면 안내만).
    /// - 시설 칸 좌클릭: 다 됐으면 나온 것을 모두 가방에, 아직이면 넣은 것을 그대로 돌려받기.
    /// - 시간은 칸마다 넣은 때부터 잰다(ProcessStation).
    /// 12-11 사용자: 한 번에 하나씩만 넣는다(칸마다 1개, 클릭·드래그 모두 1개). 모닥불 창에는 장작(나무)도 넣을 수 있다(불 연료 +2분).
    ///   장작 넣기는 그 모닥불의 FireSource.AddWood로 하고, 멀티에서는 연료가 는 것을 로컬 멀티 동기화가 방장에게 알린다(가방 창 장작 넣기와 같은 길).
    /// 모닥불은 걸이 아래 칸과 불, 증류기는 위에 넣는 칸·아래에 나오는 것(정제수·소금)을 그린다(사용자 스케치).
    /// E는 사냥(손질·다 끓은 물 꺼내기)·건설도 쓰므로 보관 상자 창과 같은 조건으로 양보한다. 상자·작업대가 더 가까우면 그쪽이 먼저다.
    /// </summary>
    [RequireComponent(typeof(InventoryWindow))]
    public class ProcessStationWindow : MonoBehaviour
    {
        private const float TapSeconds = .35f;
        private const float CloseRange = 3f;
        private static readonly Color HeaderColor = new Color(.17f, .115f, .075f, 1);
        private static readonly Color SlotColor = GameUi.Slot;
        private static readonly Color SlotHover = GameUi.SlotHover;
        private static readonly Color Accent = GameUi.Gold;
        private static readonly Color Ready = GameUi.Good;
        private static readonly Color Burning = new Color(.85f, .25f, .15f, 1f);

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
        // 모닥불은 화덕만(ProcessStation.OutlineBody). 불빛에 둘레 모래가 하얗게 타서 흰 테두리만으로는 안 보이므로 검은 테를 덧댄다(12-14).
        private readonly OutlineMarker _outline = new OutlineMarker();

        private void LateUpdate()
        {
            bool can = ReferenceEquals(_station, null) && !PlayerFocus.CursorWanted && !PlayerFocus.InteractTaken && !(_worker != null && _worker.IsBusy)
                && StorageChest.Nearest(transform.position) == null && WorkbenchWindow.Nearest(transform.position) == null;
            var station = can ? ProcessStation.Nearest(transform.position) : null;
            _outline.Set(station == null ? null : station.OutlineBody != null ? station.OutlineBody : station.gameObject,
                onBright: station != null && station.Style == ProcessStation.Look.Fire);
        }

        private void Update()
        {
            if (_worker == null) _worker = GetComponent<IConstructionWorker>();
            if (!ReferenceEquals(_station, null))
            {
                if (_station == null || !_station.isActiveAndEnabled || !_window.IsOpen || _station.DistanceTo(transform.position) > CloseRange) Close();
                return;
            }
            if (GameKeys.Pressed(GameAction.Interact)) _pressedAt = Time.unscaledTime;
            if (!GameKeys.Released(GameAction.Interact) || _pressedAt < 0) return;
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
            // 12-11 사용자: 시설 창이 열려 있으면 제작 탭 없이 가방만 오른쪽에, 시설 창은 가운데.
            InventoryWindow.StationMode = true;
            _window.Open();
        }

        private void Close()
        {
            _station = null;
            if (InventoryWindow.BagSlotClick == (System.Func<PlayerInventory, int, bool>)PutFromBag) InventoryWindow.BagSlotClick = null;
            InventoryWindow.StationMode = false;
            PanelRect = default;
        }

        private bool PutFromBag(PlayerInventory bag, int index)
        {
            if (_station == null) return false;
            // 칸마다 1개씩. Shift+클릭이면 빈 칸(장작은 불에 들어갈 만큼) 수만큼 여러 개 넣는다(12-11 사용자).
            int times = 1;
            if (!ItemDrag.Whole)
            {
                var slot = _bag.GetSlot(index);
                var fire = Fire;
                times = !slot.Empty && slot.Type == ResourceType.Wood && fire != null ? fire.WoodSpace : FreeSlots();
                times = Mathf.Max(1, times);
            }
            for (int k = 0; k < times && !_bag.GetSlot(index).Empty; k++) Put(index, 0);
            return true;
        }

        private int FreeSlots()
        {
            int free = 0;
            for (int i = 0; i < _station.SlotCount; i++)
                if (_station.GetSlot(i).Empty) free++;
            return free;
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
            if (slot.Type == ResourceType.Wood && Fire != null)
            {
                FeedWood(index);
                return;
            }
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
                _station.ReportUse(ProcessStation.Use.Put);
                return;
            }
            int put = _station.Put(slot.Type, taken);
            if (put < taken) Return(slot.Type, taken - put);
            if (put <= 0) Notice("빈 칸이 없어요");
            else _station.ReportUse(ProcessStation.Use.Put);
        }

        // 모닥불 창이면 그 모닥불의 불(같은 자리에 등록됨). 증류기 등은 null.
        private FireSource Fire => _station != null && _station.Style == ProcessStation.Look.Fire
            ? FireSource.NearestFeedable(_station.Position, .5f)
            : null;

        // 장작 1개를 불에 넣는다(가방에서 1개 빼고 연료 +2분).
        private void FeedWood(int index)
        {
            var fire = Fire;
            if (fire.WoodSpace <= 0)
            {
                Notice("장작이 가득 찼어요 (연료 " + FireSource.Duration(fire.Fuel) + ")");
                return;
            }
            if (_bag.TakeFrom(index, 1) <= 0) return;
            fire.AddWood(1);
            _station.ReportUse(ProcessStation.Use.Fuel);
            Notice("장작을 넣었어요 (연료 " + FireSource.Duration(fire.Fuel) + ")");
        }

        private void TakeOut(int index)
        {
            if (ProcessStation.Net != null)
            {
                ProcessStation.Net.RequestTake(_station, index);
                _station.ReportUse(ProcessStation.Use.Take);
                return;
            }
            bool done = _station.Done(index);
            var got = _station.Take(index);
            if (got.Count == 0) return;
            _station.ReportUse(ProcessStation.Use.Take);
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
                // 12-21 피드백: 화면 아래 "[E 짧게] … 열기" 글자 대신 시설 옆에 동그란 E와 짧은 설명을 띄운다.
                GameUi.WorldKey(near.transform, label: near.Title + " 열기");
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
            float pad = 16 * s, cell = 62 * s, gap = 8 * s, header = 34 * s;
            float gridWidth = n * cell + (n - 1) * gap;
            float width = pad * 2 + Mathf.Max(gridWidth, 4 * cell + 3 * gap);
            bool still = _station.Style == ProcessStation.Look.Still;
            float bodyHeight = still ? cell * 2 + 84 * s : cell * 1.8f + 130 * s;
            float height = pad * 2 + header + bodyHeight + 60 * s;
            // 화면 가운데(가방은 오른쪽 끝, InventoryWindow.StationMode). 가방과 같은 높이에서 시작한다.
            var bagPanel = InventoryWindow.LastPanel;
            var panel = new Rect((Screen.width - width) * .5f, bagPanel.y > 0 ? bagPanel.y : (Screen.height - height) * .5f, width, height);
            PanelRect = panel;
            GameUi.Panel(panel); // 시안 상자(그라데이션 + 금색 테두리)
            var head = new Rect(panel.x + pad, panel.y + pad, width - pad * 2, header - 6 * s);
            Fill(head, HeaderColor);
            // 시안 16·18 머리 아이콘: 정제기(증류)는 플라스크, 모닥불은 불.
            float headIcon = GameUi.HeaderIcon(head, still ? "Distiller" : "Campfire");
            GUI.Label(new Rect(head.x + 10 * s + headIcon, head.y, head.width - 20 * s - headIcon, head.height), _station.Title, _title);

            var e = Event.current;
            float left = panel.x + (width - gridWidth) * .5f, top = panel.y + pad + header + 8 * s;
            string hover = still ? DrawStill(panel.x + pad, width - pad * 2, top, cell, gap, s, e) : DrawFire(left, top, cell, gap, gridWidth, s, e);
            string message = Time.unscaledTime < _noticeUntil ? _notice : null;
            GUI.Label(new Rect(panel.x + pad * .5f, panel.yMax - pad - 44 * s, width - pad, 44 * s),
                message ?? hover ?? (_station.Accepts + "\n가방 칸 좌클릭·드래그: 1개 넣기  ·  Shift+클릭: 여러 개  ·  멀어지거나 " + GameKeys.Name(GameAction.Bag) + ": 닫기"), _footer);
        }

        // 모닥불: 걸이(가로대) 아래에 칸이 매달려 있고 그 밑에 불(왼쪽)과 장작 칸(오른쪽).
        // 12-22: 불꽃·장작을 색 막대로 그리던 것을 모닥불 아이템과 같은 그림으로 바꿨다.
        private string DrawFire(float left, float top, float cell, float gap, float gridWidth, float s, Event e)
        {
            float barY = top + 6 * s;
            const float fireSize = 96;
            float ground = barY + 18 * s + cell + 12 * s + fireSize * s;
            Plank(new Rect(left - 12 * s, barY - 5 * s, 8 * s, ground - barY + 2 * s), s);
            Plank(new Rect(left + gridWidth + 4 * s, barY - 5 * s, 8 * s, ground - barY + 2 * s), s);
            Plank(new Rect(left - 15 * s, barY, gridWidth + 30 * s, 10 * s), s);
            string hover = null;
            float slotTop = barY + 18 * s;
            for (int i = 0; i < _station.SlotCount; i++)
            {
                var rect = new Rect(left + i * (cell + gap), slotTop, cell, cell);
                // 걸이에서 칸까지 줄
                GameUi.Solid(new Rect(rect.center.x - 1.5f * s, barY + 9 * s, 3 * s, slotTop - barY - 8 * s), new Color(.24f, .15f, .08f));
                GameUi.Solid(new Rect(rect.center.x - .5f * s, barY + 9 * s, 1.2f * s, slotTop - barY - 8 * s), new Color(.8f, .68f, .46f));
                hover = DrawSlot(rect, i, s, e) ?? hover;
            }
            float fireTop = slotTop + cell + 12 * s;
            var fire = Fire;
            // 장작 칸이 있으면 불과 나란히 놓고 둘을 합쳐 가운데로, 없으면 불만 가운데.
            float pair = fire != null ? (fireSize + 14) * s + cell : fireSize * s;
            float fx = left + (gridWidth - pair) * .5f;
            DrawFlames(new Rect(fx, fireTop, fireSize * s, fireSize * s), s);
            if (!_station.IsRunning)
            {
                _center.normal.textColor = new Color(1f, .6f, .5f, .95f);
                GUI.Label(new Rect(fx - 20 * s, fireTop + 4 * s, (fireSize + 40) * s, 30 * s), _station.PausedText, _center);
            }
            // 장작 칸: 불 옆. 남은 연료를 보여 주고, 가방의 나무를 여기(또는 창 어디든)에 넣으면 연료가 는다.
            if (fire != null)
            {
                var woodRect = new Rect(fx + (fireSize + 14) * s, ground - cell - 4 * s, cell, cell);
                bool over = woodRect.Contains(e.mousePosition);
                GameUi.Well(woodRect, over, over && ItemDrag.Active);
                ItemIcons.Draw(new Rect(woodRect.x + 12 * s, woodRect.y + 5 * s, woodRect.width - 24 * s, woodRect.height - 26 * s), ResourceType.Wood, fire.Burning ? 1f : .45f);
                _center.normal.textColor = fire.Burning ? Color.white : new Color(1f, .6f, .5f, .9f);
                GUI.Label(new Rect(woodRect.x - 30 * s, woodRect.yMax - 20 * s, woodRect.width + 60 * s, 18 * s),
                    fire.Burning ? FireSource.Duration(fire.Fuel) : "꺼짐", _center);
                if (over && !ItemDrag.Pending)
                    hover = "장작 · 연료 " + (fire.Burning ? FireSource.Duration(fire.Fuel) : "없음") + " · 가방의 나무를 좌클릭·드래그하면 1개씩 넣어요 (1개 = " + FireSource.Duration(FireSource.WoodSeconds) + ")";
            }
            return hover;
        }

        // 나무 막대(걸이). 버튼 판자 그림을 길게 쓴다.
        private static void Plank(Rect rect, float s)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (GameSkin.Button != null) GameSkin.Nine(rect, GameSkin.Button, 24, 24, 24, 24, .3f * s, new Color(1.25f, 1.2f, 1.15f));
            else GameUi.Solid(rect, new Color(.42f, .27f, .15f));
        }

        // 타는 불은 아래를 붙인 채 위로만 일렁이고, 둘레가 은은하게 밝아진다. 꺼지면 돌과 그을린 장작만 남는다.
        private void DrawFlames(Rect rect, float s)
        {
            if (Event.current.type != EventType.Repaint) return;
            bool lit = _station.IsRunning;
            var picture = GameSkin.Get(lit ? "Station/CampfireOn" : "Station/CampfireOff");
            if (picture == null) return;
            if (lit)
            {
                float t = Time.unscaledTime;
                float flicker = .5f + .25f * Mathf.Sin(t * 7.3f) + .25f * Mathf.Sin(t * 11.9f + 1.3f);
                for (int i = 3; i >= 1; i--)
                {
                    float r = (16 + i * 12 + flicker * 5) * s;
                    GameUi.Rounded(new Rect(rect.center.x - r, rect.center.y - r + 6 * s, r * 2, r * 2), new Color(1f, .5f, .12f, .05f + .03f * flicker), r);
                }
                rect.yMin -= flicker * 5 * s;
            }
            GUI.DrawTexture(rect, picture, ScaleMode.StretchToFill, true);
        }

        // 구리 통: 두꺼운 구리 테두리와 네 모서리 못.
        private static void Vessel(Rect rect, float s)
        {
            if (Event.current.type != EventType.Repaint) return;
            var picture = GameSkin.Get("Station/Vessel");
            if (picture != null) GameSkin.Nine(rect, picture, 24, 24, 24, 26, .5f * s, Color.white);
            else GameUi.Solid(rect, new Color(.42f, .31f, .2f, 1f));
        }

        // 구리 관 한 토막: 짙은 테두리, 몸통, 밝은 줄.
        private static void Pipe(Rect rect, float s)
        {
            GameUi.Solid(rect, new Color(.17f, .09f, .04f));
            bool flat = rect.width > rect.height;
            var body = Shrink(rect, 1 * s);
            GameUi.Solid(body, new Color(.66f, .39f, .19f));
            GameUi.Solid(flat ? new Rect(body.x, body.y + s, body.width, 1.4f * s) : new Rect(body.x + s, body.y, 1.4f * s, body.height), new Color(.95f, .72f, .46f));
        }

        // 증류기(12-11 사용자 그림): 위 통에 바닷물을 넣고, 판 아래 통에 정제수가 나오고, 위 통에서 오른쪽으로 내려간 관 끝에 소금이 나온다.
        // 칸이 여럿이면 같은 모양을 옆으로 늘어놓는다.
        private string DrawStill(float areaX, float areaWidth, float top, float cell, float gap, float s, Event e)
        {
            string hover = null;
            float vessel = cell + 24 * s, saltSize = cell * .8f, pipeGap = 16 * s;
            float unit = vessel + pipeGap + saltSize;
            int n = _station.SlotCount;
            float total = n * unit + (n - 1) * gap * 3;
            float x0 = areaX + (areaWidth - total) * .5f;
            for (int i = 0; i < n; i++)
            {
                float ux = x0 + i * (unit + gap * 3);
                // 위 통(바닷물)
                var upper = new Rect(ux, top, vessel, cell + 16 * s);
                Vessel(upper, s);
                hover = DrawSlot(new Rect(ux + 12 * s, top + 7 * s, cell, cell), i, s, e, false) ?? hover;
                // 가운데 판
                float plateY = upper.yMax + 4 * s;
                Plank(new Rect(ux - 8 * s, plateY - 1 * s, vessel + 16 * s, 10 * s), s);
                // 아래 통(정제수)
                var lower = new Rect(ux, plateY + 12 * s, vessel, cell + 16 * s);
                Vessel(lower, s);
                var waterRect = new Rect(ux + 12 * s, lower.y + 8 * s, cell, cell);
                // 관: 위 통 오른쪽에서 나와 소금 칸 위로 내려간다.
                // 12-18 사용자: 연못물은 소금이 안 나오므로 관과 소금 칸을 아예 그리지 않는다.
                var held = _station.GetSlot(i);
                bool salty = held.Empty || held.Type != ResourceType.PondWater;
                var saltRect = new Rect(upper.xMax + pipeGap, lower.y + (lower.height - saltSize) * .5f, saltSize, saltSize);
                if (salty)
                {
                    float pipeY = upper.y + upper.height * .45f, pipeX = saltRect.center.x;
                    Pipe(new Rect(pipeX - 4 * s, pipeY - 4 * s, 8 * s, saltRect.y - pipeY + 4 * s), s);
                    Pipe(new Rect(upper.xMax - 2 * s, pipeY - 4 * s, pipeX - upper.xMax + 6 * s, 8 * s), s);
                }
                hover = DrawOutput(waterRect, i, ResourceType.PureWater, "정제수", s, e) ?? hover;
                if (salty) hover = DrawOutput(saltRect, i, ResourceType.Salt, "소금", s, e) ?? hover;
            }
            return hover;
        }

        // 증류기에서 나올 것 한 칸. 다 되면 밝게, 도는 중이면 흐리게. 다 된 칸을 누르면 나온 것을 모두 받는다.
        private string DrawOutput(Rect rect, int i, ResourceType type, string label, float s, Event e)
        {
            bool over = rect.Contains(e.mousePosition) && !ItemDrag.Pending;
            var slot = _station.GetSlot(i);
            bool done = !slot.Empty && _station.Done(i);
            GameUi.Well(rect, over && done);
            if (slot.Empty)
            {
                _center.normal.textColor = new Color(GameUi.Muted.r, GameUi.Muted.g, GameUi.Muted.b, .75f);
                GUI.Label(rect, label, _center);
                return null;
            }
            int amount = 0;
            _station.Preview(i, _preview);
            foreach (var c in _preview) if (c.Type == type) amount += c.Amount;
            ItemIcons.Draw(new Rect(rect.x + 6 * s, rect.y + 4 * s, rect.width - 12 * s, rect.height - 20 * s), type, done ? 1f : .3f);
            if (amount > 0 && done) GUI.Label(new Rect(rect.x, rect.yMax - 20 * s, rect.width - 4 * s, 18 * s), amount.ToString(), _count);
            if (!over) return null;
            if (!done) return label + " · " + Mathf.CeilToInt(_station.Remaining(i)) + "초 뒤 나와요";
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                TakeOut(i);
                e.Use();
            }
            return label + " · 다 됐어요 · 좌클릭: 꺼내기";
        }

        private static Rect Shrink(Rect rect, float by) => new Rect(rect.x + by, rect.y + by, rect.width - by * 2, rect.height - by * 2);

        private string DrawSlot(Rect rect, int i, float s, Event e, bool showOutput = true)
        {
            bool over = rect.Contains(e.mousePosition);
            var slot = _station.GetSlot(i);
            GameUi.Well(rect, over, over && ItemDrag.Active);
            if (slot.Empty)
            {
                _center.normal.textColor = new Color(GameUi.Muted.r, GameUi.Muted.g, GameUi.Muted.b, .75f);
                GUI.Label(rect, "빈 칸", _center);
                return over && !ItemDrag.Pending ? "빈 칸 · 가방 칸을 좌클릭하거나 끌어다 놓으세요" : null;
            }
            bool done = _station.Done(i);
            var shown = slot.Type;
            // 증류기는 나올 것을 따로 그리므로 넣는 칸에는 넣은 것을 그대로 보인다.
            if (done && showOutput)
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
                // 꺼내면 칸이 비어 아래 설명을 만들 수 없다(Recipe가 없어 오류가 났음).
                return null;
            }
            string paused = _station.IsRunning ? "" : " · " + _station.PausedText;
            switch (stage)
            {
                case ProcessStation.Stage.Burnt:
                    return name + " · 탔어요 · 좌클릭: 꺼내기";
                case ProcessStation.Stage.Done:
                    if (ProcessStation.Vanishes(_station.GetSlot(i).Recipe))
                        return name + " · 다 됐어요(" + Mathf.CeilToInt(_station.Remaining(i)) + "초 뒤 졸아 없어짐)" + paused + " · 좌클릭: 꺼내기";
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
            _title = new GUIStyle(GUI.skin.label) { font = GameUi.BoldFont, alignment = TextAnchor.MiddleLeft };
            _title.normal.textColor = GameUi.Paper;
            _count = new GUIStyle(GUI.skin.label) { font = GameUi.BoldFont, alignment = TextAnchor.MiddleRight };
            _count.normal.textColor = Color.white;
            _name = new GUIStyle(GUI.skin.label) { font = GameUi.Font, alignment = TextAnchor.MiddleLeft };
            _name.normal.textColor = new Color(1, 1, 1, .75f);
            _footer = new GUIStyle(GUI.skin.label) { font = GameUi.Font, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            _footer.normal.textColor = GameUi.Muted;
            _prompt = new GUIStyle(GUI.skin.label) { font = GameUi.BoldFont, alignment = TextAnchor.MiddleCenter, richText = true };
            _prompt.normal.textColor = Color.white;
            _center = new GUIStyle(GUI.skin.label) { font = GameUi.BoldFont, alignment = TextAnchor.MiddleCenter };
        }

        private static void Fill(Rect rect, Color color)
        {
            // 시안 모양(둥근 칸, 머리줄 금색 밑줄)은 Shared GameUi에서 그린다.
            GameUi.WindowFill(rect, color, color == HeaderColor, color == SlotColor || color == SlotHover);
        }
    }
}
