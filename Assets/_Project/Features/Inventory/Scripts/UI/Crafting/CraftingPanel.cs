using System;
using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 재료 칸 제작 패널: "ㅁ + ㅁ = ㅇ". 가방 창의 제작 탭(맨손 제작법)과 작업대 탭(작업대 제작법)이 하나씩 쓴다.
    /// - 가방 칸 좌클릭(1개, Shift는 가진 만큼 모두)이나 드래그로 ㅁ 칸에 재료를 넣는다. 같은 재료는 같은 칸에 쌓인다.
    ///   재료는 가방에서 빠지지 않고 칸에 "올려 둔" 것일 뿐이다(만들기를 시작할 때 Crafter가 가방에서 뺀다).
    ///   그래서 가방에 있는 것보다 많이 올려 둘 수 없고, 가방에서 줄면 칸도 같이 준다.
    /// - ㅁ 칸을 다 채우면 "+ ㅁ" 칸이 하나 더 생긴다(최대 MaxSlots).
    /// - ㅇ에는 올려 둔 재료로 만들 수 있는 이 장소의 제작법이 모두 뜬다(재료를 더 넣지 않아도). 여러 개면 나란히 보여 주고 클릭한 것을 만든다.
    ///   남는 재료는 칸에 그대로 남는다.
    /// - 아래 제작법 목록을 클릭하면 그 재료로 칸을 채운다(무엇을 넣어야 하는지 모를 때).
    /// 그리기는 가방 창과 같은 IMGUI다. 놓기(드래그 끝) 판정은 InventoryWindow가 하고 Add를 부른다.
    /// </summary>
    internal sealed class CraftingPanel : ICraftPanel
    {
        public const float PreferredWidth = 560;
        /// <summary>이 패널에 필요한 높이(배율 s 기준). 가방 창이 창 크기를 정할 때 쓴다.</summary>
        public static float PreferredHeight(float s) => 470 * s;

        // 재료 종류가 이보다 많은 제작법은 없어서 넉넉히 잡았다.
        private const int MaxSlots = 8;
        // ㅇ에 나란히 보여 줄 결과물 수(넘치면 앞쪽만).
        private const int MaxResults = 8;

        private static readonly Color ListColor = new Color(.09f, .115f, .11f, 1f);
        private static readonly Color HeaderColor = new Color(.11f, .14f, .13f, 1f);
        private static readonly Color SlotColor = GameUi.Slot;
        private static readonly Color SlotHover = GameUi.SlotHover;
        private static readonly Color Accent = GameUi.Gold;
        private static readonly Color Ready = GameUi.Good;
        private static readonly Color Short = new Color(1f, .5f, .42f, 1f);
        private static readonly Color Muted = new Color(1f, 1f, 1f, .45f);
        private static readonly Color Dark = new Color(.12f, .09f, .04f, 1f);

        private struct Entry
        {
            public ResourceType Type;
            public int Count;
        }

        private enum Token { Slot, Plus, Equals, Result }

        private readonly Crafter _crafter;
        private readonly IResourceStore _store;
        private readonly CraftingRecipe.Place _place;
        private readonly List<Entry> _slots = new List<Entry>();
        private readonly List<CraftingRecipe> _results = new List<CraftingRecipe>();
        private readonly List<CraftingRecipe> _book = new List<CraftingRecipe>();
        // 매 OnGUI마다 새로 만들지 않으려고 정렬 순위·비교 함수·배치 목록을 들고 있는다.
        private readonly Dictionary<CraftingRecipe, int> _rank = new Dictionary<CraftingRecipe, int>();
        private Comparison<CraftingRecipe> _byRank;
        private readonly List<Token> _tokens = new List<Token>();
        private readonly List<int> _tokenIndex = new List<int>();
        private readonly List<Rect> _tokenRects = new List<Rect>();
        private readonly System.Text.StringBuilder _text = new System.Text.StringBuilder();
        private Rect _area;
        private Vector2 _scroll;
        private string _notice;
        private float _noticeUntil;
        private GUIStyle _title, _op, _name, _small, _count, _center;

        private static Texture2D _disc;

        public CraftingPanel(Crafter crafter, IResourceStore store, CraftingRecipe.Place place)
        {
            _crafter = crafter;
            _store = store;
            _place = place;
        }

        /// <summary>마지막으로 그린 패널 자리에 p가 있는지(드래그를 패널에 놓았는지 볼 때).</summary>
        public bool Contains(Vector2 p) => _area.width > 0 && _area.Contains(p);

        /// <summary>그리지 않는 탭으로 바뀌었을 때 놓기 판정에서 빠지도록 자리를 지운다.</summary>
        public void Hide() => _area = default;

        private string PlaceName => _place == CraftingRecipe.Place.Workbench ? "작업대" : "맨손";

        /// <summary>
        /// 재료를 amount개 칸에 올린다(가방에 있는 만큼까지). 처리했으면(못 넣어서 안내만 했어도) true.
        /// 이 장소의 제작법에 쓰지 않는 물건이면 안내만 한다.
        /// </summary>
        public bool Add(ResourceType type, int amount)
        {
            if (amount <= 0) return false;
            string name = ResourceTypeNames.Korean(type);
            if (!UsedHere(type))
            {
                Notice(name + "은(는) " + PlaceName + " 제작 재료가 아니에요");
                return true;
            }
            int have = _store != null ? _store.Get(type) : 0;
            int index = IndexOf(type);
            int current = index >= 0 ? _slots[index].Count : 0;
            int add = Mathf.Min(amount, have - current);
            if (add <= 0)
            {
                Notice("가방에 있는 " + name + " " + have + "개를 모두 올렸어요");
                return true;
            }
            if (index < 0)
            {
                if (_slots.Count >= MaxSlots)
                {
                    Notice("재료 칸이 가득 찼어요");
                    return true;
                }
                _slots.Add(new Entry { Type = type, Count = add });
            }
            else _slots[index] = new Entry { Type = type, Count = current + add };
            return true;
        }

        private bool UsedHere(ResourceType type)
        {
            foreach (var recipe in RecipeDatabase.All)
            {
                if (recipe.Where != _place) continue;
                foreach (var cost in recipe.Costs)
                    if (cost.Type == type) return true;
            }
            return false;
        }

        private int IndexOf(ResourceType type)
        {
            for (int i = 0; i < _slots.Count; i++)
                if (_slots[i].Type == type) return i;
            return -1;
        }

        private int Placed(ResourceType type)
        {
            int index = IndexOf(type);
            return index >= 0 ? _slots[index].Count : 0;
        }

        private void RemoveAt(int index, int amount)
        {
            var entry = _slots[index];
            entry.Count -= amount;
            if (entry.Count <= 0) _slots.RemoveAt(index);
            else _slots[index] = entry;
        }

        private void Notice(string text)
        {
            _notice = text;
            _noticeUntil = Time.unscaledTime + 2.5f;
        }

        // 가방에서 줄었으면(버리기·먹기·다른 제작) 올려 둔 개수도 줄인다.
        private void Clamp()
        {
            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                int have = _store != null ? _store.Get(_slots[i].Type) : 0;
                if (_slots[i].Count > have) RemoveAt(i, _slots[i].Count - have);
            }
        }

        // 올려 둔 재료로 만들 수 있는 이 장소의 제작법. 올려 둔 재료를 많이 쓰는 것(재료 종류 → 개수)을 앞에, 같으면 표 순서.
        private void CollectResults()
        {
            _results.Clear();
            _book.Clear();
            _rank.Clear();
            if (_slots.Count == 0)
            {
                foreach (var recipe in RecipeDatabase.All)
                    if (recipe.Where == _place) _book.Add(recipe);
                return;
            }
            int order = 0;
            foreach (var recipe in RecipeDatabase.All)
            {
                if (recipe.Where != _place) continue;
                _book.Add(recipe);
                order++;
                bool covered = true;
                int total = 0;
                foreach (var cost in recipe.Costs)
                {
                    total += cost.Amount;
                    if (Placed(cost.Type) < cost.Amount) covered = false;
                }
                if (!covered) continue;
                _results.Add(recipe);
                _rank[recipe] = -(recipe.Costs.Count * 100000 + total * 100) + order;
            }
            _results.Sort(_byRank ??= (a, b) => _rank[a].CompareTo(_rank[b]));
            if (_results.Count > MaxResults) _results.RemoveRange(MaxResults, _results.Count - MaxResults);
        }

        /// <summary>패널을 그린다. 커서가 올라간 곳의 설명(창 아래 줄에 씀)을 돌려준다.</summary>
        public string Draw(Rect area, float s, Font font)
        {
            EnsureStyles(font, s);
            _area = area;
            var e = Event.current;
            Clamp();
            CollectResults();
            _hoveredResult = null;
            string hover = null;

            // 제목 줄: 맨손/작업대, 오른쪽에 비우기 버튼
            float titleHeight = 30 * s;
            var titleRect = new Rect(area.x, area.y, area.width, titleHeight);
            Fill(titleRect, HeaderColor);
            float headIcon = GameUi.HeaderIcon(titleRect, _place == CraftingRecipe.Place.Workbench ? "Workbench" : "Craft");
            GUI.Label(new Rect(titleRect.x + 10 * s + headIcon, titleRect.y, titleRect.width * .5f, titleRect.height), PlaceName + " 제작", _title);
            _small.normal.textColor = Muted;
            string sub = _place == CraftingRecipe.Place.Workbench ? "작업대 제작법만 만들 수 있어요" : "작업대 제작법은 작업대에서 E";
            if (_slots.Count > 0)
            {
                var clear = new Rect(titleRect.xMax - 76 * s, titleRect.y + 3 * s, 72 * s, titleRect.height - 6 * s);
                bool overClear = clear.Contains(e.mousePosition) && !ItemDrag.Pending;
                Fill(clear, overClear ? SlotHover : SlotColor);
                _center.normal.textColor = Color.white;
                GUI.Label(clear, "비우기", _center);
                if (overClear)
                {
                    hover = "좌클릭: 재료 칸 모두 비우기 (가방에서 빠지지 않아요)";
                    if (e.type == EventType.MouseDown && e.button == 0)
                    {
                        _slots.Clear();
                        e.Use();
                    }
                }
                GUI.Label(new Rect(titleRect.x, titleRect.y, clear.x - titleRect.x - 10 * s, titleRect.height), sub, Right(_small));
            }
            else GUI.Label(new Rect(titleRect.x, titleRect.y, titleRect.width - 10 * s, titleRect.height), sub, Right(_small));

            float y = titleRect.yMax + 8 * s;
            hover = DrawEquation(ref y, area, s, e) ?? hover;
            y += 8 * s;
            hover = DrawDetail(new Rect(area.x, y, area.width, 78 * s), s, e) ?? hover;
            y += 78 * s + 8 * s;
            hover = DrawBook(new Rect(area.x, y, area.width, area.yMax - y), s, e) ?? hover;
            return hover;
        }

        // "ㅁ + ㅁ + ㅁ = ㅇ ㅇ" 를 왼쪽부터 흘려 놓고, 줄이 넘치면 다음 줄로.
        private string DrawEquation(ref float y, Rect area, float s, Event e)
        {
            int shownSlots = Mathf.Min(MaxSlots, Mathf.Max(2, _slots.Count + 1));
            if (_slots.Count >= MaxSlots) shownSlots = _slots.Count;
            _tokens.Clear();
            _tokenIndex.Clear();
            for (int i = 0; i < shownSlots; i++)
            {
                if (i > 0) Push(Token.Plus, 0);
                Push(Token.Slot, i);
            }
            Push(Token.Equals, 0);
            int resultCount = Mathf.Max(1, _results.Count);
            for (int i = 0; i < resultCount; i++) Push(Token.Result, i);

            float pad = 10 * s, cell = 66 * s, op = 26 * s, gap = 6 * s, rowGap = 10 * s;
            float left = area.x + pad, right = area.xMax - pad;
            float cx = left, cy = y + pad;
            _tokenRects.Clear();
            for (int i = 0; i < _tokens.Count; i++)
            {
                float w = _tokens[i] == Token.Plus || _tokens[i] == Token.Equals ? op : cell;
                // "+"·"=" 기호가 줄 끝에 홀로 남지 않게, 기호 뒤 칸까지 들어갈 자리가 없으면 기호부터 다음 줄로.
                float need = w + (_tokens[i] == Token.Plus || _tokens[i] == Token.Equals ? gap + cell : 0);
                if (cx > left && cx + need > right)
                {
                    cx = left;
                    cy += cell + rowGap;
                }
                _tokenRects.Add(new Rect(cx, cy, w, cell));
                cx += w + gap;
            }
            float height = cy + cell + pad - y;
            Fill(new Rect(area.x, y, area.width, height), ListColor);

            string hover = null;
            for (int i = 0; i < _tokens.Count; i++)
            {
                var rect = _tokenRects[i];
                switch (_tokens[i])
                {
                    case Token.Plus:
                        _op.normal.textColor = Muted;
                        GUI.Label(rect, "+", _op);
                        break;
                    case Token.Equals:
                        _op.normal.textColor = Accent;
                        GUI.Label(rect, "=", _op);
                        break;
                    case Token.Slot:
                        hover = DrawSlot(rect, _tokenIndex[i], s, e) ?? hover;
                        break;
                    default:
                        hover = DrawResult(rect, _tokenIndex[i], s, e) ?? hover;
                        break;
                }
            }
            y += height;
            return hover;
        }

        private void Push(Token token, int index)
        {
            _tokens.Add(token);
            _tokenIndex.Add(index);
        }

        private string DrawSlot(Rect rect, int index, float s, Event e)
        {
            bool over = rect.Contains(e.mousePosition);
            bool filled = index < _slots.Count;
            Fill(rect, over && ItemDrag.Active ? Accent * new Color(1, 1, 1, .35f) : over && !ItemDrag.Pending ? SlotHover : SlotColor);
            if (!filled)
            {
                // 빈 칸: 테두리만 밝게 해서 "여기 넣는 칸"임을 보여 준다.
                Outline(rect, Mathf.Max(1, 2 * s), new Color(1, 1, 1, .12f));
                _center.normal.textColor = new Color(1, 1, 1, .25f);
                GUI.Label(rect, "재료", _center);
                return over && !ItemDrag.Pending ? "빈 재료 칸 · 가방 칸을 좌클릭(Shift: 모두)하거나 끌어다 놓으세요" : null;
            }
            var entry = _slots[index];
            ItemIcons.Draw(new Rect(rect.x + 8 * s, rect.y + 6 * s, rect.width - 16 * s, rect.height - 28 * s), entry.Type);
            GUI.Label(new Rect(rect.x, rect.yMax - 22 * s, rect.width - 5 * s, 20 * s), entry.Count.ToString(), _count);
            _small.normal.textColor = new Color(1, 1, 1, .75f);
            GUI.Label(new Rect(rect.x + 5 * s, rect.yMax - 22 * s, rect.width, 20 * s), ResourceTypeNames.Korean(entry.Type), _small);
            if (!over || ItemDrag.Pending) return null;
            if (e.type == EventType.MouseDown && (e.button == 0 || e.button == 1))
            {
                RemoveAt(index, e.button == 0 ? entry.Count : 1);
                e.Use();
            }
            return ResourceTypeNames.Korean(entry.Type) + " " + entry.Count + "개 올려 둠  ·  좌클릭: 빼기  ·  우클릭: 1개 빼기";
        }

        private string DrawResult(Rect rect, int index, float s, Event e)
        {
            var ring = new Rect(rect.x + 2 * s, rect.y + 2 * s, rect.width - 4 * s, rect.height - 4 * s);
            if (index >= _results.Count)
            {
                // 만들 수 있는 것이 없으면 빈 ㅇ.
                Disc(ring, new Color(1, 1, 1, .12f));
                Disc(Shrink(ring, 2 * s), SlotColor);
                _center.normal.textColor = new Color(1, 1, 1, .25f);
                GUI.Label(ring, "?", _center);
                return rect.Contains(e.mousePosition) && !ItemDrag.Pending ? "넣은 재료로 만들 수 있는 것이 여기에 떠요" : null;
            }
            var recipe = _results[index];
            bool making = _crafter != null && _crafter.Current == recipe;
            bool can = _crafter != null && _crafter.CanCraft(recipe, out _);
            bool over = rect.Contains(e.mousePosition) && !ItemDrag.Pending;
            Disc(ring, can || making ? Accent : new Color(1, 1, 1, .25f));
            Disc(Shrink(ring, 3 * s), over && can ? SlotHover : SlotColor);
            float inset = ring.width * .2f;
            DrawIcon(Shrink(ring, inset), recipe, can || making ? 1f : .45f);
            if (recipe.OutputAmount > 1) GUI.Label(new Rect(rect.x, rect.yMax - 20 * s, rect.width - 4 * s, 18 * s), "×" + recipe.OutputAmount, _count);
            if (!over) return null;
            _hoveredResult = recipe;
            if (can && e.type == EventType.MouseDown && e.button == 0)
            {
                Start(recipe);
                e.Use();
            }
            return can ? "좌클릭: " + recipe.Name + " 만들기 (" + recipe.Seconds + "초, 이동 키로 그만두기)" : recipe.Name;
        }

        // 이번 이벤트에서 커서가 올라간 결과물(아래 설명 칸에 보여 줌). Draw를 시작할 때마다 지운다.
        private CraftingRecipe _hoveredResult;

        // 설명 칸: 만드는 중이면 진행 막대(클릭하면 그만두기), 아니면 고른(커서를 올린, 없으면 첫) 결과물의 재료·시간·안 되는 까닭.
        private string DrawDetail(Rect area, float s, Event e)
        {
            Fill(area, ListColor);
            float pad = 10 * s;
            var inner = new Rect(area.x + pad, area.y + 6 * s, area.width - pad * 2, area.height - 12 * s);
            string hover = null;

            if (_crafter != null && _crafter.Current != null)
            {
                var current = _crafter.Current;
                GUI.Label(new Rect(inner.x, inner.y, inner.width, 26 * s), current.Name + " 만드는 중", _name);
                var bar = new Rect(inner.x, inner.y + 30 * s, inner.width, inner.height - 30 * s);
                bool over = bar.Contains(e.mousePosition) && !ItemDrag.Pending;
                Fill(bar, over ? SlotHover : SlotColor);
                Fill(new Rect(bar.x, bar.y, bar.width * _crafter.Progress, bar.height), new Color(Accent.r, Accent.g, Accent.b, .55f));
                _center.normal.textColor = Color.white;
                GUI.Label(bar, Mathf.RoundToInt(_crafter.Progress * 100) + "%  ·  클릭하면 그만두기", _center);
                if (over)
                {
                    hover = "좌클릭: 그만두고 재료 돌려받기 (이동 키로도 그만둘 수 있어요)";
                    if (e.type == EventType.MouseDown && e.button == 0)
                    {
                        _crafter.Cancel();
                        e.Use();
                    }
                }
                return hover;
            }

            var recipe = _hoveredResult != null && _results.Contains(_hoveredResult) ? _hoveredResult : _results.Count > 0 ? _results[0] : null;
            string message = Time.unscaledTime < _noticeUntil ? _notice : _crafter != null ? _crafter.Message : null;
            if (recipe == null)
            {
                _small.normal.textColor = Muted;
                string guide = _slots.Count == 0
                    ? "가방 칸을 좌클릭하거나 끌어다 ㅁ 칸에 재료를 넣으세요"
                    : "이 재료로 " + PlaceName + " 제작으로 만들 수 있는 것이 없어요. 재료를 더 넣어 보세요";
                GUI.Label(new Rect(inner.x, inner.y, inner.width, 26 * s), guide, _small);
                if (message != null)
                {
                    _small.normal.textColor = Accent;
                    GUI.Label(new Rect(inner.x, inner.y + 30 * s, inner.width, 24 * s), message, _small);
                }
                return null;
            }

            string reason = null;
            bool can = _crafter != null && _crafter.CanCraft(recipe, out reason);
            _name.normal.textColor = can ? Color.white : Muted;
            string count = recipe.OutputAmount > 1 ? " ×" + recipe.OutputAmount : "";
            GUI.Label(new Rect(inner.x, inner.y, inner.width, 26 * s), recipe.Name + count + "   " + recipe.Seconds + "초", _name);
            _name.normal.textColor = Color.white;
            _small.normal.textColor = new Color(1, 1, 1, .75f);
            GUI.Label(new Rect(inner.x, inner.y + 26 * s, inner.width, 22 * s), "재료: " + CostText(recipe), _small);
            string bottom = message ?? (can ? (_results.Count > 1 ? "ㅇ을 클릭해 만들기 · 만들 수 있는 것 " + _results.Count + "개" : "ㅇ을 클릭해 만들기") : reason);
            _small.normal.textColor = message != null ? Accent : can ? Ready : Short;
            GUI.Label(new Rect(inner.x, inner.y + 46 * s, inner.width, 22 * s), bottom, _small);
            return null;
        }

        // 이 장소의 제작법 목록. 클릭하면 그 재료로 칸을 채운다(가방에 있는 만큼).
        private string DrawBook(Rect area, float s, Event e)
        {
            if (area.height < 40 * s) return null;
            float head = 24 * s;
            Fill(new Rect(area.x, area.y, area.width, head), HeaderColor);
            _small.normal.textColor = Accent;
            GUI.Label(new Rect(area.x + 10 * s, area.y, area.width - 20 * s, head), PlaceName + " 제작법  ·  클릭하면 재료 칸에 채워요", _small);
            var listArea = new Rect(area.x, area.y + head, area.width, area.height - head);
            Fill(listArea, ListColor);
            float row = 34 * s, gap = 3 * s;
            var view = new Rect(0, 0, listArea.width - 16 * s, Mathf.Max(listArea.height - 8 * s, _book.Count * (row + gap)));
            string hover = null;
            _scroll = GUI.BeginScrollView(new Rect(listArea.x + 4 * s, listArea.y + 4 * s, listArea.width - 6 * s, listArea.height - 8 * s), _scroll, view, false, false);
            for (int i = 0; i < _book.Count; i++)
            {
                var recipe = _book[i];
                var rect = new Rect(0, i * (row + gap), view.width, row);
                bool enough = HasAll(recipe);
                bool over = rect.Contains(e.mousePosition) && !ItemDrag.Pending;
                Fill(rect, over ? SlotHover : SlotColor);
                float icon = row - 8 * s;
                DrawIcon(new Rect(rect.x + 4 * s, rect.y + 4 * s, icon, icon), recipe, enough ? 1f : .4f);
                _name.normal.textColor = enough ? Color.white : Muted;
                GUI.Label(new Rect(rect.x + icon + 12 * s, rect.y, rect.width * .4f, row), recipe.Name, _name);
                _name.normal.textColor = Color.white;
                _small.normal.textColor = enough ? new Color(1, 1, 1, .75f) : Muted;
                GUI.Label(new Rect(rect.x, rect.y, rect.width - 8 * s, row), CostText(recipe), Right(_small));
                if (!over) continue;
                hover = enough ? "좌클릭: " + recipe.Name + " 재료를 칸에 채우기" : "좌클릭: 가진 만큼 칸에 채우기 (재료가 모자라요)";
                if (e.type == EventType.MouseDown && e.button == 0)
                {
                    FillFrom(recipe);
                    e.Use();
                }
            }
            GUI.EndScrollView();
            if (_book.Count == 0) GUI.Label(new Rect(listArea.x + 12 * s, listArea.y + 8 * s, listArea.width - 24 * s, 24 * s), "제작법이 없어요", _small);
            return hover;
        }

        private bool HasAll(CraftingRecipe recipe)
        {
            if (_store == null) return false;
            foreach (var cost in recipe.Costs)
                if (_store.Get(cost.Type) < cost.Amount) return false;
            return true;
        }

        // 칸을 비우고 제작법 재료를 가방에 있는 만큼 올린다.
        private void FillFrom(CraftingRecipe recipe)
        {
            _slots.Clear();
            foreach (var cost in recipe.Costs)
            {
                int have = _store != null ? _store.Get(cost.Type) : 0;
                int amount = Mathf.Min(cost.Amount, have);
                if (amount > 0 && _slots.Count < MaxSlots) _slots.Add(new Entry { Type = cost.Type, Count = amount });
            }
            if (!HasAll(recipe)) Notice(recipe.Name + " 재료가 모자라요");
        }

        private void Start(CraftingRecipe recipe)
        {
            if (_crafter == null || !_crafter.CanCraft(recipe, out _) || !_crafter.TryStart(recipe)) return;
            // 가방에서 빠진 만큼 칸에서도 뺀다(남는 재료는 칸에 그대로).
            foreach (var cost in recipe.Costs)
            {
                int index = IndexOf(cost.Type);
                if (index >= 0) RemoveAt(index, Mathf.Min(cost.Amount, _slots[index].Count));
            }
        }

        // "돌 2 · 나무 1 · 약초 1"
        private string CostText(CraftingRecipe recipe)
        {
            _text.Clear();
            foreach (var cost in recipe.Costs)
            {
                if (_text.Length > 0) _text.Append(" · ");
                _text.Append(ResourceTypeNames.Korean(cost.Type)).Append(' ').Append(cost.Amount);
            }
            return _text.ToString();
        }

        private static void DrawIcon(Rect rect, CraftingRecipe recipe, float brightness)
        {
            // 시설 키트(모닥불·작업대 등)도 이제 아이콘 이미지가 있어서 다른 아이템과 같이 그린다.
            ItemIcons.Draw(rect, recipe.Output, brightness);
        }

        private GUIStyle _right;

        // 오른쪽 정렬 작은 글씨(색은 _small을 따른다).
        private GUIStyle Right(GUIStyle source)
        {
            _right.fontSize = source.fontSize;
            _right.normal.textColor = source.normal.textColor;
            return _right;
        }

        private void EnsureStyles(Font font, float s)
        {
            if (_title == null)
            {
                _title = new GUIStyle(GUI.skin.label) { font = font, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
                _title.normal.textColor = Accent;
                _op = new GUIStyle(_title) { alignment = TextAnchor.MiddleCenter };
                _name = new GUIStyle(_title);
                _name.normal.textColor = Color.white;
                _small = new GUIStyle(_name) { fontStyle = FontStyle.Normal, clipping = TextClipping.Clip };
                _right = new GUIStyle(_small) { alignment = TextAnchor.MiddleRight };
                _count = new GUIStyle(_name) { alignment = TextAnchor.MiddleRight };
                _center = new GUIStyle(_small) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            }
            _title.fontSize = Mathf.RoundToInt(18 * s);
            _op.fontSize = Mathf.RoundToInt(30 * s);
            _name.fontSize = Mathf.RoundToInt(17 * s);
            _small.fontSize = Mathf.RoundToInt(14 * s);
            _count.fontSize = Mathf.RoundToInt(15 * s);
            _center.fontSize = Mathf.RoundToInt(14 * s);
        }

        private static Rect Shrink(Rect rect, float by) => new Rect(rect.x + by, rect.y + by, rect.width - by * 2, rect.height - by * 2);

        private static void Fill(Rect rect, Color color)
        {
            // 시안 모양(둥근 칸, 머리줄 금색 밑줄)은 Shared GameUi에서 그린다.
            GameUi.WindowFill(rect, color, color == HeaderColor, color == SlotColor || color == SlotHover || color == ListColor);
        }

        private static void Outline(Rect rect, float width, Color color)
        {
            Fill(new Rect(rect.x, rect.y, rect.width, width), color);
            Fill(new Rect(rect.x, rect.yMax - width, rect.width, width), color);
            Fill(new Rect(rect.x, rect.y, width, rect.height), color);
            Fill(new Rect(rect.xMax - width, rect.y, width, rect.height), color);
        }

        // 결과물 ㅇ 칸. IMGUI에 원 그리기가 없어서 가장자리를 부드럽게 한 흰 원 텍스처를 한 번 만들어 색만 바꿔 쓴다.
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
