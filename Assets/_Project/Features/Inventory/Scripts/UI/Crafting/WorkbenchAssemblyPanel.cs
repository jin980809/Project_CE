using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 조립 패널(12-10 사용자 스케치). 가방 창의 작업대 탭과 제작 탭이 같이 쓴다(오른쪽은 가방 창의 가방 칸).
    /// 12-11 사용자: 손 제작은 땅바닥에서, 작업대 제작은 작업대에서 같은 방식으로 만든다. 작업대에서는 손 제작법도 만들 수 있다.
    /// - 왼쪽: 만들 것 목록(동그라미, 위아래로 굴림). 고르면 가운데에 그 모델이 반투명으로 뜬다.
    /// - 오른쪽 가방 칸을 좌클릭(1개, Shift+클릭은 가진 만큼)하거나(12-11: 드래그는 1개씩) 가운데로 끌어 놓으면 맞는 부분이 실제 모양으로 찬다
    ///   (돌 → 도끼날, 나무 → 손잡이, 풀잎 → 끈). 2개 이상 드는 재료는 넣은 비율만큼 찬다(2개 중 1개 = 50%).
    /// 12-11 사용자: 무슨 재료가 드는지 플레이어가 모르게 한다. 필요한 재료 이름·개수는 어디에도 보여 주지 않고,
    ///   가방에서 넣어 보며 알아낸다. 재료 칸 클릭으로 넣기는 없앴다.
    /// 12-15 사용자: 몇 가지가 드는지는 보이게 한다. 가운데 아래에 재료 종류 수만큼 물음표 동그라미를 두고, 맞는 재료를 넣으면 그 칸에 재료가 드러난다(우클릭으로 빼기).
    ///   한 번 만들어 본 제작법은 처음부터 재료와 필요한 개수를 보여 준다.
    /// 12-28 사용자(GDD 8-2): 안 만들어 본 제작법은 다시 물음표로 가린다(12-22의 흐린 그림은 뺌). 만들어 본 것은 재료와 개수를 보여 준다.
    /// 12-15 사용자: 한 번 만들어 본 것은 만들기 왼쪽의 - + 로 여러 개를 고른다. 재료도 그 배수만큼 넣어야 한다.
    /// - 다 넣으면 "만들기"가 켜지고, 누르면 바로 가방에 들어가며 가운데 모델은 없어진다(Crafter.TryCraftNow).
    /// 12-11 사용자: 넣은 재료는 가방에서 바로 빠지고, 만들지 않으면 돌려준다(창 닫기·다른 것 고르기·탭 바꾸기·작업대에서 멀어짐).
    /// 가방이 차 있으면 발밑에 떨어뜨린다. 만들기를 누르면 올려 둔 재료를 가방에 되돌린 뒤 보통 제작(방장 판정 포함)으로 만든다.
    /// </summary>
    internal sealed class WorkbenchAssemblyPanel : ICraftPanel
    {
        // 12-18 사용자: 작업대 옆에 보관 상자까지 같이 띄우면 1080p 이하 16:9 화면에서 넘쳐서 600 → 480, 470 → 430으로 줄였다.
        public const float PreferredWidth = 480;
        public static float PreferredHeight(float s) => 430 * s;

        private static readonly Color ListColor = new Color(.14f, .09f, .057f, 1f);
        private static readonly Color HeaderColor = new Color(.17f, .115f, .075f, 1f);
        private static readonly Color SlotColor = GameUi.Slot;
        private static readonly Color SlotHover = GameUi.SlotHover;
        private static readonly Color Accent = GameUi.Gold;
        private static readonly Color Ready = GameUi.Good;
        private static readonly Color Short = new Color(1f, .5f, .42f, 1f);
        private static readonly Color Muted = GameUi.Muted;

        private readonly Crafter _crafter;
        private readonly IResourceStore _store;
        // Hand = 땅바닥(맨손 제작법만), Workbench = 작업대(모든 제작법).
        private readonly CraftingRecipe.Place _place;
        private readonly WorkbenchModelPreview _preview = new WorkbenchModelPreview();
        private readonly Dictionary<ResourceType, int> _placed = new Dictionary<ResourceType, int>();
        private readonly Dictionary<ResourceType, float> _fill = new Dictionary<ResourceType, float>();
        private readonly List<CraftingRecipe> _book = new List<CraftingRecipe>();
        private readonly List<ResourceType> _kinds = new List<ResourceType>();
        private CraftingRecipe _selected;
        // 한 번에 만들 횟수. 만들어 본 제작법만 1보다 크게 고를 수 있다.
        private int _batch = 1;
        private Rect _area, _previewRect;
        private Vector2 _scroll;
        private bool _rotating;
        private string _notice;
        private float _noticeUntil;
        private GUIStyle _title, _name, _small, _center, _count;
        private static Texture2D _disc;

        public WorkbenchAssemblyPanel(Crafter crafter, IResourceStore store, CraftingRecipe.Place place)
        {
            _crafter = crafter;
            _store = store;
            _place = place;
            if (_crafter != null) _crafter.Crafted += OnCrafted;
        }

        public bool Contains(Vector2 p) => _area.width > 0 && _area.Contains(p);

        /// <summary>창을 닫거나 다른 탭으로 갈 때. 올려 둔 재료를 가방에 돌려준다.</summary>
        public void Hide()
        {
            _area = default;
            _preview.Hide();
            ReturnAll();
        }

        public void Dispose()
        {
            ReturnAll();
            if (_crafter != null) _crafter.Crafted -= OnCrafted;
            _preview.Dispose();
        }

        // 올려 둔 재료를 모두 가방에 돌려준다(가방이 차면 발밑에).
        private void ReturnAll()
        {
            if (_placed.Count == 0) return;
            foreach (var pair in _placed) Give(pair.Key, pair.Value);
            _placed.Clear();
        }

        private void ReturnType(ResourceType type)
        {
            if (!_placed.TryGetValue(type, out int n)) return;
            _placed.Remove(type);
            Give(type, n);
        }

        private void Give(ResourceType type, int amount)
        {
            if (amount <= 0) return;
            int added = _store != null ? _store.Add(type, amount) : 0;
            if (added >= amount || _crafter == null) return;
            var t = _crafter.transform;
            GroundItem.Spawn(type, amount - added, t.position + t.forward * .4f + Vector3.up, Vector3.up * 2);
        }

        public bool Add(ResourceType type, int amount)
        {
            if (amount <= 0) return false;
            string name = ResourceTypeNames.Korean(type);
            if (_selected == null)
            {
                Notice("왼쪽 목록에서 만들 것을 먼저 고르세요");
                return true;
            }
            int need = Need(_selected, type) * _batch;
            if (need <= 0)
            {
                Notice(name + "은(는) " + _selected.Name + " 재료가 아니에요");
                return true;
            }
            int placed = Placed(type);
            int have = _store != null ? _store.Get(type) : 0;
            int add = Mathf.Min(amount, need - placed, have);
            if (add <= 0)
            {
                Notice(placed >= need ? name + "은(는) 다 넣었어요" : "가방에 " + name + "이(가) 더 없어요");
                return true;
            }
            // 가방에서 바로 뺀다(12-11 사용자). 만들지 않으면 ReturnAll로 돌려준다.
            if (!_store.TrySpend(new[] { new ResourceCost(type, add) }, null)) return true;
            _placed[type] = placed + add;
            return true;
        }

        /// <summary>고른 제작법에 type이 아직 몇 개 더 들어가야 하는지(재료가 아니거나 고른 것이 없으면 0). 옆 상자에서 꺼낼 개수를 정할 때 쓴다.</summary>
        public int Missing(ResourceType type)
        {
            if (_selected == null) return 0;
            return Mathf.Max(0, Need(_selected, type) * _batch - Placed(type));
        }

        /// <summary>type을 더 넣을 수 없을 때 까닭을 띄운다(고른 것 없음·재료 아님·다 넣음).</summary>
        public void Explain(ResourceType type)
        {
            string name = ResourceTypeNames.Korean(type);
            if (_selected == null) Notice("왼쪽 목록에서 만들 것을 먼저 고르세요");
            else if (Need(_selected, type) <= 0) Notice(name + "은(는) " + _selected.Name + " 재료가 아니에요");
            else Notice(name + "은(는) 다 넣었어요");
        }

        private static int Need(CraftingRecipe recipe, ResourceType type)
        {
            int need = 0;
            foreach (var cost in recipe.Costs)
                if (cost.Type == type) need += cost.Amount;
            return need;
        }

        // 만들 개수를 바꾼다. 줄이면 남게 된 재료는 가방으로 돌려준다.
        private void SetBatch(int batch)
        {
            _batch = Mathf.Clamp(batch, 1, CraftingRecipe.MaxBatch);
            foreach (var cost in _selected.Costs)
            {
                int extra = Placed(cost.Type) - Need(_selected, cost.Type) * _batch;
                if (extra <= 0) continue;
                _placed[cost.Type] -= extra;
                Give(cost.Type, extra);
            }
        }

        // 가방과 올려 둔 것을 더해 그만큼 만들 재료가 있는지(기획서 7-2: 최대는 가진 재료로 만들 수 있는 만큼).
        private bool Affordable(int batch)
        {
            if (batch > CraftingRecipe.MaxBatch) return false;
            foreach (var cost in _selected.Costs)
                if (Placed(cost.Type) + (_store != null ? _store.Get(cost.Type) : 0) < Need(_selected, cost.Type) * batch) return false;
            return true;
        }

        private int Placed(ResourceType type) => _placed.TryGetValue(type, out int n) ? n : 0;

        private void Notice(string text)
        {
            _notice = text;
            _noticeUntil = Time.unscaledTime + 2.5f;
        }

        private void Select(CraftingRecipe recipe)
        {
            ReturnAll();
            _selected = recipe;
            _batch = 1;
            _preview.Hide();
        }

        private void OnCrafted(CraftingRecipe recipe)
        {
            if (recipe != _selected) return;
            // 다 만들면 가운데 모델을 치운다(12-10 사용자: "중앙 모델링은 없어지고").
            _selected = null;
            ReturnAll();
            _preview.Hide();
        }

        private bool Complete(CraftingRecipe recipe)
        {
            foreach (var cost in recipe.Costs)
                if (Placed(cost.Type) < Need(recipe, cost.Type) * _batch) return false;
            return true;
        }

        public string Draw(Rect area, float s, Font font)
        {
            EnsureStyles(font, s);
            _area = area;
            var e = Event.current;
            _book.Clear();
            foreach (var recipe in RecipeDatabase.All)
                if (_place == CraftingRecipe.Place.Workbench || recipe.Where == CraftingRecipe.Place.Hand) _book.Add(recipe);
            if (_selected != null && !_book.Contains(_selected)) Select(null);

            float listWidth = 104 * s, gap = 10 * s;
            string hover = DrawList(new Rect(area.x, area.y, listWidth, area.height), s, e);
            hover = DrawBench(new Rect(area.x + listWidth + gap, area.y, area.width - listWidth - gap, area.height), s, e) ?? hover;
            return hover;
        }

        // 왼쪽: 만들 것 동그라미 목록.
        private string DrawList(Rect area, float s, Event e)
        {
            float head = 28 * s;
            Fill(new Rect(area.x, area.y, area.width, head), HeaderColor);
            _small.normal.textColor = GameUi.Paper;
            GUI.Label(new Rect(area.x, area.y, area.width, head), "제작 목록", Centered(_small));
            var listArea = new Rect(area.x, area.y + head, area.width, area.height - head);
            Fill(listArea, ListColor);
            float disc = 62 * s, label = 18 * s, row = disc + label + 8 * s;
            var view = new Rect(0, 0, listArea.width - 16 * s, Mathf.Max(listArea.height - 8 * s, _book.Count * row));
            string hover = null;
            _scroll = GUI.BeginScrollView(new Rect(listArea.x + 2 * s, listArea.y + 4 * s, listArea.width - 2 * s, listArea.height - 8 * s), _scroll, view, false, false);
            for (int i = 0; i < _book.Count; i++)
            {
                var recipe = _book[i];
                var ring = new Rect((view.width - disc) * .5f, i * row + 2 * s, disc, disc);
                bool over = new Rect(0, i * row, view.width, row).Contains(e.mousePosition) && !ItemDrag.Pending;
                bool chosen = recipe == _selected;
                // 재료를 가졌는지로 밝기를 바꾸면 무엇이 드는지 짐작되므로 모두 같은 밝기로 그린다.
                Disc(ring, chosen ? Accent : new Color(1, 1, 1, .3f));
                Disc(Shrink(ring, 3 * s), over ? SlotHover : SlotColor);
                ItemIcons.Draw(Shrink(ring, disc * .2f), recipe.Output, 1f);
                _small.normal.textColor = chosen ? Accent : Color.white;
                GUI.Label(new Rect(0, ring.yMax, view.width, label), recipe.Name, Centered(_small));
                if (!over) continue;
                hover = recipe.Name + (recipe.Where == CraftingRecipe.Place.Workbench ? " · 작업대" : " · 맨손") + " · 좌클릭: 고르기";
                if (e.type == EventType.MouseDown && e.button == 0)
                {
                    Select(recipe);
                    e.Use();
                }
            }
            GUI.EndScrollView();
            return hover;
        }

        // 가운데: 작업대 위 모델, 재료 동그라미, 만들기 버튼.
        private string DrawBench(Rect area, float s, Event e)
        {
            Fill(area, ListColor);
            float pad = 10 * s, head = 28 * s;
            var titleRect = new Rect(area.x, area.y, area.width, head);
            Fill(titleRect, HeaderColor);
            string hover = null;
            if (_selected == null)
            {
                _preview.Hide();
                _title.normal.textColor = GameUi.Paper;
                GUI.Label(new Rect(titleRect.x + pad, titleRect.y, titleRect.width - pad * 2, head), OnGround ? "땅바닥" : "작업대", _title);
                _center.normal.textColor = Muted;
                GUI.Label(new Rect(area.x, area.y + head, area.width, area.height - head),
                    "왼쪽 목록에서 만들 것을 고르면\n" + (OnGround ? "땅바닥" : "작업대") + " 위에 반투명하게 놓여요.\n오른쪽 가방에서 재료를 넣어 보세요.\n맞는 재료면 그 부분이 채워져요.", _center);
                return Message(area, s) ?? null;
            }
            var recipe = _selected;
            _title.normal.textColor = GameUi.Paper;
            int amount = recipe.OutputAmount * _batch;
            string count = amount > 1 ? " ×" + amount : "";
            GUI.Label(new Rect(titleRect.x + pad, titleRect.y, titleRect.width * .6f, head), recipe.Name + count, _title);
            _small.normal.textColor = Muted;
            GUI.Label(new Rect(titleRect.x, titleRect.y, titleRect.width - pad, head),
                OnGround ? "땅바닥에서 맨손 제작" : recipe.Where == CraftingRecipe.Place.Workbench ? "작업대 제작" : "작업대에서 맨손 제작법", Right(_small));

            // 모델 칸: 작업대 판(아래 띠)을 그리고 그 위에 미리보기.
            float buttonHeight = 40 * s, chipHeight = 62 * s;
            float previewHeight = area.height - head - chipHeight - buttonHeight - pad * 4 - 20 * s;
            _previewRect = new Rect(area.x + pad, area.y + head + pad, area.width - pad * 2, previewHeight);
            float overall = Overall(recipe);
            bool shown = _preview.Show(recipe.Output, recipe.Costs, Mathf.RoundToInt(_previewRect.width), Mathf.RoundToInt(_previewRect.height));
            if (shown)
            {
                _fill.Clear();
                foreach (var cost in recipe.Costs)
                    _fill[cost.Type] = Mathf.Clamp01(Placed(cost.Type) / (float)Mathf.Max(1, Need(recipe, cost.Type) * _batch));
                _preview.SetFill(_fill, overall);
                if (e.type == EventType.Repaint && _preview.Texture != null) GUI.DrawTexture(_previewRect, _preview.Texture, ScaleMode.ScaleToFit, false);
                GameUi.Vignette(_previewRect);
            }
            else
            {
                // 모델이 없는 결과물: 아이콘을 넣은 비율만큼 밝게.
                Fill(_previewRect, WorkbenchModelPreview.Background);
                GameUi.Vignette(_previewRect);
                float size = Mathf.Min(_previewRect.width, _previewRect.height) * .55f;
                ItemIcons.Draw(new Rect(_previewRect.center.x - size * .5f, _previewRect.center.y - size * .5f, size, size), recipe.Output, .3f + .7f * overall);
            }
            // 12-22 피드백: 흙 띠가 무엇인지 알아보기 어려워(진행 바처럼 보임) 땅바닥 배경은 그리지 않는다. 위 머리글에 "땅바닥에서 맨손 제작"이 있다.
            if (!OnGround) Fill(new Rect(_previewRect.x, _previewRect.yMax - 10 * s, _previewRect.width, 10 * s), new Color(.5f, .34f, .2f, .9f));
            // 모델 끌어서 돌려 보기
            if (shown && _previewRect.Contains(e.mousePosition) && !ItemDrag.Pending)
            {
                if (e.type == EventType.MouseDown && e.button == 0) { _rotating = true; e.Use(); }
                hover = "드래그: 돌려 보기  ·  가방 칸을 여기에 끌어 놓으면 재료 넣기";
            }
            if (_rotating && e.type == EventType.MouseDrag) { _preview.Rotate(-e.delta.x * .6f); e.Use(); }
            if (_rotating && e.rawType == EventType.MouseUp) _rotating = false;
            if (shown && !_rotating && e.type == EventType.Repaint) _preview.Rotate(Time.unscaledDeltaTime * 12f);

            // 재료 동그라미: 드는 재료 종류마다 하나. 안 만들어 본 것은 물음표이고, 맞는 재료를 넣으면 그 재료와 넣은 개수가 드러난다.
            // 필요한 개수는 만들어 본 제작법만 알려 주고, 다 넣은 재료만 테두리를 초록으로 바꾼다. 우클릭하면 가방으로 뺀다.
            float chipTop = _previewRect.yMax + pad;
            var row = new Rect(area.x + pad, chipTop, area.width - pad * 2, chipHeight);
            Fill(row, SlotColor);
            bool known = _crafter != null && _crafter.Knows(recipe);
            _kinds.Clear();
            foreach (var cost in recipe.Costs)
                if (!_kinds.Contains(cost.Type)) _kinds.Add(cost.Type);
            float space = 12 * s;
            float disc = Mathf.Min(chipHeight - 8 * s, (row.width - space * (_kinds.Count + 1)) / Mathf.Max(1, _kinds.Count));
            float left = row.center.x - (_kinds.Count * disc + (_kinds.Count - 1) * space) * .5f;
            for (int i = 0; i < _kinds.Count; i++)
            {
                var type = _kinds[i];
                int placed = Placed(type);
                var ring = new Rect(left + i * (disc + space), row.center.y - disc * .5f, disc, disc);
                bool over = ring.Contains(e.mousePosition) && !ItemDrag.Pending;
                Disc(ring, placed <= 0 ? new Color(1, 1, 1, .3f) : placed >= Need(recipe, type) * _batch ? Ready : Accent);
                Disc(Shrink(ring, 3 * s), over ? SlotHover : ListColor);
                int need = Need(recipe, type) * _batch;
                bool hidden = !known && placed <= 0;
                if (hidden)
                {
                    _title.normal.textColor = Muted;
                    GUI.Label(ring, "?", Centered(_title));
                }
                else ItemIcons.Draw(Shrink(ring, disc * .2f), type, placed > 0 ? 1f : .4f);
                _count.normal.textColor = placed >= need ? Ready : Color.white;
                if (known || placed > 0)
                    GUI.Label(new Rect(ring.x, ring.yMax - 19 * s, ring.width, 18 * s), known ? placed + "/" + need : placed.ToString(), _count);
                if (!over) continue;
                hover = hidden ? "아직 모르는 재료  ·  가방 칸을 좌클릭하거나 끌어 놓아 넣어 보기" : ResourceTypeNames.Korean(type) + (known ? " " + need + "개 중 " + placed + "개 넣음" : placed > 0 ? " " + placed + "개 넣음" : "")
                    + (placed > 0 ? "  ·  우클릭: 가방으로 빼기" : "  ·  가방 칸을 좌클릭하거나 끌어 놓아 넣기");
                if (placed > 0 && e.type == EventType.MouseDown && e.button == 1)
                {
                    ReturnType(type);
                    e.Use();
                }
            }

            // 만들기 버튼. 만들어 본 것은 왼쪽에 개수 고르기(- n +)가 붙는다.
            var button = new Rect(area.x + pad, chipTop + chipHeight + pad, area.width - pad * 2, buttonHeight);
            if (known)
            {
                float stepper = buttonHeight * 2 + 56 * s;
                var minus = new Rect(button.x, button.y, buttonHeight, buttonHeight);
                var plus = new Rect(button.x + stepper - buttonHeight, button.y, buttonHeight, buttonHeight);
                if (StepButton(minus, "-", _batch > 1, e, ref hover, "개수 줄이기  ·  남는 재료는 가방으로")) SetBatch(_batch - 1);
                bool more = Affordable(_batch + 1);
                if (StepButton(plus, "+", more, e, ref hover, more ? "개수 늘리기  ·  재료도 배수만큼 넣어야 해요" : "더 만들 재료가 가방에 없어요")) SetBatch(_batch + 1);
                _center.normal.textColor = Color.white;
                GUI.Label(new Rect(minus.xMax, button.y, plus.x - minus.xMax, buttonHeight), _batch.ToString(), _center);
                button.xMin += stepper + pad;
            }
            bool complete = Complete(recipe);
            string reason = null;
            bool can = complete && _crafter != null && _crafter.CanStart(recipe, out reason);
            bool overButton = button.Contains(e.mousePosition) && !ItemDrag.Pending;
            string makeText = complete ? _batch > 1 ? amount + "개 만들기" : "만들기" : "재료가 다 채워지면 만들 수 있어요";
            if (can) GameUi.PrimaryFace(button, makeText, overButton, 15);
            else
            {
                Fill(button, SlotColor);
                _center.normal.textColor = Muted;
                GUI.Label(button, makeText, _center);
            }
            if (overButton)
            {
                hover = can ? "좌클릭: " + recipe.Name + (amount > 1 ? " " + amount + "개" : "") + " 만들어 가방에 넣기" : complete ? reason : "아직 채워지지 않은 부분이 있어요";
                if (can && e.type == EventType.MouseDown && e.button == 0)
                {
                    Make(recipe);
                    UiSound.Click();
                    e.Use();
                }
            }
            return Message(area, s) ?? hover;
        }

        // 올려 둔 재료를 가방에 되돌린 뒤 보통 제작으로 만든다(멀티에서는 방장이 가방 사본으로 판정).
        // 바로 막히면(가방이 가득 참 등) 되돌린 재료를 다시 올려, 가방을 비우고 만들기만 누르면 되게 한다(12-28).
        // 방장이 나중에 거절하면 재료는 가방에 그대로 있고, 다시 넣으면 된다.
        private void Make(CraftingRecipe recipe)
        {
            // 재료를 올린 뒤 가방이 차서 되돌릴 자리가 없으면, 되돌리다 발밑에 쏟지 않고 여기서 멈춘다.
            if (!_store.FitsAll(_placed))
            {
                _crafter.ShowMessage(Crafter.BagFull);
                return;
            }
            var put = new List<KeyValuePair<ResourceType, int>>(_placed);
            ReturnAll();
            if (_crafter.TryCraftNow(recipe, _batch)) return;
            foreach (var pair in put) Add(pair.Key, pair.Value);
        }

        private bool StepButton(Rect rect, string label, bool enabled, Event e, ref string hover, string tip)
        {
            bool over = rect.Contains(e.mousePosition) && !ItemDrag.Pending;
            Fill(rect, enabled && over ? SlotHover : SlotColor);
            _title.normal.textColor = enabled ? Accent : Muted;
            GUI.Label(rect, label, Centered(_title));
            if (over) hover = tip;
            if (!enabled || !over || e.type != EventType.MouseDown || e.button != 0) return false;
            e.Use();
            UiSound.Click();
            return true;
        }

        private string Message(Rect area, float s)
        {
            string message = _crafter != null ? _crafter.Message : null;
            // 가방이 가득 찼다는 것은 재료 안내보다 먼저, 빨갛게 보인다.
            bool full = message == Crafter.BagFull;
            if (!full && Time.unscaledTime < _noticeUntil) message = _notice;
            if (message == null) return null;
            _small.normal.textColor = full ? Short : Accent;
            GUI.Label(new Rect(area.x, area.yMax - 22 * s, area.width, 20 * s), message, Centered(_small));
            return null;
        }

        private float Overall(CraftingRecipe recipe)
        {
            int need = 0, placed = 0;
            foreach (var cost in recipe.Costs)
            {
                need += cost.Amount * _batch;
                placed += Mathf.Min(cost.Amount * _batch, Placed(cost.Type));
            }
            return need > 0 ? placed / (float)need : 1f;
        }

        private bool OnGround => _place == CraftingRecipe.Place.Hand;

        private GUIStyle _right, _centered;

        private GUIStyle Right(GUIStyle source)
        {
            _right.fontSize = source.fontSize;
            _right.normal.textColor = source.normal.textColor;
            return _right;
        }

        private GUIStyle Centered(GUIStyle source)
        {
            _centered.fontSize = source.fontSize;
            _centered.normal.textColor = source.normal.textColor;
            return _centered;
        }

        private void EnsureStyles(Font font, float s)
        {
            if (_title == null)
            {
                _title = new GUIStyle(GUI.skin.label) { font = GameUi.BoldFont, alignment = TextAnchor.MiddleLeft };
                _name = new GUIStyle(_title);
                _small = new GUIStyle(_name) { font = GameUi.Font, clipping = TextClipping.Clip };
                _right = new GUIStyle(_small) { alignment = TextAnchor.MiddleRight };
                _centered = new GUIStyle(_small) { alignment = TextAnchor.MiddleCenter };
                _center = new GUIStyle(_small) { alignment = TextAnchor.MiddleCenter, font = GameUi.BoldFont, wordWrap = true };
                _count = new GUIStyle(_name) { alignment = TextAnchor.MiddleRight };
            }
            _title.fontSize = Mathf.RoundToInt(18 * s);
            _name.fontSize = Mathf.RoundToInt(16 * s);
            _small.fontSize = Mathf.RoundToInt(12 * s);
            _center.fontSize = Mathf.RoundToInt(15 * s);
            _count.fontSize = Mathf.RoundToInt(15 * s);
        }

        private static Rect Shrink(Rect rect, float by) => new Rect(rect.x + by, rect.y + by, rect.width - by * 2, rect.height - by * 2);

        private static void Fill(Rect rect, Color color)
        {
            // 시안 모양(둥근 칸, 머리줄 금색 밑줄)은 Shared GameUi에서 그린다.
            GameUi.WindowFill(rect, color, color == HeaderColor, color == SlotColor || color == SlotHover || color == ListColor);
        }

        private static void Disc(Rect rect, Color color)
        {
            if (_disc == null)
            {
                const int size = 64;
                _disc = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color32[size * size];
                float r = size * .5f;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float d = new Vector2(x + .5f - r, y + .5f - r).magnitude;
                        pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(r - d) * 255));
                    }
                _disc.SetPixels32(pixels);
                _disc.Apply();
            }
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, _disc);
            GUI.color = old;
        }
    }
}
