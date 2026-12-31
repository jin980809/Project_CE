using System;
using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 조리 화면(12-29 사용자): 냄비나 프라이팬을 들고 모닥불에 E를 누르면 큰 도구가 뜨고, 재료를 골라 순서와 때에 맞춰 넣는다.
    /// 조리는 이 PC 안에서만 일어나 모닥불의 굽는 칸을 쓰지 않는다. 다 만들면 불 옆에 요리가 놓이고(ProcessStation.Meals), 누구나 먹는다.
    /// 재료는 다 만든 순간에 한꺼번에 뺀다. 도중에 맞거나 불이 꺼지거나 접속이 끊겨도 잃는 것이 없다.
    /// 그림은 CookingWindow.Art, 순서와 점수는 Core의 CookingStep·CookingRun.
    /// </summary>
    [RequireComponent(typeof(PlayerInventory))]
    public sealed partial class CookingWindow : MonoBehaviour
    {
        /// <summary>여는 쪽(사냥)이 알려 주는 것.</summary>
        public struct Host
        {
            /// <summary>계속 조리할 수 있는지(맞거나 밀려나면 false).</summary>
            public Func<bool> CanStay;
            /// <summary>요리를 놓을 자리. 없으면 -1.</summary>
            public Func<int> PickSide;
            /// <summary>다 만든 요리를 바로 먹으러 간다(놓은 자리).</summary>
            public Action<int> Eat;
        }

        private enum Page { Choose, Cook, Result }

        private const float FinishSeconds = 1f;
        private const float PanelWidth = 800f, PanelHeight = 566f, Pad = 16f, Header = 34f, ArtSize = 330f, SideWidth = 166f, ArtTop = Pad + Header + 8f;
        private static readonly Key[] Digits = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };

        private PlayerInventory _bag;
        private InventoryWindow _bagWindow;
        private ProcessStation _station;
        private Host _host;
        private ResourceType _kind;
        private Page _page;
        private int _openedFrame, _side;
        private readonly ResourceType?[] _plan = new ResourceType?[Meal.SlotCount];
        private Meal _meal;
        private CookingRun _run;
        // 다 만든 뒤 마지막 동작을 마저 보여 주고 완성 화면으로 넘어가는 시각.
        private float _resultAt;
        // 화면의 재료 카드. 같은 일이 두 번 나와도 카드는 하나다.
        private readonly List<CookingStep> _cards = new List<CookingStep>();
        private string _notice;
        private float _noticeUntil;

        public bool IsOpen { get; private set; }
        /// <summary>조리하고 있는 모닥불. 닫혀 있으면 null.</summary>
        public ProcessStation Station => IsOpen ? _station : null;
        /// <summary>재료를 다 골라 미니게임을 하는 중.</summary>
        public bool Cooking => IsOpen && _page == Page.Cook;
        // 조리 그림을 보이는 동안(다 만든 직후까지).
        private bool ShowsCook => _page == Page.Cook || _page == Page.Result && Time.time < _resultAt;
        private SignatureDishes.Tool Tool => _kind == ResourceType.FryingPan ? SignatureDishes.Tool.Pan : SignatureDishes.Tool.Pot;

        private void Awake()
        {
            _bag = GetComponent<PlayerInventory>();
            _bagWindow = GetComponent<InventoryWindow>();
            enabled = false;
        }

        public void Open(ProcessStation station, ResourceType kind, Host host)
        {
            _station = station;
            _kind = kind;
            _host = host;
            _page = Page.Choose;
            _run = null;
            _meal = null;
            Array.Clear(_plan, 0, _plan.Length);
            _noticeUntil = 0f;
            _openedFrame = Time.frameCount;
            IsOpen = enabled = true;
            PlayerFocus.CursorNeeded = true;
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = enabled = false;
            _station = null;
            _run = null;
            PlayerFocus.CursorNeeded = _bagWindow != null && _bagWindow.IsOpen;
        }

        private void OnDisable() => Close();

        private void Update()
        {
            if (!IsOpen) return;
            string stop = _station == null || !_host.CanStay() || _bagWindow != null && _bagWindow.IsOpen ? ""
                : _page == Page.Result ? null
                : !_station.IsRunning ? "불이 꺼졌어요" : _bag.Get(_kind) <= 0 ? "" : null;
            var keys = Keyboard.current;
            bool fresh = Time.frameCount == _openedFrame || PlayerFocus.Typing;
            if (stop == null && !fresh && keys != null && keys.escapeKey.wasPressedThisFrame) stop = "";
            if (stop != null)
            {
                bool cooking = _page == Page.Cook;
                Close();
                if (cooking || stop.Length > 0) GameNotice.Post((stop.Length > 0 ? stop + " · " : "") + (cooking ? "조리를 그만뒀어요. 재료는 그대로예요" : "불을 먼저 살려 주세요"));
                return;
            }
            if (_page != Page.Cook) return;
            _run.Tick(Time.deltaTime);
            if (!IsOpen || _run == null || _page != Page.Cook || keys == null || fresh) return;
            for (int i = 0; i < _cards.Count && i < Digits.Length; i++)
                if (keys[Digits[i]].wasPressedThisFrame)
                {
                    Press(_cards[i]);
                    return;
                }
            // 손질은 그림을 누르는 대신 E로도 된다.
            if (_run.Now != null && _run.Now.ByHand && GameKeys.Pressed(GameAction.Interact)) Press(_run.Now);
        }

        // ---- 재료 고르기(가방에서 아직 빠지지 않는다)

        private int Planned(ResourceType type)
        {
            int n = 0;
            foreach (var item in _plan)
                if (item == type) n++;
            return n;
        }

        private void Pick(SignatureDishes.Dish dish)
        {
            Array.Clear(_plan, 0, _plan.Length);
            string missing = null;
            foreach (var need in dish.Needs)
                for (int i = 0; i < need.Amount; i++)
                    if (!PickOne(type => SignatureDishes.Counts(type, need.Type))) missing ??= ResourceTypeNames.Korean(need.Type);
            if (dish.Salt && !PickOne(type => type == ResourceType.Salt)) missing ??= ResourceTypeNames.Korean(ResourceType.Salt);
            if (dish.Tool == SignatureDishes.Tool.Pot && !PickOne(StewRules.IsWater)) missing ??= "물";
            if (missing != null) Notice("모자란 재료 · " + missing);
        }

        // 가방 앞 칸부터 맞는 것 하나를 고른다.
        private bool PickOne(Predicate<ResourceType> fits)
        {
            for (int i = 0; i < _bag.SlotCount; i++)
            {
                var slot = _bag.GetSlot(i);
                if (!slot.Empty && fits(slot.Type) && Add(slot.Type)) return true;
            }
            return false;
        }

        private bool Add(ResourceType type)
        {
            if (Planned(type) >= _bag.Get(type)) return false;
            for (int i = 0; i < _plan.Length; i++)
                if (!_plan[i].HasValue && Meal.Fits(i, type, Tool))
                {
                    _plan[i] = type;
                    return true;
                }
            return false;
        }

        // 고른 사이 가방에서 없어진 것(버리기, 상하기)은 뺀다.
        private void CheckPlan()
        {
            for (int i = 0; i < _plan.Length; i++)
                if (_plan[i] is ResourceType type && Planned(type) > _bag.Get(type)) _plan[i] = null;
        }

        // ---- 조리

        private void StartCooking()
        {
            _meal = Meal.Make(_plan, Tool, 1);
            if (_meal == null) return;
            if (_host.PickSide() < 0)
            {
                Notice("불 옆에 놓을 자리가 없어요 · 남은 요리를 먼저 먹어 주세요");
                return;
            }
            var steps = CookingStep.Plan(_plan, Tool, _meal.Dish);
            _cards.Clear();
            foreach (var step in steps)
                if (!step.ByHand && _cards.TrueForAll(card => card.Do != step.Do)) _cards.Add(step);
            // 카드 차례가 조리 순서와 같으면 왼쪽부터 누르기만 하면 되므로, 늘 물·고기·다른 재료·소금 차례로 놓는다.
            _cards.Sort((a, b) => ((int)a.Do).CompareTo((int)b.Do));
            _run = new CookingRun(steps, Environment.TickCount);
            _run.Finished += OnStepFinished;
            _page = Page.Cook;
            ResetArt();
        }

        private void Press(CookingStep card)
        {
            if (_run == null || _run.Done || _run.Resting) return;
            UiSound.Click();
            if (!_run.Press(card.Do)) Notice("지금은 " + _run.Now.Text + " 차례예요");
        }

        private void OnStepFinished(CookingStep step, CookingRun.Grade grade)
        {
            ShowStep(step, grade);
            _noticeUntil = 0f;
            // 불 앞의 몸도 같이 손을 뻗는다(다른 사람에게도 보인다).
            _station.ReportUse(_run.Done ? ProcessStation.Use.Take : ProcessStation.Use.Put);
            if (_run.Done) Serve();
        }

        // 다 만들었다: 재료를 빼고 불 옆에 놓는다.
        private void Serve()
        {
            var meal = Meal.Make(_plan, Tool, _run.Stars);
            _side = _host.PickSide();
            string fail = meal == null || _side < 0 ? "불 옆에 놓을 자리가 없어요. 재료는 그대로예요"
                : !_bag.TrySpend(meal.Costs(), null) ? "재료가 모자라 요리를 만들지 못했어요" : null;
            if (fail != null)
            {
                Close();
                GameNotice.Post(fail);
                return;
            }
            _meal = meal;
            _page = Page.Result;
            _resultAt = Time.time + FinishSeconds;
            // 멀티: 재료를 먼저 빼고 방장에게 맡긴다. 빈 물그릇과 놓지 못한 재료는 방장이 돌려준다.
            if (ProcessStation.Net != null)
            {
                ProcessStation.Net.RequestMeal(_station, _side, meal);
                return;
            }
            _station.Meals.Place(_side, meal);
            if (meal.Vessel is ResourceType vessel && _bag.Add(vessel, 1) < 1)
                GroundItem.Spawn(vessel, 1, transform.position + transform.forward * .4f + Vector3.up, Vector3.up * 2);
        }

        private void Notice(string text)
        {
            _notice = text;
            _noticeUntil = Time.unscaledTime + 2f;
        }

        // ---- 그리기

        private void OnGUI()
        {
            if (!IsOpen || GameUi.Covered || _station == null) return;
            GUI.depth = -8;
            float s = GameUi.Scale;
            var panel = new Rect((Screen.width - PanelWidth * s) * .5f, (Screen.height - PanelHeight * s) * .4f, PanelWidth * s, PanelHeight * s);
            GameUi.Panel(panel);
            var head = new Rect(panel.x + Pad * s, panel.y + Pad * s, panel.width - Pad * 2 * s, (Header - 6) * s);
            float icon = GameUi.HeaderIcon(head, "Campfire");
            GameUi.Text(new Rect(head.x + 10 * s + icon, head.y, head.width, head.height), SignatureDishes.ToolName(Tool) + " 요리", 17, GameUi.Paper, TextAnchor.MiddleLeft, true);
            if (GameUi.Close(new Rect(head.xMax - 26 * s, head.y, 26 * s, 26 * s)))
            {
                bool cooking = _page == Page.Cook;
                Close();
                if (cooking) GameNotice.Post("조리를 그만뒀어요. 재료는 그대로예요");
                return;
            }

            float left = panel.x + Pad * s, top = panel.y + ArtTop * s;
            var art = new Rect(left + (RecipeList.Width + 14) * s, top, ArtSize * s, ArtSize * s);
            switch (_page)
            {
                case Page.Choose: DrawChoose(panel, left, top, art, s); break;
                default:
                    if (ShowsCook) DrawCook(panel, left, top, art, s);
                    else DrawResult(panel, art, s);
                    break;
            }
        }

        private void DrawChoose(Rect panel, float left, float top, Rect art, float s)
        {
            CheckPlan();
            if (RecipeList.Draw(left, top, _bag, Tool, true, s) is SignatureDishes.Dish picked) Pick(picked);
            float listBottom = top + RecipeList.Height(Tool) * s + 8 * s;
            GameUi.Text(new Rect(left, listBottom, RecipeList.Width * s, 40 * s),
                Tool == SignatureDishes.Tool.Pan ? "프라이팬은 요리법에 있는 것만 구울 수 있어요" : "요리법에 없는 재료도 3개까지 섞어 끓일 수 있어요", 10.5f, GameUi.Muted, TextAnchor.UpperLeft, false, true);
            DrawTool(art, s);
            DrawBagItems(new Rect(art.xMax + 14 * s, top, SideWidth * s, art.height), s);

            // 고른 재료 칸
            const float cell = 46, gap = 8;
            int first = Tool == SignatureDishes.Tool.Pan ? 1 : 0, count = Meal.SlotCount - first;
            float x = art.center.x - (count * cell + (count - 1) * gap) * .5f * s, y = art.yMax + 6 * s;
            for (int i = first; i < Meal.SlotCount; i++) DrawSlot(new Rect(x + (i - first) * (cell + gap) * s, y, cell * s, cell * s), i, s);
            y += (cell + 6) * s;

            var meal = Meal.Make(_plan, Tool, 1);
            string text = meal != null ? meal.Name + " · " + meal.Bowls + "그릇" : Tool == SignatureDishes.Tool.Pan ? "요리법을 누르면 재료가 골라져요" : "요리법을 누르거나 물과 재료를 골라 주세요";
            bool notice = Time.unscaledTime < _noticeUntil;
            GameUi.Text(new Rect(art.x - 40 * s, y, art.width + 80 * s, 20 * s), notice ? _notice : text, 12, meal?.Dish != null && !notice ? GameUi.Gold : GameUi.Paper, TextAnchor.MiddleCenter, true);
            if (meal != null)
            {
                meal.PerBowl(out float hunger, out float thirst);
                GameUi.Text(new Rect(art.x - 40 * s, y + 20 * s, art.width + 80 * s, 16 * s), "한 그릇에 " + Recovery(meal.Heal, hunger, thirst) + " · 잘 만들면 더 올라요", 10.5f, GameUi.Muted);
            }
            if (GameUi.Button(new Rect(art.center.x - 80 * s, panel.yMax - (Pad + 36) * s, 160 * s, 36 * s), "요리 시작", GameUi.ButtonKind.Primary, meal != null)) StartCooking();
        }

        private static string Recovery(float heal, float hunger, float thirst) =>
            "체력 +" + Mathf.RoundToInt(heal) + " 포만감 +" + Mathf.RoundToInt(hunger) + " 수분 +" + Mathf.RoundToInt(thirst);

        private void DrawSlot(Rect rect, int i, float s)
        {
            var e = Event.current;
            bool over = rect.Contains(e.mousePosition);
            GameUi.Well(rect, over && _plan[i].HasValue, _plan[i].HasValue);
            if (!(_plan[i] is ResourceType type))
            {
                GameUi.Text(rect, i == Meal.WaterSlot ? "물" : i == Meal.SaltSlot ? "소금" : "재료", 11, new Color(.94f, .84f, .63f, .55f));
                return;
            }
            DrawIngredient(new Rect(rect.x + 5 * s, rect.y + 5 * s, rect.width - 10 * s, rect.height - 10 * s), type);
            if (!over || e.type != EventType.MouseDown || e.button != 0) return;
            _plan[i] = null;
            e.Use();
        }

        // 물은 그릇째 넣는 것이 아니라 붓는 것이라 물만 그린다. 그릇은 가방으로 돌아온다(12-29 사용자).
        private static void DrawIngredient(Rect rect, ResourceType type)
        {
            if (!StewRules.IsWater(type))
            {
                ItemIcons.Draw(rect, type);
                return;
            }
            var color = ItemColors.Of(type);
            var deep = Color.Lerp(color, Color.black, .35f);
            var light = Color.Lerp(color, Color.white, .55f);
            light.a = .8f;
            float size = rect.width, edge = size * .06f;
            GameUi.Rounded(rect, deep, size * .5f);
            GameUi.Rounded(new Rect(rect.x + edge, rect.y + edge, size - edge * 2, size - edge * 2), color, size * .5f - edge);
            float line = Mathf.Max(1f, size * .06f);
            GameUi.Rounded(new Rect(rect.x + size * .24f, rect.y + size * .34f, size * .34f, line), light, line * .5f);
            GameUi.Rounded(new Rect(rect.x + size * .42f, rect.y + size * .56f, size * .30f, line), light, line * .5f);
        }

        // 가방에 있는 것 가운데 이 도구에 넣을 수 있는 것만. 누르면 하나씩 고른다.
        private void DrawBagItems(Rect area, float s)
        {
            GameUi.Text(new Rect(area.x, area.y, area.width, 22 * s), "가방 재료", 14, GameUi.Gold, TextAnchor.MiddleLeft, true);
            const int columns = 3;
            float gap = 6 * s, cell = (area.width - gap * (columns - 1)) / columns, top = area.y + 28 * s;
            var e = Event.current;
            int shown = 0;
            for (int i = 0; i < _bag.SlotCount; i++)
            {
                var slot = _bag.GetSlot(i);
                if (slot.Empty || !Usable(slot.Type) || Earlier(i, slot.Type)) continue;
                var rect = new Rect(area.x + shown % columns * (cell + gap), top + shown / columns * (cell + gap), cell, cell);
                if (rect.yMax > area.yMax) break;
                shown++;
                int left = _bag.Get(slot.Type) - Planned(slot.Type);
                bool over = rect.Contains(e.mousePosition);
                GameUi.Well(rect, over && left > 0);
                ItemIcons.Draw(new Rect(rect.x + 5 * s, rect.y + 4 * s, cell - 10 * s, cell - 10 * s), slot.Type, left > 0 ? 1f : .35f);
                GameUi.Text(new Rect(rect.x, rect.yMax - 17 * s, cell - 4 * s, 15 * s), left.ToString(), 11, GameUi.Paper, TextAnchor.MiddleRight, true);
                if (!over) continue;
                if (e.type == EventType.Repaint) GameUi.Text(new Rect(area.x, area.yMax - 18 * s, area.width, 18 * s), ResourceTypeNames.Korean(slot.Type), 11, GameUi.Paper, TextAnchor.MiddleCenter, true);
                if (e.type != EventType.MouseDown || e.button != 0) continue;
                if (left <= 0) Notice("더 없어요");
                else if (!Add(slot.Type)) Notice(slot.Type == ResourceType.Salt ? "소금은 하나만 넣어요" : StewRules.IsWater(slot.Type) ? "물은 1잔만 넣어요" : "재료는 3개까지 넣어요");
                e.Use();
            }
            if (shown == 0) GameUi.Text(new Rect(area.x, top, area.width, 60 * s), "넣을 수 있는 재료가 없어요", 11, GameUi.Muted, TextAnchor.UpperLeft, false, true);
        }

        private bool Usable(ResourceType type)
        {
            for (int i = 0; i < Meal.SlotCount; i++)
                if (Meal.Fits(i, type, Tool)) return true;
            return false;
        }

        // 같은 물건이 앞 칸에도 있으면 한 번만 보인다.
        private bool Earlier(int index, ResourceType type)
        {
            for (int i = 0; i < index; i++)
                if (!_bag.GetSlot(i).Empty && _bag.GetSlot(i).Type == type) return true;
            return false;
        }

        private void DrawCook(Rect panel, float left, float top, Rect art, float s)
        {
            GameUi.Text(new Rect(left, top, RecipeList.Width * s, 22 * s), _meal.Name, 14, _meal.Dish != null ? GameUi.Gold : GameUi.Paper, TextAnchor.MiddleLeft, true);
            for (int i = 0; i < _run.Steps.Count; i++)
            {
                var row = new Rect(left, top + (30 + i * 34) * s, RecipeList.Width * s, 30 * s);
                bool now = i == _run.Index;
                if (now) GameUi.Rounded(row, new Color(1f, .9f, .65f, .16f), 6 * s);
                GameUi.Text(new Rect(row.x + 8 * s, row.y, 20 * s, row.height), (i + 1).ToString(), 12, GameUi.Muted, TextAnchor.MiddleLeft, true);
                GameUi.Text(new Rect(row.x + 28 * s, row.y, row.width - 90 * s, row.height), _run.Steps[i].Text, 12, now ? GameUi.Paper : GameUi.Muted, TextAnchor.MiddleLeft, now);
                if (i < _run.Index) GameUi.Text(new Rect(row.x, row.y, row.width - 8 * s, row.height), GradeText(_run.Grades[i]), 11.5f, GradeColor(_run.Grades[i]), TextAnchor.MiddleRight, true);
            }

            // 오른쪽 재료 칸 자리까지 써서 가운데에 크게 둔다.
            float wide = panel.xMax - Pad * s - art.x;
            var area = new Rect(art.x, top, wide, art.height);
            var picture = CookingRect(area);
            DrawTool(picture, s);
            DrawGuide(picture, s);
            // 안내를 눌러 마지막 단계가 실패로 끝났으면 창이 닫혔다.
            if (!IsOpen) return;
            DrawGrade(area, s);

            var track = new Rect(art.x, art.yMax + 30 * s, wide, 22 * s);
            var step = _run.Now;
            if (step != null)
            {
                bool notice = Time.unscaledTime < _noticeUntil;
                GameUi.Text(new Rect(track.x, track.y - 26 * s, wide, 22 * s), notice ? _notice : _run.Resting ? "다음 · " + step.Text : step.Text, 14, notice ? GameUi.Danger : GameUi.Paper, TextAnchor.MiddleCenter, true);
                DrawTrack(track, s);
            }
            DrawCards(new Rect(left, track.yMax + 14 * s, panel.xMax - Pad * s - left, 82 * s), s);
            if (!IsOpen) return;
            GameUi.Text(new Rect(left, panel.yMax - (Pad + 12) * s, panel.width - Pad * 2 * s, 16 * s), "바늘이 초록 칸에 왔을 때 재료 카드(숫자 키)나 그림 위의 동그라미(E)를 눌러요 · Esc 그만두기", 10.5f, GameUi.Muted);
        }

        private void DrawTrack(Rect track, float s)
        {
            if (Event.current.type != EventType.Repaint) return;
            GameUi.Rounded(track, new Color(.07f, .035f, .015f, .92f), track.height * .5f);
            float inside = track.width - track.height, from = track.x + track.height * .5f;
            if (_run.Resting) return;
            Zone(CookingRun.GoodHalf, new Color(.42f, .66f, .30f));
            Zone(CookingRun.PerfectHalf, GameUi.Gold);
            float x = from + inside * _run.At;
            GameUi.Rounded(new Rect(x - 3 * s, track.y - 5 * s, 6 * s, track.height + 10 * s), GameUi.Paper, 3 * s);

            void Zone(float half, Color color)
            {
                float a = Mathf.Max(0f, _run.Center - half), b = Mathf.Min(1f, _run.Center + half);
                GameUi.Rounded(new Rect(from + inside * a, track.y + 3 * s, inside * (b - a), track.height - 6 * s), color, 4 * s);
            }
        }

        private void DrawCards(Rect area, float s)
        {
            float gap = 8 * s, width = Mathf.Min(104 * s, (area.width - gap * (_cards.Count - 1)) / _cards.Count);
            float x = area.center.x - (_cards.Count * width + (_cards.Count - 1) * gap) * .5f;
            var e = Event.current;
            for (int i = 0; i < _cards.Count; i++)
            {
                var card = _cards[i];
                var rect = new Rect(x + i * (width + gap), area.y, width, area.height);
                bool over = rect.Contains(e.mousePosition);
                GameUi.Well(rect, over);
                GameUi.KeyCap(new Vector2(rect.x + 4 * s, rect.y + 12 * s), (i + 1).ToString(), 9);
                int n = card.Items.Count;
                float size = 42 * s, step = size * .55f, left = rect.center.x - (size + step * (n - 1)) * .5f;
                for (int k = 0; k < n; k++) DrawIngredient(new Rect(left + step * k, rect.y + 14 * s, size, size), card.Items[k]);
                GameUi.Text(new Rect(rect.x + 2 * s, rect.yMax - 24 * s, width - 4 * s, 20 * s), card.Do == CookingStep.Act.Water ? "물" : ResourceTypeNames.Korean(card.Items[0]), 10.5f, GameUi.Paper, TextAnchor.MiddleCenter, true);
                if (!over || e.type != EventType.MouseDown || e.button != 0) continue;
                e.Use();
                Press(card);
                // 마지막 카드였으면 화면이 바뀌었다.
                if (_page != Page.Cook) return;
            }
            // 조여 드는 테두리가 옆 카드에 가리지 않게 카드를 다 그린 뒤에 그린다.
            for (int i = 0; i < _cards.Count; i++)
                if (_run != null && _run.Now != null && _run.Now.Do == _cards[i].Do)
                    DrawCardGuide(new Rect(x + i * (width + gap), area.y, width, area.height), s);
        }

        private static string GradeText(CookingRun.Grade grade) => grade == CookingRun.Grade.Perfect ? "완벽!" : grade == CookingRun.Grade.Good ? "좋아요" : "아쉬워요";

        private static Color GradeColor(CookingRun.Grade grade) => grade == CookingRun.Grade.Perfect ? GameUi.Gold : grade == CookingRun.Grade.Good ? GameUi.Good : GameUi.Danger;

        private void DrawResult(Rect panel, Rect art, float s)
        {
            var picture = new Rect(panel.center.x - art.width * .5f, art.y + 34 * s, art.width, art.height);
            GameUi.Text(new Rect(panel.x, art.y, panel.width, 30 * s), _meal.Name + " 완성!", 20, GameUi.Gold, TextAnchor.MiddleCenter, true);
            if (Event.current.type == EventType.Repaint)
            {
                ProcessStationWindow.Glow(new Rect(picture.x - 40 * s, picture.y - 40 * s, picture.width + 80 * s, picture.height + 80 * s), new Color(1f, .75f, .35f, .35f));
                DishIcons.Draw(new Rect(picture.x + 24 * s, picture.y + 10 * s, picture.width - 48 * s, picture.height - 48 * s), _meal.ArtId);
            }
            DrawStars(new Vector2(panel.center.x, picture.yMax - 12 * s), _meal.Stars, s);
            _meal.PerBowl(out float hunger, out float thirst);
            GameUi.Text(new Rect(panel.x, picture.yMax + 12 * s, panel.width, 20 * s), _meal.Bowls + "그릇 · 한 그릇에 " + Recovery(_meal.Heal, hunger, thirst), 12, GameUi.Paper);
            GameUi.Text(new Rect(panel.x, picture.yMax + 32 * s, panel.width, 18 * s), "불 옆에 놓았어요. 누구나 먹을 수 있어요", 11, GameUi.Muted);
            float w = 140 * s, h = 36 * s, y = panel.yMax - Pad * s - h;
            // 멀티에서는 방장이 놓은 뒤에 먹을 수 있다.
            if (GameUi.Button(new Rect(panel.center.x - w - 5 * s, y, w, h), "먹기", GameUi.ButtonKind.Primary, _station.Meals.At(_side) != null))
            {
                var eat = _host.Eat;
                int side = _side;
                Close();
                eat(side);
            }
            else if (GameUi.Button(new Rect(panel.center.x + 5 * s, y, w, h), "닫기")) Close();
        }

        private static void DrawStars(Vector2 center, int stars, float s)
        {
            if (Event.current.type != EventType.Repaint) return;
            float size = 34 * s;
            for (int i = 0; i < Meal.MaxStars; i++)
            {
                var rect = new Rect(center.x + (i - (Meal.MaxStars - 1) * .5f) * (size + 6 * s) - size * .5f, center.y - size * .5f, size, size);
                var old = GUI.color;
                GUI.color = old * (i < stars ? GameUi.Gold : new Color(0f, 0f, 0f, .5f));
                GUI.DrawTexture(rect, Star, ScaleMode.ScaleToFit, true);
                GUI.color = old;
            }
        }
    }
}
