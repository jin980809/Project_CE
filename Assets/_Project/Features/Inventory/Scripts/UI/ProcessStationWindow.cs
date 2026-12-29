using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 모닥불·증류기 창(12-10 사용자 요청: "모닥불은 창고처럼"). 시설 가까이서 E를 짧게 누르면 가방 창과 같이 열리고,
    /// 시설 창은 화면 가운데, 가방은 제작 탭 없이 가방 칸만 화면 오른쪽에 온다(12-11 사용자).
    /// - 가방 칸 좌클릭·드래그: 그 칸을 통째로 시설 빈 칸에 넣기(넣을 수 없는 것이면 안내만).
    /// - 시설 칸 좌클릭: 다 됐으면 나온 것을 모두 가방에, 아직이면 넣은 것을 그대로 돌려받기.
    /// - 시간은 칸마다 넣은 때부터 잰다(ProcessStation).
    /// 12-11 사용자: 한 번에 하나씩만 넣는다(칸마다 1개, 클릭·드래그 모두 1개). 모닥불 창에는 장작(나무)도 넣을 수 있다(불 연료 +2분).
    ///   장작 넣기는 그 모닥불의 FireSource.Add로 하고, 멀티에서는 연료가 는 것을 로컬 멀티 동기화가 방장에게 알린다(가방 창 장작 넣기와 같은 길).
    /// 모닥불은 불 위 석쇠에 음식을 얹은 모습(12-22), 증류기는 위에 넣는 칸·아래에 나오는 것(정제수·소금)을 그린다(사용자 스케치).
    /// E는 사냥(손질·다 끓은 물 꺼내기)·건설도 쓰므로 보관 상자 창과 같은 조건으로 양보한다. 상자·작업대가 더 가까우면 그쪽이 먼저다.
    /// </summary>
    [RequireComponent(typeof(InventoryWindow))]
    public partial class ProcessStationWindow : MonoBehaviour
    {
        private const float TapSeconds = .35f;
        private const float CloseRange = 3f;
        // 연료가 이만큼(초) 밑이면 막대를 빨갛게(모닥불이 곧 꺼진다고 알리는 때와 같음).
        private const float LowFuel = 60f;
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

        // E로 열 시설(모닥불·증류기 등)에 흰 테두리(12-11). E가 다른 것 몫이면(InteractArbiter) 그리지 않는다.
        // 모닥불은 화덕만(ProcessStation.OutlineBody). 불빛에 둘레 모래가 하얗게 타서 흰 테두리만으로는 안 보이므로 검은 테를 덧댄다(12-14).
        private readonly OutlineMarker _outline = new OutlineMarker();

        private void LateUpdate()
        {
            var station = Offered;
            _outline.Set(station == null ? null : station.OutlineBody != null ? station.OutlineBody : station.gameObject,
                onBright: station != null && station.Style == ProcessStation.Look.Fire);
        }

        private readonly InteractOffer _offer = new InteractOffer(InteractKind.Facility);
        private ProcessStation _near;

        // 지금 E로 열 시설. E가 다른 것 몫이면 null.
        private ProcessStation Offered => _near != null && _offer.Wins ? _near : null;

        private void Update()
        {
            if (_worker == null) _worker = GetComponent<IConstructionWorker>();
            _near = null;
            if (!ReferenceEquals(_station, null))
            {
                if (_station == null || !_station.isActiveAndEnabled || !_window.IsOpen || _station.DistanceTo(transform.position) > CloseRange) Close();
                else CheckPlan();
                return;
            }

            if (!PlayerFocus.InteractTaken && !(_worker != null && _worker.IsBusy)) _near = ProcessStation.Nearest(transform.position);
            if (_near != null) _offer.Show(_near.Position);
            if (GameKeys.Pressed(GameAction.Interact)) _pressedAt = Time.unscaledTime;
            if (!GameKeys.Released(GameAction.Interact) || _pressedAt < 0) return;
            bool tap = Time.unscaledTime - _pressedAt <= TapSeconds;
            _pressedAt = -1;
            if (tap && Offered != null) Open(_near);
        }

        /// <summary>내가 지금 창을 열어 둔 시설. 없으면 null. 생존자가 그동안 불 앞에 쪼그려 앉는 데 쓴다.</summary>
        public static ProcessStation OpenStation { get; private set; }

        private void Open(ProcessStation station)
        {
            _station = station;
            OpenStation = station;
            _pressedAt = -1;
            ClearPlan();
            InventoryWindow.BagSlotClick = PutFromBag;
            // 12-11 사용자: 시설 창이 열려 있으면 제작 탭 없이 가방만 오른쪽에, 시설 창은 가운데.
            InventoryWindow.StationMode = true;
            _window.Open();
        }

        private void Close()
        {
            ClearPlan();
            _station = null;
            OpenStation = null;
            if (InventoryWindow.BagSlotClick == (System.Func<PlayerInventory, int, bool>)PutFromBag) InventoryWindow.BagSlotClick = null;
            InventoryWindow.StationMode = false;
            PanelRect = default;
        }

        private bool PutFromBag(PlayerInventory bag, int index)
        {
            if (_station == null) return false;

            if (PotTakes(index))
            {
                PutToPot(index, ItemDrag.Whole ? 1 : CookingPot.Ingredients);
                return true;
            }

            // 칸마다 1개씩. Shift+클릭이면 빈 칸(장작은 불에 들어갈 만큼) 수만큼 여러 개 넣는다(12-11 사용자).
            int times = 1;
            if (!ItemDrag.Whole)
            {
                var slot = _bag.GetSlot(index);
                var fire = Fire;
                times = !slot.Empty && FireSource.IsFuel(slot.Type) && fire != null ? fire.SpaceFor(slot.Type) : FreeSlots();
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
            if (_station == null) return;
            if (PotTakes(index)) PutToPot(index, 1);
            else Put(index, amount);
        }

        private void Put(int index, int amount)
        {
            var slot = _bag.GetSlot(index);
            if (slot.Empty) return;
            if (FireSource.IsFuel(slot.Type) && Fire != null)
            {
                Feed(index, slot.Type);
                return;
            }
            var recipe = _station.RecipeFor(slot.Type);
            if (recipe == null)
            {
                Notice(ResourceTypeNames.Korean(slot.Type) + " · 여기에는 넣을 수 없어요");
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

        // 땔감 1개를 불에 넣는다(가방에서 1개 빼고 장작은 +2분, 상한 음식은 +30초).
        private void Feed(int index, ResourceType type)
        {
            var fire = Fire;
            if (fire.SpaceFor(type) <= 0)
            {
                Notice(fire.Battered ? fire.FullText : "장작이 가득 찼어요");
                return;
            }
            if (_bag.TakeFrom(index, 1) <= 0) return;
            fire.Add(type, 1);
            _station.ReportUse(ProcessStation.Use.Fuel);
            Notice(type == ResourceType.Wood ? "장작을 넣었어요" : "상한 음식을 땔감으로 넣었어요");
        }

        private readonly List<ResourceCost> _peek = new List<ResourceCost>();
        private readonly Dictionary<ResourceType, int> _loads = new Dictionary<ResourceType, int>();

        // 이 칸의 것이 가방에 모두 들어가는지.
        private bool FitsBag(int index)
        {
            _station.Peek(index, _peek);
            _loads.Clear();
            foreach (var c in _peek)
                if (c.Amount > 0) _loads[c.Type] = (_loads.TryGetValue(c.Type, out int n) ? n : 0) + c.Amount;
            return _bag.FitsAll(_loads);
        }

        private void TakeOut(int index)
        {
            // 다 들어가지 않으면 칸에 그대로 두고 알리기만 한다(12-23 사용자).
            if (!FitsBag(index))
            {
                Notice("가방이 가득 찼어요");
                return;
            }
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
            if (ProjectCE.Shared.UI.GameUi.Covered) return;
            if (_station == null || !_window.IsOpen) PanelRect = default;
            if (_station == null)
            {
                if (!ReferenceEquals(_station, null)) return;
                if (Event.current.type != EventType.Repaint) return;
                var near = Offered;
                if (near == null) return;
                // 12-21 피드백: 화면 아래 "[E 짧게] … 열기" 글자 대신 시설 옆에 동그란 E와 짧은 설명을 띄운다.
                GameUi.WorldKey(near.transform, label: near.Title + " 열기" + PotLabel(near.Pot));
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
            float bodyHeight = still ? cell * 2 + 84 * s : cell + 203 * s;
            float footer = 30 * s;
            float potHeight = PotShown ? PotHeight * s : PotBeside ? BesideHeight * s : 0f;
            float height = pad * 2 + header + bodyHeight + potHeight + footer;
            // 화면 가운데(가방은 오른쪽 끝, InventoryWindow.StationMode). 가방과 같은 높이에서 시작한다.
            var bagPanel = InventoryWindow.LastPanel;
            float panelTop = bagPanel.y > 0 ? bagPanel.y : (Screen.height - height) * .5f;
            // 냄비 줄까지 더해 길어져도 화면 아래로 나가지 않게 한다.
            panelTop = Mathf.Max(0f, Mathf.Min(panelTop, Screen.height - height - 8 * s));
            var panel = new Rect((Screen.width - width) * .5f, panelTop, width, height);
            PanelRect = panel;
            if (_station.Pot != null)
            {
                // 요리법 위에 끌어다 놓아도 땅에 떨어지지 않고 모닥불에 들어가게 창 자리를 넓힌다.
                var recipes = DrawRecipes(panel, s);
                PanelRect = Rect.MinMaxRect(Mathf.Min(panel.x, recipes.x), Mathf.Min(panel.y, recipes.y), panel.xMax, Mathf.Max(panel.yMax, recipes.yMax));
            }
            GameUi.Panel(panel); // 시안 상자(그라데이션 + 금색 테두리)
            var head = new Rect(panel.x + pad, panel.y + pad, width - pad * 2, header - 6 * s);
            Fill(head, HeaderColor);
            // 시안 16·18 머리 아이콘: 정제기(증류)는 플라스크, 모닥불은 불.
            float headIcon = GameUi.HeaderIcon(head, still ? "Distiller" : "Campfire");
            GUI.Label(new Rect(head.x + 10 * s + headIcon, head.y, head.width - 20 * s - headIcon, head.height), _station.Title, _title);

            var e = Event.current;
            float left = panel.x + (width - gridWidth) * .5f, top = panel.y + pad + header + 8 * s;
            string hover = still ? DrawStill(panel.x + pad, width - pad * 2, top, cell, gap, s, e) : DrawFire(head, left, top, cell, gap, gridWidth, s, e);
            var potArea = new Rect(panel.x + pad, panel.y + pad + header + bodyHeight, width - pad * 2, potHeight);
            if (PotShown) DrawPotButtons(potArea, s);
            else if (PotBeside) DrawPotBeside(potArea, s);
            string message = Time.unscaledTime < _noticeUntil ? _notice : null;
            GUI.Label(new Rect(panel.x + pad * .5f, panel.yMax - pad - 27 * s, width - pad, 36 * s),
                message ?? hover ?? (still ? "가방의 물을 누르면 들어가요" : PotShown ? PotTip() : "가방의 음식을 누르면 불에 올라가요"), _footer);
        }

        // 모닥불: 불 바로 위에 나뭇가지 석쇠가 걸려 있고, 음식은 칸 없이 그 위에 얹혀 익는다(12-22 피드백: 불 위에 올리는 느낌).
        // 장작은 창 어디에 넣어도 불로 들어가므로 칸을 두지 않고 남은 시간만 제목 옆에 보인다.
        private string DrawFire(Rect head, float left, float top, float cell, float gap, float gridWidth, float s, Event e)
        {
            string hover = DrawFuel(head, s, e);
            float slotTop = top + 12 * s, rackTop = slotTop + cell - 57 * s;
            const float fireTop = 76, fireHeight = 154; // 불꽃 끝이 가로 막대와 익는 막대에 닿지 않는 높이(12-22 피드백)
            float fireWidth = Mathf.Min(gridWidth - 34 * s, 224 * s);
            var fireRect = new Rect(left + (gridWidth - fireWidth) * .5f, rackTop + fireTop * s, fireWidth, fireHeight * s);
            // 냄비 줄은 가로 막대에 감겨야 하므로 냄비가 있으면 걸이부터 그린다.
            if (PotShown) DrawRack(left, rackTop, gridWidth, s);
            DrawFlames(fireRect, s, PotShown ? PotRect(left, rackTop, gridWidth, s) : (Rect?)null);
            if (!PotShown) DrawRack(left, rackTop, gridWidth, s);
            if (PotShown)
                hover = DrawPot(left, slotTop, rackTop, gridWidth, s, e) ?? hover;
            else for (int i = 0; i < _station.SlotCount; i++)
                hover = DrawFood(new Rect(left + i * (cell + gap), slotTop, cell, cell), rackTop + 58 * s, i, s, e) ?? hover;
            if (!_station.IsRunning && !PotShown)
            {
                _center.normal.textColor = new Color(1f, .66f, .5f);
                GUI.Label(new Rect(left, rackTop + 72 * s, gridWidth, 24 * s), _station.PausedText, _center);
            }
            return hover;
        }

        private static void DrawRack(float left, float rackTop, float gridWidth, float s)
        {
            var rack = GameSkin.Get("Station/Rack");
            if (rack != null && Event.current.type == EventType.Repaint)
                GUI.DrawTexture(new Rect(left - 8 * s, rackTop, gridWidth + 16 * s, 234 * s), rack, ScaleMode.StretchToFill, true);
        }

        // 제목 오른쪽: 장작 그림과 남은 연료 막대(12-28 사용자: 초 대신 막대). 곧 꺼질 만큼 적으면 빨갛게.
        private string DrawFuel(Rect head, float s, Event e)
        {
            var fire = Fire;
            if (fire == null) return null;
            float w = 84 * s;
            var text = new Rect(head.xMax - w, head.y, w, head.height);
            var icon = new Rect(text.x - 28 * s, head.y + 1 * s, 26 * s, 26 * s);
            ItemIcons.Draw(icon, ResourceType.Wood, fire.Burning ? 1f : .45f);
            if (fire.Burning)
                GameUi.Gauge(new Rect(text.x + 4 * s, text.center.y - 7 * s, w - 8 * s, 14 * s), fire.Fuel < LowFuel ? GameSkin.Gauge.Health : GameSkin.Gauge.Progress, fire.Fuel / fire.MaxFuel);
            else
            {
                _center.normal.textColor = new Color(1f, .6f, .5f);
                GUI.Label(text, "꺼짐", _center);
            }
            var area = Rect.MinMaxRect(icon.x, head.y, head.xMax, head.yMax);
            return area.Contains(e.mousePosition) && !ItemDrag.Pending ? "가방의 나무를 누르면 불이 더 오래 타요" : null;
        }

        // 석쇠 위 음식 하나. 비어 있으면 놓을 자리만 옅게 보인다. barY는 익는 막대(앞쪽 가지 아래) 자리.
        private string DrawFood(Rect rect, float barY, int i, float s, Event e)
        {
            bool over = rect.Contains(e.mousePosition);
            var slot = _station.GetSlot(i);
            if (slot.Empty)
            {
                bool drop = over && ItemDrag.Active;
                var line = drop ? GameUi.Gold : new Color(.94f, .84f, .63f, over ? .7f : .4f);
                float d = 30 * s;
                var spot = new Rect(rect.center.x - d * .5f, rect.yMax - d - 10 * s, d, d);
                GameUi.Rounded(spot, new Color(.08f, .04f, .02f, .35f), d * .5f);
                GameUi.Rounded(spot, Texture2D.whiteTexture, line, d * .5f, Mathf.Max(1, 1.5f * s));
                GameUi.Solid(new Rect(spot.center.x - 5 * s, spot.center.y - .75f * s, 10 * s, 1.5f * s), line);
                GameUi.Solid(new Rect(spot.center.x - .75f * s, spot.center.y - 5 * s, 1.5f * s, 10 * s), line);

                return null;
            }

            bool done = _station.Done(i), running = _station.IsRunning;
            var stage = _station.StageOf(i);
            float burn = _station.BurnProgress(i);
            var shown = slot.Type;
            if (done)
            {
                _station.Preview(i, _preview);
                if (_preview.Count > 0) shown = _preview[0].Type;
            }

            float grow = over ? 3 * s : 0;
            var food = new Rect(rect.x + 2 * s - grow, rect.y + 4 * s - grow * 2, rect.width - 4 * s + grow * 2, rect.height - 4 * s + grow * 2);
            if (running && stage != ProcessStation.Stage.Burnt) Steam(food, i, s);
            ItemIcons.Draw(food, shown);
            if (slot.Count > 1) GUI.Label(new Rect(rect.x, rect.yMax - 24 * s, rect.width - 4 * s, 18 * s), slot.Count.ToString(), _count);

            var bar = new Rect(rect.x + 7 * s, barY, rect.width - 14 * s, 7 * s);
            GameUi.Rounded(bar, new Color(.07f, .035f, .015f, .92f), bar.height * .5f);
            var inside = Shrink(bar, 1.5f * s);
            float fill = done ? 1f : _station.Progress(i);
            if (fill > .02f) GameUi.Rounded(new Rect(inside.x, inside.y, Mathf.Max(inside.height, inside.width * fill), inside.height), done ? Ready : Accent, inside.height * .5f);
            // 다 된 뒤 타 들어가는 만큼 빨갛게 덮는다.
            if (burn > 0f) GameUi.Rounded(new Rect(inside.x, inside.y, Mathf.Max(inside.height, inside.width * burn), inside.height), Burning, inside.height * .5f);

            if (!over || ItemDrag.Pending) return null;
            string name = ResourceTypeNames.Korean(shown);

            bool vanishes = ProcessStation.Vanishes(slot.Recipe), burns = slot.Recipe.BurnSeconds > 0f;
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                TakeOut(i);
                e.Use();
                return null;
            }
            if (stage == ProcessStation.Stage.Burnt) return name + " · 눌러서 꺼내기";
            if (!done) return name + " · 익는 중";
            return vanishes ? name + " · 빨간 막대가 차면 졸아 없어져요" : burns ? name + " · 빨간 막대가 차면 타요" : name + " · 눌러서 꺼내기";
        }

        // 가운데가 진하고 가장자리로 갈수록 사라지는 빛(불빛·김). 단색 동그라미를 겹치면 테두리가 보여서 따로 만든다.
        private static Texture2D _glow;

        private static void Glow(Rect rect, Color color)
        {
            if (_glow == null)
            {
                const int size = 64;
                _glow = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                var pixels = new Color[size * size];
                for (int i = 0; i < pixels.Length; i++)
                {
                    float x = (i % size + .5f) / size * 2 - 1, y = (i / size + .5f) / size * 2 - 1;
                    float a = Mathf.Clamp01(1 - Mathf.Sqrt(x * x + y * y));
                    pixels[i] = new Color(1, 1, 1, a * a * (3 - 2 * a));
                }
                _glow.SetPixels(pixels);
                _glow.Apply(false, true);
            }
            var old = GUI.color;
            GUI.color = old * color;
            GUI.DrawTexture(rect, _glow);
            GUI.color = old;
        }

        // 익는 동안 음식에서 김이 오른다.
        private static void Steam(Rect food, int i, float s)
        {
            if (Event.current.type != EventType.Repaint) return;
            for (int k = 0; k < 3; k++)
            {
                float t = Mathf.Repeat(Time.unscaledTime * .45f + k / 3f + i * .21f, 1f);
                float r = (6 + 8 * t) * s;
                float x = food.center.x + (k - 1) * 9 * s + Mathf.Sin(t * 5f + k * 2f + i) * 3 * s, y = food.y + 14 * s - t * 24 * s;
                Glow(new Rect(x - r, y - r, r * 2, r * 2), new Color(1f, .96f, .88f, .3f * Mathf.Sin(t * Mathf.PI)));
            }
        }

        // 나무 막대(걸이). 버튼 판자 그림을 길게 쓴다.
        private static void Plank(Rect rect, float s)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (GameSkin.Button != null) GameSkin.Nine(rect, GameSkin.Button, 24, 24, 24, 24, .3f * s, new Color(1.25f, 1.2f, 1.15f));
            else GameUi.Solid(rect, new Color(.42f, .27f, .15f));
        }

        // 돌과 장작은 멈춘 그림 한 장이고, 불꽃은 미리 만들어 둔 48장(Station/Flames, 8×6)을 돌려 실제로 타오르게 한다(12-22 피드백).
        // 장작 뒤에 큰 불꽃, 장작 앞에 작은 불꽃 둘을 두어 불이 장작을 감싼다. 꺼지면 그을린 장작과 돌만 남는다.
        // pot은 걸린 냄비 자리: 뒤 불꽃과 장작 사이에 그려야 불 속에 걸린 것으로 보인다(12-28 피드백: 불 앞으로 튀어나와 보임).
        private void DrawFlames(Rect rect, float s, Rect? pot = null)
        {
            if (Event.current.type != EventType.Repaint) return;
            var logs = GameSkin.Get("Station/CampfireOn");
            if (logs == null) return;
            var old = GUI.color;
            float w = rect.width, h = rect.height, cx = rect.center.x;
            // 돌 안쪽의 검은 재
            var ash = new Rect(cx - w * .4f, rect.y + h * .48f, w * .8f, h * .46f);
            Glow(ash, new Color(.07f, .035f, .02f, 1f));
            Glow(ash, new Color(.07f, .035f, .02f, 1f));
            if (!_station.IsRunning)
            {
                if (pot.HasValue) DrawHungPot(pot.Value, 0f, s);
                GUI.color = old * new Color(.42f, .4f, .42f, 1f);
                GUI.DrawTexture(rect, logs, ScaleMode.StretchToFill, true);
                GUI.color = old;
                return;
            }
            float t = Time.unscaledTime;
            float flicker = .5f + .25f * Mathf.Sin(t * 7.3f) + .25f * Mathf.Sin(t * 11.9f + 1.3f);
            // 석쇠 위 음식까지 불빛이 닿게 넓게 퍼진다.
            float r = w * .64f;
            Glow(new Rect(cx - r, rect.center.y - r, r * 2, r * 2), new Color(1f, .5f, .12f, .28f + .1f * flicker));
            Glow(new Rect(cx - w * .32f, rect.y + h * .54f, w * .64f, h * .36f), new Color(1f, .42f, .08f, .8f + .2f * flicker));
            var flames = GameSkin.Get("Station/Flames");
            float bottom = rect.y + h * .8f;
            // 냄비가 걸렸으면 불꽃 끝이 매듭 뒤로 삐져나오지 않게 낮춘다.
            float tall = pot.HasValue ? .95f : 1.18f;
            Flame(flames, new Rect(cx - w * .475f, bottom - h * tall, w * .95f, h * tall), 0);
            if (pot.HasValue)
            {
                // 냄비가 가운데 불꽃을 가리므로 양옆으로 갈라져 오르는 불꽃을 더한다.
                Flame(flames, new Rect(cx - w * .47f, bottom - h * .92f, w * .42f, h * .92f), 9);
                Flame(flames, new Rect(cx + w * .05f, bottom - h * .86f, w * .42f, h * .86f), 23);
                DrawHungPot(pot.Value, flicker, s);
            }
            // 돌은 움직이지 않고 불빛만 조금씩 밝아졌다 어두워진다.
            float light = .9f + .1f * flicker;
            GUI.color = old * new Color(light, light, light, 1f);
            GUI.DrawTexture(rect, logs, ScaleMode.StretchToFill, true);
            GUI.color = old * new Color(1f, 1f, 1f, .85f);
            Flame(flames, new Rect(cx - w * .25f, bottom - h * .43f, w * .3f, h * .42f), 17);
            Flame(flames, new Rect(cx - w * .03f, bottom - h * .38f, w * .26f, h * .36f), 31);
            if (pot.HasValue)
            {
                // 냄비 바닥을 핥는 불꽃.
                GUI.color = old * new Color(1f, 1f, 1f, .6f);
                Flame(flames, new Rect(cx - w * .3f, bottom - h * .62f, w * .3f, h * .56f), 5);
                Flame(flames, new Rect(cx, bottom - h * .6f, w * .3f, h * .54f), 40);
            }
            GUI.color = old;
            Sparks(cx, bottom - h * .25f, w, h, t, s);
        }

        private static void Flame(Texture2D sheet, Rect rect, int offset)
        {
            if (sheet == null) return;
            const int cols = 8, rows = 6;
            int frame = ((int)(Time.unscaledTime * 28f) + offset) % (cols * rows);
            GUI.DrawTextureWithTexCoords(rect, sheet, new Rect(frame % cols / (float)cols, 1f - (frame / cols + 1f) / rows, 1f / cols, 1f / rows), true);
        }

        // 불에서 튀어 올라 사그라지는 불티.
        private static void Sparks(float x, float y, float w, float h, float t, float s)
        {
            for (int i = 0; i < 7; i++)
            {
                float turn = t * (.45f + .07f * i) + i * .37f, k = Mathf.Repeat(turn, 1f);
                float seed = Mathf.Repeat(Mathf.Sin((Mathf.Floor(turn) + i * 17f) * 12.99f) * 437.5f, 1f) - .5f;
                float px = x + (seed * .4f + Mathf.Sin(k * 7f + i) * .03f) * w, py = y - k * h * 1.05f, half = (1.8f - k) * 1.3f * s;
                Glow(new Rect(px - half, py - half, half * 2, half * 2), new Color(1f, .75f - .3f * k, .3f, 1f - k * k));
            }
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
                bool salty = held.Empty || WaterVessels.Water(held.Type) != ResourceType.PondWater;
                var saltRect = new Rect(upper.xMax + pipeGap, lower.y + (lower.height - saltSize) * .5f, saltSize, saltSize);
                if (salty)
                {
                    float pipeY = upper.y + upper.height * .45f, pipeX = saltRect.center.x;
                    Pipe(new Rect(pipeX - 4 * s, pipeY - 4 * s, 8 * s, saltRect.y - pipeY + 4 * s), s);
                    Pipe(new Rect(upper.xMax - 2 * s, pipeY - 4 * s, pipeX - upper.xMax + 6 * s, 8 * s), s);
                }
                var pure = held.Empty ? ResourceType.PureWater : WaterVessels.Fill(WaterVessels.Empty(held.Type), ResourceType.PureWater);
                hover = DrawOutput(waterRect, i, pure, "정제수", s, e) ?? hover;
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
            if (!done) return label + " · 위 막대가 다 차면 나와요";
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
                        return name + " · 다 됐어요(두면 졸아 없어짐)" + paused + " · 좌클릭: 꺼내기";
                    return _station.GetSlot(i).Recipe.BurnSeconds > 0f
                        ? name + " · 다 됐어요(두면 탐)" + paused + " · 좌클릭: 꺼내기"
                        : name + " · 다 됐어요 · 좌클릭: 꺼내기";
                default:
                    return name + " · 되는 중" + paused + " · 좌클릭: 그대로 돌려받기";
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
