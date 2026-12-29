using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    // 모닥불에 건 냄비(GDD 5-2). 12-28 사용자: 냄비를 걸면 꼬챙이 자리에 냄비가 걸리고, 재료는 골라 두었다가 한 번에 넣는다.
    // - 냄비가 걸린 동안은 굽는 칸 대신 냄비 칸(물 1·재료 3·소금 1)이 나온다. 다시 구우려면 빈 냄비를 내린다.
    // - 가방에서 누른 것은 칸에 골라만 두고(가방에서 아직 빠지지 않음), "끓이기"를 누를 때 모두 넣는다.
    // - 프라이팬(12-29)을 올리면 물 칸이 없고, 요리법(ProcessStationWindow.Recipes)대로 골라야 굽는다.
    // - 다 된 냄비는 불 옆에 내려놓고, 거기서 E로 떠먹는다(사냥 쪽 IslandField.Stew). 그동안 창에는 굽는 칸이 돌아온다.
    public partial class ProcessStationWindow
    {
        private const float PotHeight = 92f;
        // "비우기"를 잘못 눌러 요리를 버리지 않게, 이 시간(초) 안에 한 번 더 눌러야 한다.
        private const float DumpConfirmSeconds = 2.5f;
        // 칸은 왼쪽부터 물, 재료 셋, 소금. CookingPot의 칸 번호를 그대로 쓴다.
        private readonly ResourceType?[] _plan = new ResourceType?[CookingPot.SlotCount];
        private readonly List<ResourceType> _mix = new List<ResourceType>();
        private readonly List<ResourceCost> _dumped = new List<ResourceCost>();
        private readonly ResourceCost[] _one = new ResourceCost[1];
        private float _dumpUntil;

        // 가까이 가지 않아도 요리가 있는지 알 수 있게 E 안내에 붙인다.
        private static string PotLabel(CookingPot pot)
        {
            if (pot == null || !pot.Installed) return "";
            switch (pot.Now)
            {
                case CookingPot.Phase.Done: return " · " + pot.Name + " " + pot.Left + "그릇";
                case CookingPot.Phase.Cooking: return " · " + pot.Name + (pot.Pan ? " 굽는 중" : " 끓는 중");
                default: return "";
            }
        }

        // 굽던 것이 남아 있으면(예전 저장본) 다 꺼낼 때까지 굽는 칸을 보인다.
        private bool PotShown => _station != null && _station.Pot != null && _station.Pot.Installed && _station.AllFree();

        private const float BesideHeight = 44f;
        private bool PotBeside => _station != null && _station.Pot != null && _station.Pot.Aside;

        // ---- 고르기

        private void ClearPlan()
        {
            System.Array.Clear(_plan, 0, _plan.Length);
            _dumpUntil = 0f;
        }

        private bool HasPlan
        {
            get
            {
                foreach (var item in _plan)
                    if (item.HasValue) return true;
                return false;
            }
        }

        private int Planned(ResourceType type)
        {
            int n = 0;
            foreach (var item in _plan)
                if (item == type) n++;
            return n;
        }

        // 골라 둔 사이 가방에서 없어졌거나 다른 사람이 그 칸을 채웠으면 고른 것을 뺀다.
        private void CheckPlan()
        {
            for (int i = 0; i < _plan.Length; i++)
            {
                if (!(_plan[i] is ResourceType type)) continue;
                if (!PotShown || Closed || _station.Pot.Item(i).HasValue || Planned(type) > _bag.Get(type)) _plan[i] = null;
            }
        }

        // 다 된 요리가 남아 있으면 더 넣을 수 없다.
        private bool Closed => _station.Pot.Now == CookingPot.Phase.Done;

        // 가방의 이 칸이 냄비 몫인지. 땔감(장작·상한 음식)은 냄비가 걸려 있어도 불로 간다.
        private bool PotTakes(int index)
        {
            var slot = _bag.GetSlot(index);
            if (slot.Empty || _station.Pot == null) return false;
            return ResourceTypeNames.IsPot(slot.Type) || _station.Pot.Installed && !FireSource.IsFuel(slot.Type);
        }

        private void PutToPot(int index, int times)
        {
            var type = _bag.GetSlot(index).Type;
            var pot = _station.Pot;
            if (ResourceTypeNames.IsPot(type)) HangPot(type);
            else if (!PotShown) Notice("굽던 음식을 먼저 꺼내 주세요");
            else if (!CookingPot.Accepts(type)) Notice(ResourceTypeNames.Korean(type) + " · " + pot.Word("에는", "에는") + " 넣을 수 없어요");
            else if (pot.Pan && StewRules.IsWater(type)) Notice("프라이팬에는 물을 넣지 않아요");
            else if (Closed) Notice("남은 요리를 다 먹거나 비운 뒤에 넣을 수 있어요");
            else
                for (int k = 0; k < times; k++)
                {
                    if (Planned(type) >= _bag.Get(type))
                    {
                        if (k == 0) Notice("더 없어요");
                        return;
                    }
                    int free = FreePlace(type);
                    if (free < 0)
                    {
                        if (k == 0) Notice(type == ResourceType.Salt ? "소금은 하나만 넣어요" : StewRules.IsWater(type) ? "물은 1잔만 넣어요" : "재료는 3개까지 넣어요");
                        return;
                    }
                    _plan[free] = type;
                }
        }

        // 냄비에도 비어 있고 골라 둔 것도 없는 칸. 없으면 -1.
        private int FreePlace(ResourceType type)
        {
            int from = CookingPot.FirstIngredient, to = from + CookingPot.Ingredients - 1;
            if (type == ResourceType.Salt) from = to = CookingPot.SaltSlot;
            else if (StewRules.IsWater(type)) from = to = CookingPot.WaterSlot;
            for (int i = from; i <= to; i++)
                if (!_plan[i].HasValue && !_station.Pot.Item(i).HasValue) return i;
            return -1;
        }

        // ---- 하기

        private void Ask(CookingPot.Act act, int value) => ProcessStation.Net.RequestPot(_station, act, value);

        // 가방에서 1개를 뺀다.
        private bool Spend(ResourceType type)
        {
            _one[0] = new ResourceCost(type, 1);
            return _bag.TrySpend(_one, null);
        }

        private void HangPot(ResourceType kind)
        {
            if (_station.Pot.Installed) Notice("이미 " + _station.Pot.Word("가", "이") + " 올라가 있어요");
            else if (_station.Pot.Aside) Notice("옆에 둔 " + _station.Pot.Word("를", "을") + " 먼저 써 주세요");
            else if (!_station.AllFree()) Notice("굽던 음식을 먼저 꺼내 주세요");
            else if (Spend(kind))
            {
                if (ProcessStation.Net != null) Ask(CookingPot.Act.Install, (int)kind);
                else _station.Pot.Install(kind);
                _station.ReportUse(ProcessStation.Use.Put);
                Notice(CookingPot.Word(kind, "를 걸었어요", "을 올렸어요"));
            }
        }

        // 고른 것을 모두 넣는다. 멀티에서는 하나씩 부탁해도 방장이 순서대로 받으므로 한 번에 들어간 것과 같다.
        private void PutPlan()
        {
            bool more = _station.Pot.Now == CookingPot.Phase.Cooking;
            // 물은 맨 나중에. 먼저 부으면 재료 하나만 든 채로 끓기 시작한다.
            for (int i = CookingPot.SlotCount - 1; i >= 0; i--)
                if (i != CookingPot.WaterSlot) PutPlanned(i);
            PutPlanned(CookingPot.WaterSlot);
            ClearPlan();
            _station.ReportUse(ProcessStation.Use.Put);
            Notice(more ? "더 넣었어요" : _station.Pot.Pan ? "굽기 시작했어요" : "끓이기 시작했어요");
        }

        private void PutPlanned(int i)
        {
            if (!(_plan[i] is ResourceType type) || !Spend(type)) return;
            if (ProcessStation.Net != null) Ask(CookingPot.Act.Put, (int)type);
            else if (!_station.Pot.Put(type, out var vessel)) Return(type, 1);
            else if (vessel.HasValue) Return(vessel.Value, 1);
        }

        private void RemovePot()
        {
            if (_bag.SpaceFor(_station.Pot.Kind) <= 0)
            {
                Notice("가방이 가득 찼어요");
                return;
            }
            if (ProcessStation.Net != null) Ask(CookingPot.Act.Remove, 0);
            else if (_station.Pot.Remove()) Return(_station.Pot.Kind, 1);
            ClearPlan();
            _station.ReportUse(ProcessStation.Use.Take);
            Notice(_station.Pot.Word("를", "을") + " 내렸어요");
        }

        private void DumpPot()
        {
            var pot = _station.Pot;
            bool raw = pot.Now == CookingPot.Phase.Filling;
            if (Time.unscaledTime >= _dumpUntil)
            {
                _dumpUntil = Time.unscaledTime + DumpConfirmSeconds;
                Notice(!raw ? "한 번 더 누르면 요리를 버려요" : pot.Pan ? "한 번 더 누르면 재료를 꺼내요" : "한 번 더 누르면 재료를 꺼내요 (물은 버려요)");
                return;
            }
            _dumpUntil = 0f;
            if (ProcessStation.Net != null) Ask(CookingPot.Act.Dump, 0);
            else
            {
                _dumped.Clear();
                pot.Dump(_dumped);
                foreach (var item in _dumped) Return(item.Type, item.Amount);
            }
            Notice(pot.Word("를", "을") + " 비웠어요");
        }

        // ---- 그리기

        private ResourceType? Shown(int i) => _station.Pot.Item(i) ?? _plan[i];

        // 이미 든 것과 고른 것을 합친 재료.
        private List<ResourceType> Mix()
        {
            _mix.Clear();
            for (int i = CookingPot.FirstIngredient; i < CookingPot.FirstIngredient + CookingPot.Ingredients; i++)
                if (Shown(i) is ResourceType type) _mix.Add(type);
            return _mix;
        }

        // 이미 든 것과 고른 것으로 되는 대표 요리. 아니면 null.
        private SignatureDishes.Dish MixDish() => SignatureDishes.Find(Mix(), Shown(CookingPot.SaltSlot).HasValue, _station.Pot.Tool);

        // 팬 그림(Station/Pan) 속 팬 한가운데. 손잡이가 오른쪽에 있어 그림 가운데보다 왼쪽이다.
        private const float PanCenterX = .37f, PanCenterY = .47f;

        // 걸린 냄비 자리. 그림 속 매듭이 가로 막대에 오게 맞춘다. 프라이팬은 장작 위에 놓인다.
        private Rect PotRect(float left, float rackTop, float gridWidth, float s)
        {
            if (_station.Pot.Pan)
            {
                float wide = 156 * s;
                return new Rect(left + gridWidth * .5f - wide * PanCenterX, rackTop + 46 * s, wide, wide);
            }
            float size = 124 * s;
            return new Rect(left + (gridWidth - size) * .5f, rackTop + 53 * s - size * .155f, size, size);
        }

        // 냄비 그림. 불빛(flicker 0~1)이 바닥에 비친다. 0이면 꺼진 불이라 어둡게만.
        private void DrawHungPot(Rect rect, float flicker, float s)
        {
            if (_station.Pot.Pan)
            {
                DrawPan(rect, flicker, s);
                return;
            }
            var picture = GameSkin.Get("Station/" + (_station.Pot.Kind == ResourceType.TinPot ? "Tin" : "") + (_station.Pot.Item(CookingPot.WaterSlot).HasValue ? "PotFull" : "Pot"));
            if (picture == null) return;
            var old = GUI.color;
            GUI.color = old * new Color(.80f, .74f, .70f, 1f);
            GUI.DrawTexture(rect, picture, ScaleMode.StretchToFill, true);
            GUI.color = old;
            if (_station.IsRunning)
                Glow(new Rect(rect.x + rect.width * .08f, rect.y + rect.height * .58f, rect.width * .84f, rect.height * .56f), new Color(1f, .42f, .08f, .5f + .15f * flicker));
        }

        // 프라이팬과 그 위에 놓인 것. 굽는 동안은 넣은 재료, 다 되면 요리가 보인다.
        private void DrawPan(Rect rect, float flicker, float s)
        {
            var pot = _station.Pot;
            var picture = GameSkin.Get("Station/Pan");
            var old = GUI.color;
            GUI.color = old * new Color(.86f, .80f, .76f, 1f);
            if (picture != null) GUI.DrawTexture(rect, picture, ScaleMode.StretchToFill, true);
            GUI.color = old;
            var middle = new Vector2(rect.x + rect.width * PanCenterX, rect.y + rect.height * PanCenterY);
            if (_station.IsRunning)
                Glow(new Rect(middle.x - rect.width * .32f, rect.y + rect.height * .50f, rect.width * .64f, rect.height * .36f), new Color(1f, .42f, .08f, .45f + .15f * flicker));
            if (pot.Now == CookingPot.Phase.Done && pot.Dish != null)
            {
                float d = 54 * s;
                DishIcons.Draw(new Rect(middle.x - d * .5f, middle.y - d * .56f, d, d), pot.Dish);
                return;
            }
            int n = 0;
            for (int i = 0; i < CookingPot.Ingredients; i++)
                if (pot.Item(CookingPot.FirstIngredient + i).HasValue) n++;
            float size = 28 * s, x = middle.x - n * size * .5f;
            for (int i = 0; i < CookingPot.Ingredients; i++)
                if (pot.Item(CookingPot.FirstIngredient + i) is ResourceType type)
                {
                    ItemIcons.Draw(new Rect(x, middle.y - size * .6f, size, size), type);
                    x += size;
                }
        }

        // 막대 위에 늘어놓은 넣을 칸(냄비 그림은 불과 같이 DrawFlames가 그린다). 가리킨 칸의 안내를 돌려준다.
        private string DrawPot(float left, float slotTop, float rackTop, float gridWidth, float s, Event e)
        {
            var pot = _station.Pot;
            var hung = PotRect(left, rackTop, gridWidth, s);
            float size = hung.width, cx = left + gridWidth * .5f;
            if (pot.Now == CookingPot.Phase.Done || pot.Now == CookingPot.Phase.Cooking && _station.IsRunning)
                Steam(new Rect(cx - 30 * s, hung.y + size * .42f, 60 * s, 40 * s), 0, s);

            const float cell = 46, gap = 9;
            // 프라이팬에는 물 칸이 없다.
            int first = pot.Pan ? 1 : 0, count = CookingPot.SlotCount - first;
            float x = cx - (count * cell + (count - 1) * gap) * .5f * s - first * (cell + gap) * s;
            string hover = null;
            for (int k = first; k < CookingPot.SlotCount; k++)
            {
                int i = k == 0 ? CookingPot.WaterSlot : k == CookingPot.SlotCount - 1 ? CookingPot.SaltSlot : CookingPot.FirstIngredient + k - 1;
                hover = DrawPotSlot(new Rect(x + k * (cell + gap) * s, slotTop - 8 * s, cell * s, cell * s), i, s, e) ?? hover;
            }
            return hover;
        }

        private string DrawPotSlot(Rect rect, int i, float s, Event e)
        {
            bool over = rect.Contains(e.mousePosition), chosen = _plan[i].HasValue;
            GameUi.Well(rect, over && !Closed, chosen);
            string kind = i == CookingPot.WaterSlot ? "물" : i == CookingPot.SaltSlot ? "소금" : "재료";
            if (!(Shown(i) is ResourceType type))
            {
                GameUi.Text(rect, kind, 11, new Color(.94f, .84f, .63f, .55f));
                if (!over || ItemDrag.Pending || Closed) return null;
                if (_station.Pot.Pan) return i == CookingPot.SaltSlot ? "프라이팬 요리에는 모두 소금이 들어가요" : "왼쪽 요리법대로 재료를 골라 주세요";
                return i == CookingPot.WaterSlot ? "연못 물, 끓인 물, 정제수 가운데 1잔" : i == CookingPot.SaltSlot ? "소금은 없어도 돼요 (회복량 +10%)" : "고기·생선·열매를 3개까지 (종류가 다르면 더 좋아요)";
            }
            // 아직 고르기만 한 것은 조금 흐리게 보인다.
            // 물은 그릇째 넣는 것이 아니라 붓는 것이라 물만 그린다. 그릇은 넣는 순간 가방으로 돌아온다(12-29 사용자).
            bool water = i == CookingPot.WaterSlot;
            if (water) DrawPouredWater(Shrink(rect, 6 * s), type, chosen ? .7f : 1f);
            else ItemIcons.Draw(Shrink(rect, 5 * s), type, chosen ? .8f : 1f);
            if (!over || ItemDrag.Pending) return null;
            string name = ResourceTypeNames.Korean(WaterVessels.Water(type));
            if (!chosen) return name + " · " + _station.Pot.Word("에", "에") + " 들어 있어요";
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                _plan[i] = null;
                e.Use();
                return null;
            }
            return name + " · 눌러서 빼기" + (water ? " (물만 붓고 " + ResourceTypeNames.Korean(WaterVessels.Empty(type)) + " 돌려받기)" : "");
        }

        // 칸에 부은 물: 물 종류 색의 둥근 수면과 물결 두 줄.
        private static void DrawPouredWater(Rect rect, ResourceType type, float alpha)
        {
            var color = ItemColors.Of(type);
            var deep = Color.Lerp(color, Color.black, .35f);
            var light = Color.Lerp(color, Color.white, .55f);
            deep.a = color.a = alpha;
            light.a = alpha * .8f;
            float size = rect.width, edge = size * .06f;
            GameUi.Rounded(rect, deep, size * .5f);
            var inside = Shrink(rect, edge);
            GameUi.Rounded(inside, color, inside.width * .5f);
            float line = Mathf.Max(1f, size * .06f);
            GameUi.Rounded(new Rect(rect.x + size * .24f, rect.y + size * .34f, size * .34f, line), light, line * .5f);
            GameUi.Rounded(new Rect(rect.x + size * .42f, rect.y + size * .56f, size * .30f, line), light, line * .5f);
        }

        // 든 것과 고른 것으로 요리가 되는지. 프라이팬은 요리법에 있는 조합이어야 한다.
        private bool Boils => _station.Pot.Pan ? MixDish() != null : Shown(CookingPot.WaterSlot).HasValue && Mix().Count > 0;

        // 냄비 아래 세 줄: 무엇이 되는지, 한 그릇의 회복량, 그리고 끓이기·비우기(빈 냄비면 내리기).
        private void DrawPotButtons(Rect area, float s)
        {
            var pot = _station.Pot;
            bool boils = Boils;
            var dish = MixDish();
            string text = pot.Now == CookingPot.Phase.Done ? pot.Name + " · " + pot.Left + "/" + pot.Bowls + "그릇"
                : pot.Now == CookingPot.Phase.Cooking && !HasPlan ? pot.Name + " · " + (!_station.IsRunning ? _station.PausedText : pot.Pan ? "굽는 중" : "끓는 중")
                : boils ? StewRules.Name(_mix, dish) + " · " + StewRules.Bowls(_mix.Count, pot.Tool) + "그릇"
                : "";
            if (text.Length > 0)
            {
                StewRules.PerBowl(_mix, Shown(CookingPot.WaterSlot), Shown(CookingPot.SaltSlot).HasValue, pot.Tool, dish, out float hunger, out float thirst);
                GameUi.Text(new Rect(area.x, area.y + 21 * s, area.width, 18 * s),
                    "한 그릇에 체력 +" + Mathf.RoundToInt(StewRules.Heal(dish)) + " 포만감 +" + Mathf.RoundToInt(hunger) + " 수분 +" + Mathf.RoundToInt(thirst),
                    11, GameUi.Muted, TextAnchor.MiddleCenter);
            }
            else text = !pot.Pan ? "물과 재료를 골라 한 번에 끓여요" : _mix.Count > 0 ? "요리법에 있는 조합만 구울 수 있어요" : "요리법대로 재료와 소금을 골라 구워요";
            // 대표 요리가 되는 조합이면 이름이 금색이다.
            GameUi.Text(new Rect(area.x, area.y, area.width, 22 * s), text, 11.5f, dish != null ? GameUi.Gold : GameUi.Paper, TextAnchor.MiddleCenter, true);

            float half = (area.width - 8 * s) * .5f, y = area.y + 47 * s, h = 34 * s;
            bool cooking = pot.Now == CookingPot.Phase.Cooking;
            string go = cooking ? "더 넣기" : pot.Pan ? "굽기" : "끓이기";
            // 끓는 동안은 진행 막대. 재료를 더 고르면 그 자리에 단추가 나온다.
            if (pot.Now == CookingPot.Phase.Done)
            {
                if (GameUi.Button(new Rect(area.x, y, half, h), "옆에 내려놓기", GameUi.ButtonKind.Primary)) CookingPot.AskSetAside(_station);
            }
            else if (cooking && !HasPlan)
                GameUi.ProgressBar(new Rect(area.x, y + 7 * s, half, 20 * s), pot.Progress, _station.IsRunning ? Color.white : new Color(.55f, .55f, .55f));
            else if (GameUi.Button(new Rect(area.x, y, half, h), go, GameUi.ButtonKind.Primary, boils && HasPlan)) PutPlan();
            var other = new Rect(area.xMax - half, y, half, h);
            if (pot.HasContents)
            {
                if (GameUi.Button(other, "비우기", GameUi.ButtonKind.Secondary)) DumpPot();
            }
            else if (GameUi.Button(other, pot.Word() + " 내리기", GameUi.ButtonKind.Secondary)) RemovePot();
        }

        // 옆에 내려놓은 냄비 한 줄: 남은 요리는 비우기, 빈 냄비는 다시 걸기.
        private void DrawPotBeside(Rect area, float s)
        {
            var pot = _station.Pot;
            float button = 92 * s;
            var press = new Rect(area.xMax - button, area.y + 6 * s, button, 32 * s);
            string text = pot.HasContents ? "옆에 둔 " + pot.Word() + " · " + pot.Name + " " + pot.Left + "그릇" : "옆에 둔 빈 " + pot.Word();
            GameUi.Text(new Rect(area.x, press.y, area.width - button - 6 * s, press.height), text, 11.5f, GameUi.Paper, TextAnchor.MiddleLeft, true);
            if (pot.HasContents)
            {
                if (GameUi.Button(press, "비우기", GameUi.ButtonKind.Secondary)) DumpPot();
            }
            else if (GameUi.Button(press, pot.Pan ? "다시 올리기" : "다시 걸기", GameUi.ButtonKind.Primary)) RehangPot();
        }

        private void RehangPot()
        {
            if (!_station.AllFree())
            {
                Notice("굽던 음식을 먼저 꺼내 주세요");
                return;
            }
            if (ProcessStation.Net != null) Ask(CookingPot.Act.Rehang, 0);
            else _station.Pot.Rehang();
            _station.ReportUse(ProcessStation.Use.Put);
            Notice(_station.Pot.Word("를 걸었어요", "을 올렸어요"));
        }

        // 할 일이 없을 때 창 맨 아래에 보이는 말.
        private string PotTip()
        {
            var pot = _station.Pot;
            if (pot.Pan)
            {
                if (pot.Now == CookingPot.Phase.Done) return "프라이팬을 옆에 내려놓고 E로 먹어요";
                if (pot.Now == CookingPot.Phase.Cooking) return "다 구우면 프라이팬을 옆에 내려놓고 먹어요";
                return Boils ? "굽기를 누르면 모두 들어가요" : "왼쪽 요리법을 누르면 재료가 골라져요";
            }
            if (pot.Now == CookingPot.Phase.Done) return "냄비를 옆에 내려놓고 E로 떠먹어요";
            if (pot.Now == CookingPot.Phase.Cooking) return Mix().Count + 1 > pot.Bowls ? "재료를 더 넣으면 처음부터 다시 끓어요" : "다 끓으면 냄비를 옆에 내려놓고 떠먹어요";
            if (!HasPlan) return "가방의 물과 재료나 왼쪽 요리법을 눌러 골라 주세요";
            return Boils ? "끓이기를 누르면 모두 들어가요" : Shown(CookingPot.WaterSlot).HasValue ? "재료를 1개 이상 골라 주세요" : "물 1잔을 골라 주세요";
        }
    }
}
