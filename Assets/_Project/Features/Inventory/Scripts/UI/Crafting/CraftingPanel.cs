using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 가방 창의 "제작" 탭(C). 왼쪽은 분류 탭과 제작법 목록, 오른쪽은 고른 제작법의 큰 아이콘·필요 재료(보유/필요)·시간·만들기 버튼.
    /// 재료 칸에 커서를 올리면 뜨는 빠른 제작 메뉴(InventoryWindow)는 그대로 두고, 무엇을 만들 수 있는지 한눈에 보려고 따로 만들었다.
    ///
    /// 그리기는 가방 창과 같은 IMGUI다. 가방 창이 IMGUI라 그 안에 같은 방식으로 붙였다(나중에 가방 창이 uGUI로 바뀌면 같이 옮긴다).
    /// 만들지 못하는 제작법도 흐리게 보여 주고 까닭(재료 부족, 작업대 필요)을 적는다.
    /// </summary>
    internal sealed class CraftingPanel
    {
        private enum Category { All, Tool, Weapon, Survival, Facility }

        private static readonly (Category Kind, string Name)[] Tabs =
        {
            (Category.All, "전체"), (Category.Tool, "도구"), (Category.Weapon, "무기"), (Category.Survival, "생존"), (Category.Facility, "시설"),
        };

        private static readonly Color ListColor = new Color(.09f, .115f, .11f, 1f);
        private static readonly Color RowColor = new Color(.13f, .16f, .15f, 1f);
        private static readonly Color RowHover = new Color(.2f, .24f, .22f, 1f);
        private static readonly Color RowSelected = new Color(.27f, .24f, .17f, 1f);
        private static readonly Color TabColor = new Color(.11f, .14f, .13f, 1f);
        private static readonly Color Accent = new Color(.93f, .76f, .42f, 1f);
        private static readonly Color Ready = new Color(.55f, .86f, .52f, 1f);
        private static readonly Color Short = new Color(1f, .5f, .42f, 1f);
        private static readonly Color Muted = new Color(1f, 1f, 1f, .45f);

        private readonly Crafter _crafter;
        private readonly IResourceStore _store;
        private readonly FacilityPlacement _placement;
        private readonly Action _closeWindow;
        private readonly List<CraftingRecipe> _shown = new List<CraftingRecipe>();
        // 매 OnGUI마다 새로 만들지 않으려고 정렬 순서와 비교 함수를 들고 있는다.
        private readonly Dictionary<CraftingRecipe, int> _order = new Dictionary<CraftingRecipe, int>();
        private Comparison<CraftingRecipe> _byOrder;
        private Category _category;
        private CraftingRecipe _selected;
        private Vector2 _scroll;
        private GUIStyle _tab, _row, _rowSmall, _big, _text, _small, _amount, _button;

        public CraftingPanel(Crafter crafter, IResourceStore store, FacilityPlacement placement, Action closeWindow)
        {
            _crafter = crafter;
            _store = store;
            _placement = placement;
            _closeWindow = closeWindow;
        }

        /// <summary>이 패널에 필요한 높이(배율 s 기준). 가방 창이 창 크기를 정할 때 쓴다.</summary>
        public static float PreferredHeight(float s) => 470 * s;

        public const float PreferredWidth = 560;

        // 결과물로 분류한다. 제작법 데이터(CraftingRecipe)는 기획 수치표가 나오면 바뀌므로 분류를 거기에 넣지 않았다.
        private static Category CategoryOf(CraftingRecipe recipe)
        {
            if (recipe.PlacesWorkbench) return Category.Facility;
            switch (recipe.Output)
            {
                case ResourceType.StoneAxe:
                case ResourceType.StonePickaxe:
                case ResourceType.StoneHammer:
                    return Category.Tool;
                case ResourceType.Bow:
                case ResourceType.Arrow:
                case ResourceType.Sword:
                case ResourceType.Shield:
                    return Category.Weapon;
                case ResourceType.CampfireKit:
                case ResourceType.DistillKit:
                    return Category.Facility;
                default:
                    return Category.Survival;
            }
        }

        /// <summary>패널을 그린다. 커서가 올라간 곳의 설명(창 아래 줄에 씀)을 돌려준다.</summary>
        public string Draw(Rect area, float s, Font font)
        {
            EnsureStyles(font, s);
            string hover = null;
            var e = Event.current;

            // 분류 탭
            float tabHeight = 34 * s, tabGap = 4 * s;
            float tabWidth = (area.width - tabGap * (Tabs.Length - 1)) / Tabs.Length;
            for (int i = 0; i < Tabs.Length; i++)
            {
                var rect = new Rect(area.x + i * (tabWidth + tabGap), area.y, tabWidth, tabHeight);
                bool on = _category == Tabs[i].Kind;
                bool over = rect.Contains(e.mousePosition);
                Fill(rect, on ? Accent : over ? RowHover : TabColor);
                _tab.normal.textColor = on ? new Color(.12f, .09f, .04f, 1f) : Color.white;
                GUI.Label(rect, Tabs[i].Name + " " + CountReady(Tabs[i].Kind), _tab);
                if (over && e.type == EventType.MouseDown && e.button == 0)
                {
                    _category = Tabs[i].Kind;
                    _scroll = Vector2.zero;
                    e.Use();
                }
            }

            // 작업대 안내
            bool nearBench = _crafter != null && _crafter.NearWorkbench;
            float infoY = area.y + tabHeight + 6 * s;
            _small.normal.textColor = nearBench ? Ready : Muted;
            GUI.Label(new Rect(area.x + 4 * s, infoY, area.width, 20 * s), nearBench ? "● 작업대 가까이 — 작업대 제작법도 만들 수 있어요" : "○ 작업대 제작법은 작업대 가까이에서 만들 수 있어요", _small);

            float bodyY = infoY + 26 * s;
            var body = new Rect(area.x, bodyY, area.width, area.yMax - bodyY);
            float listWidth = Mathf.Round(body.width * .46f);
            var list = new Rect(body.x, body.y, listWidth, body.height);
            var detail = new Rect(list.xMax + 10 * s, body.y, body.width - listWidth - 10 * s, body.height);

            CollectShown();
            if (_selected == null || !_shown.Contains(_selected)) _selected = _shown.Count > 0 ? _shown[0] : null;
            hover = DrawList(list, s, e) ?? hover;
            hover = DrawDetail(detail, s, e) ?? hover;
            return hover;
        }

        private void CollectShown()
        {
            _shown.Clear();
            // 지금 만들 수 있는 것을 위로. 같으면 원래 순서(맨손 → 작업대).
            foreach (var recipe in CraftingRecipe.All)
                if (_category == Category.All || CategoryOf(recipe) == _category) _shown.Add(recipe);
            _order.Clear();
            for (int i = 0; i < _shown.Count; i++) _order[_shown[i]] = (CanMake(_shown[i]) ? 0 : 1000) + i;
            _shown.Sort(_byOrder ??= (a, b) => _order[a].CompareTo(_order[b]));
        }

        private int CountReady(Category category)
        {
            int count = 0;
            foreach (var recipe in CraftingRecipe.All)
                if ((category == Category.All || CategoryOf(recipe) == category) && CanMake(recipe)) count++;
            return count;
        }

        private bool CanMake(CraftingRecipe recipe) => _crafter != null && _crafter.CanCraft(recipe, out _);

        private string DrawList(Rect area, float s, Event e)
        {
            Fill(area, ListColor);
            float rowHeight = 50 * s, gap = 4 * s;
            float contentHeight = Mathf.Max(area.height - 8 * s, _shown.Count * (rowHeight + gap));
            var view = new Rect(0, 0, area.width - 16 * s, contentHeight);
            string hover = null;
            _scroll = GUI.BeginScrollView(new Rect(area.x + 4 * s, area.y + 4 * s, area.width - 6 * s, area.height - 8 * s), _scroll, view, false, false);
            for (int i = 0; i < _shown.Count; i++)
            {
                var recipe = _shown[i];
                var rect = new Rect(0, i * (rowHeight + gap), view.width, rowHeight);
                bool can = CanMake(recipe);
                bool making = _crafter != null && _crafter.Current == recipe;
                bool over = rect.Contains(e.mousePosition);
                Fill(rect, recipe == _selected ? RowSelected : over ? RowHover : RowColor);
                if (making) Fill(new Rect(rect.x, rect.y, rect.width * _crafter.Progress, rect.height), new Color(Accent.r, Accent.g, Accent.b, .3f));
                float icon = rowHeight - 12 * s;
                DrawIcon(new Rect(rect.x + 6 * s, rect.y + 6 * s, icon, icon), recipe, can || making ? 1f : .4f);
                _row.normal.textColor = can || making ? Color.white : Muted;
                GUI.Label(new Rect(rect.x + icon + 14 * s, rect.y + 4 * s, rect.width - icon - 40 * s, 24 * s), recipe.Name, _row);
                _rowSmall.normal.textColor = Muted;
                GUI.Label(new Rect(rect.x + icon + 14 * s, rect.y + 25 * s, rect.width - icon - 40 * s, 20 * s),
                    (recipe.Where == CraftingRecipe.Place.Workbench ? "작업대" : "맨손") + " · " + recipe.Seconds + "초", _rowSmall);
                // 만들 수 있으면 오른쪽에 초록 점.
                if (can) Fill(new Rect(rect.xMax - 18 * s, rect.center.y - 5 * s, 10 * s, 10 * s), Ready);
                if (over)
                {
                    hover = "좌클릭: 자세히 보기  ·  더블클릭: 바로 만들기";
                    if (e.type == EventType.MouseDown && e.button == 0)
                    {
                        _selected = recipe;
                        if (e.clickCount >= 2) Start(recipe);
                        e.Use();
                    }
                }
            }
            GUI.EndScrollView();
            if (_shown.Count == 0) GUI.Label(new Rect(area.x + 12 * s, area.y + 12 * s, area.width - 24 * s, 24 * s), "이 분류에는 아직 제작법이 없어요", _small);
            return hover;
        }

        private string DrawDetail(Rect area, float s, Event e)
        {
            Fill(area, ListColor);
            var recipe = _selected;
            if (recipe == null) return null;
            float pad = 12 * s;
            float x = area.x + pad, y = area.y + pad, width = area.width - pad * 2;

            // 큰 아이콘과 이름
            float iconSize = 84 * s;
            Fill(new Rect(x, y, iconSize, iconSize), RowColor);
            DrawIcon(new Rect(x + 8 * s, y + 8 * s, iconSize - 16 * s, iconSize - 16 * s), recipe, 1f);
            GUI.Label(new Rect(x + iconSize + 12 * s, y + 4 * s, width - iconSize - 12 * s, 34 * s), recipe.Name, _big);
            _text.normal.textColor = Muted;
            string where = recipe.Where == CraftingRecipe.Place.Workbench ? "작업대 제작" : "맨손 제작 (어디서나)";
            string output = recipe.PlacesWorkbench ? "만들면 고른 자리에 놓여요" : recipe.OutputAmount > 1 ? "만들면 " + recipe.OutputAmount + "개" : "";
            GUI.Label(new Rect(x + iconSize + 12 * s, y + 40 * s, width - iconSize - 12 * s, 22 * s), where + " · " + recipe.Seconds + "초", _text);
            if (output.Length > 0) GUI.Label(new Rect(x + iconSize + 12 * s, y + 60 * s, width - iconSize - 12 * s, 22 * s), output, _text);
            y += iconSize + 14 * s;

            // 필요 재료: 보유/필요. 모자라면 빨간색.
            _small.normal.textColor = Accent;
            GUI.Label(new Rect(x, y, width, 22 * s), "필요 재료", _small);
            y += 26 * s;
            float line = 36 * s;
            foreach (var cost in recipe.Costs)
            {
                int have = _store != null ? _store.Get(cost.Type) : 0;
                bool enough = have >= cost.Amount;
                var rect = new Rect(x, y, width, line - 4 * s);
                Fill(rect, RowColor);
                float icon = rect.height - 8 * s;
                ItemIcons.Draw(new Rect(rect.x + 4 * s, rect.y + 4 * s, icon, icon), cost.Type);
                _text.normal.textColor = Color.white;
                GUI.Label(new Rect(rect.x + icon + 12 * s, rect.y, rect.width * .6f, rect.height), ResourceTypeNames.Korean(cost.Type), _text);
                _amount.normal.textColor = enough ? Ready : Short;
                GUI.Label(new Rect(rect.x, rect.y, rect.width - 10 * s, rect.height), have + " / " + cost.Amount, _amount);
                y += line;
            }

            // 상태와 버튼
            float buttonHeight = 48 * s;
            var button = new Rect(x, area.yMax - pad - buttonHeight, width, buttonHeight);
            bool making = _crafter != null && _crafter.Current == recipe;
            string reason = null;
            bool can = _crafter != null && _crafter.CanCraft(recipe, out reason);
            if (!making && !can && !string.IsNullOrEmpty(reason))
            {
                _small.normal.textColor = Short;
                GUI.Label(new Rect(x, button.y - 28 * s, width, 22 * s), reason, _small);
            }
            else if (!making && _crafter != null && _crafter.Message != null)
            {
                _small.normal.textColor = Ready;
                GUI.Label(new Rect(x, button.y - 28 * s, width, 22 * s), _crafter.Message, _small);
            }

            string hover = null;
            bool over = button.Contains(e.mousePosition);
            if (making)
            {
                Fill(button, RowColor);
                Fill(new Rect(button.x, button.y, button.width * _crafter.Progress, button.height), new Color(Accent.r, Accent.g, Accent.b, .55f));
                _button.normal.textColor = Color.white;
                GUI.Label(button, "만드는 중 " + Mathf.RoundToInt(_crafter.Progress * 100) + "%  ·  클릭하면 그만두기", _button);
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

            Fill(button, can ? (over ? Color.Lerp(Accent, Color.white, .15f) : Accent) : RowColor);
            _button.normal.textColor = can ? new Color(.12f, .09f, .04f, 1f) : Muted;
            GUI.Label(button, recipe.PlacesWorkbench ? "놓을 자리 고르기" : "만들기", _button);
            if (over)
            {
                hover = can ? (recipe.PlacesWorkbench ? "좌클릭: 창을 닫고 " + recipe.Name + " 놓을 자리 고르기" : "좌클릭: " + recipe.Name + " 만들기 (이동 키로 그만두기)") : reason;
                if (can && e.type == EventType.MouseDown && e.button == 0)
                {
                    Start(recipe);
                    e.Use();
                }
            }
            return hover;
        }

        private void Start(CraftingRecipe recipe)
        {
            if (_crafter == null || !_crafter.CanCraft(recipe, out _)) return;
            if (!recipe.PlacesWorkbench) _crafter.TryStart(recipe);
            else if (_placement != null && _placement.BeginRecipe(recipe)) _closeWindow?.Invoke();
        }

        private static void DrawIcon(Rect rect, CraftingRecipe recipe, float brightness)
        {
            if (recipe.PlacesWorkbench) Fill(rect, new Color(.5f * brightness, .34f * brightness, .2f * brightness));
            else ItemIcons.Draw(rect, recipe.Output, brightness);
        }

        private void EnsureStyles(Font font, float s)
        {
            if (_tab == null)
            {
                _tab = new GUIStyle(GUI.skin.label) { font = font, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                _row = new GUIStyle(GUI.skin.label) { font = font, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
                _rowSmall = new GUIStyle(_row) { fontStyle = FontStyle.Normal };
                _big = new GUIStyle(_row);
                _big.normal.textColor = Color.white;
                _text = new GUIStyle(_rowSmall);
                _small = new GUIStyle(_rowSmall);
                _amount = new GUIStyle(_row) { alignment = TextAnchor.MiddleRight };
                _button = new GUIStyle(_row) { alignment = TextAnchor.MiddleCenter };
            }
            _tab.fontSize = Mathf.RoundToInt(15 * s);
            _row.fontSize = Mathf.RoundToInt(17 * s);
            _rowSmall.fontSize = Mathf.RoundToInt(13 * s);
            _big.fontSize = Mathf.RoundToInt(24 * s);
            _text.fontSize = Mathf.RoundToInt(16 * s);
            _small.fontSize = Mathf.RoundToInt(14 * s);
            _amount.fontSize = Mathf.RoundToInt(17 * s);
            _button.fontSize = Mathf.RoundToInt(19 * s);
        }

        private static void Fill(Rect rect, Color color)
        {
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
