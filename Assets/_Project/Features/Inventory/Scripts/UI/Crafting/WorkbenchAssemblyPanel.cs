using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 조립 패널(12-10 사용자 스케치). 가방 창의 작업대 탭과 제작 탭이 같이 쓴다(오른쪽은 가방 창의 가방 칸).
    /// 12-11 사용자: 손 제작은 땅바닥에서, 작업대 제작은 작업대에서 같은 방식으로 만든다. 작업대에서는 손 제작법도 만들 수 있다.
    /// - 왼쪽: 만들 것 목록(동그라미, 위아래로 굴림). 고르면 가운데에 그 모델이 반투명으로 뜬다.
    /// - 오른쪽 가방 칸을 좌클릭(1개, Shift는 가진 만큼)하거나 가운데로 끌어 놓으면 맞는 부분이 실제 모양으로 찬다
    ///   (돌 → 도끼날, 나무 → 손잡이, 풀잎 → 끈). 2개 이상 드는 재료는 넣은 비율만큼 찬다(2개 중 1개 = 50%).
    /// - 다 넣으면 "만들기"가 켜지고, 누르면 바로 가방에 들어가며 가운데 모델은 없어진다(Crafter.TryCraftNow).
    /// 12-11 사용자: 넣은 재료는 가방에서 바로 빠지고, 만들지 않으면 돌려준다(창 닫기·다른 것 고르기·탭 바꾸기·작업대에서 멀어짐).
    /// 가방이 차 있으면 발밑에 떨어뜨린다. 만들기를 누르면 올려 둔 재료를 가방에 되돌린 뒤 보통 제작(방장 판정 포함)으로 만든다.
    /// </summary>
    internal sealed class WorkbenchAssemblyPanel : ICraftPanel
    {
        public const float PreferredWidth = 600;
        public static float PreferredHeight(float s) => 470 * s;

        private static readonly Color ListColor = new Color(.09f, .115f, .11f, 1f);
        private static readonly Color HeaderColor = new Color(.11f, .14f, .13f, 1f);
        private static readonly Color SlotColor = new Color(.13f, .16f, .15f, 1f);
        private static readonly Color SlotHover = new Color(.22f, .26f, .24f, 1f);
        private static readonly Color Accent = new Color(.93f, .76f, .42f, 1f);
        private static readonly Color Ready = new Color(.55f, .86f, .52f, 1f);
        private static readonly Color Short = new Color(1f, .5f, .42f, 1f);
        private static readonly Color Muted = new Color(1f, 1f, 1f, .45f);

        private readonly Crafter _crafter;
        private readonly IResourceStore _store;
        // Hand = 땅바닥(맨손 제작법만), Workbench = 작업대(모든 제작법).
        private readonly CraftingRecipe.Place _place;
        private readonly WorkbenchModelPreview _preview = new WorkbenchModelPreview();
        private readonly Dictionary<ResourceType, int> _placed = new Dictionary<ResourceType, int>();
        private readonly Dictionary<ResourceType, float> _fill = new Dictionary<ResourceType, float>();
        private readonly List<CraftingRecipe> _book = new List<CraftingRecipe>();
        private CraftingRecipe _selected;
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
            int need = Need(_selected, type);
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

        private static int Need(CraftingRecipe recipe, ResourceType type)
        {
            int need = 0;
            foreach (var cost in recipe.Costs)
                if (cost.Type == type) need += cost.Amount;
            return need;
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
                if (Placed(cost.Type) < Need(recipe, cost.Type)) return false;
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
            _small.normal.textColor = Accent;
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
                bool enough = HasAll(recipe);
                Disc(ring, chosen ? Accent : enough ? new Color(1, 1, 1, .35f) : new Color(1, 1, 1, .15f));
                Disc(Shrink(ring, 3 * s), over ? SlotHover : SlotColor);
                ItemIcons.Draw(Shrink(ring, disc * .2f), recipe.Output, enough || chosen ? 1f : .45f);
                _small.normal.textColor = chosen ? Accent : enough ? Color.white : Muted;
                GUI.Label(new Rect(0, ring.yMax, view.width, label), recipe.Name, Centered(_small));
                if (!over) continue;
                hover = recipe.Name + " · 재료: " + CostText(recipe) + (recipe.Where == CraftingRecipe.Place.Workbench ? " · 작업대" : " · 맨손") + " · 좌클릭: 고르기";
                if (e.type == EventType.MouseDown && e.button == 0)
                {
                    Select(recipe);
                    e.Use();
                }
            }
            GUI.EndScrollView();
            return hover;
        }

        // 가운데: 작업대 위 모델, 재료 칩, 만들기 버튼.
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
                _title.normal.textColor = Accent;
                GUI.Label(new Rect(titleRect.x + pad, titleRect.y, titleRect.width - pad * 2, head), OnGround ? "땅바닥" : "작업대", _title);
                _center.normal.textColor = Muted;
                GUI.Label(new Rect(area.x, area.y + head, area.width, area.height - head),
                    "왼쪽 목록에서 만들 것을 고르면\n" + (OnGround ? "땅바닥" : "작업대") + " 위에 반투명하게 놓여요.\n오른쪽 가방에서 재료를 넣으면\n맞는 부분이 채워져요.", _center);
                return Message(area, s) ?? null;
            }
            var recipe = _selected;
            _title.normal.textColor = Accent;
            string count = recipe.OutputAmount > 1 ? " ×" + recipe.OutputAmount : "";
            GUI.Label(new Rect(titleRect.x + pad, titleRect.y, titleRect.width * .6f, head), recipe.Name + count, _title);
            _small.normal.textColor = Muted;
            GUI.Label(new Rect(titleRect.x, titleRect.y, titleRect.width - pad, head),
                OnGround ? "땅바닥에서 맨손 제작" : recipe.Where == CraftingRecipe.Place.Workbench ? "작업대 제작" : "작업대에서 맨손 제작법", Right(_small));

            // 모델 칸: 작업대 판(아래 띠)을 그리고 그 위에 미리보기.
            float buttonHeight = 40 * s, chipHeight = 54 * s;
            float previewHeight = area.height - head - chipHeight - buttonHeight - pad * 4 - 20 * s;
            _previewRect = new Rect(area.x + pad, area.y + head + pad, area.width - pad * 2, previewHeight);
            float overall = Overall(recipe);
            bool shown = _preview.Show(recipe.Output, recipe.Costs, Mathf.RoundToInt(_previewRect.width), Mathf.RoundToInt(_previewRect.height));
            if (shown)
            {
                _fill.Clear();
                foreach (var cost in recipe.Costs)
                    _fill[cost.Type] = Mathf.Clamp01(Placed(cost.Type) / (float)Mathf.Max(1, Need(recipe, cost.Type)));
                _preview.SetFill(_fill, overall);
                if (e.type == EventType.Repaint && _preview.Texture != null) GUI.DrawTexture(_previewRect, _preview.Texture, ScaleMode.ScaleToFit, false);
            }
            else
            {
                // 모델이 없는 결과물: 아이콘을 넣은 비율만큼 밝게.
                Fill(_previewRect, new Color(.07f, .09f, .09f, 1));
                float size = Mathf.Min(_previewRect.width, _previewRect.height) * .55f;
                ItemIcons.Draw(new Rect(_previewRect.center.x - size * .5f, _previewRect.center.y - size * .5f, size, size), recipe.Output, .3f + .7f * overall);
            }
            if (OnGround) DrawGround(_previewRect, s);
            else Fill(new Rect(_previewRect.x, _previewRect.yMax - 10 * s, _previewRect.width, 10 * s), new Color(.5f, .34f, .2f, .9f));
            // 모델 끌어서 돌려 보기
            if (shown && _previewRect.Contains(e.mousePosition) && !ItemDrag.Pending)
            {
                if (e.type == EventType.MouseDown && e.button == 0) { _rotating = true; e.Use(); }
                hover = "드래그: 돌려 보기  ·  가방 칸을 여기에 끌어 놓으면 재료 넣기";
            }
            if (_rotating && e.type == EventType.MouseDrag) { _preview.Rotate(-e.delta.x * .6f); e.Use(); }
            if (_rotating && e.rawType == EventType.MouseUp) _rotating = false;
            if (shown && !_rotating && e.type == EventType.Repaint) _preview.Rotate(Time.unscaledDeltaTime * 12f);

            // 재료 칩: 아이콘, 넣은 수 / 필요 수, 막대. 좌클릭 1개 빼기, 우클릭 모두 빼기.
            float chipTop = _previewRect.yMax + pad;
            int n = recipe.Costs.Count;
            float chipGap = 6 * s, chipWidth = (area.width - pad * 2 - chipGap * (n - 1)) / Mathf.Max(1, n);
            for (int i = 0; i < n; i++)
            {
                var cost = recipe.Costs[i];
                var chip = new Rect(area.x + pad + i * (chipWidth + chipGap), chipTop, chipWidth, chipHeight);
                bool over = chip.Contains(e.mousePosition) && !ItemDrag.Pending;
                int placed = Placed(cost.Type), need = Need(recipe, cost.Type);
                Fill(chip, over ? SlotHover : SlotColor);
                float icon = chipHeight - 12 * s;
                ItemIcons.Draw(new Rect(chip.x + 6 * s, chip.y + 4 * s, icon, icon), cost.Type, placed > 0 ? 1f : .4f);
                _name.normal.textColor = placed >= need ? Ready : Color.white;
                GUI.Label(new Rect(chip.x + icon + 10 * s, chip.y + 2 * s, chip.width - icon - 14 * s, 24 * s), placed + " / " + need, _name);
                _small.normal.textColor = Muted;
                GUI.Label(new Rect(chip.x + icon + 10 * s, chip.y + 22 * s, chip.width - icon - 14 * s, 20 * s), ResourceTypeNames.Korean(cost.Type) + " · " + PartName(cost.Type), _small);
                var bar = new Rect(chip.x, chip.yMax - 5 * s, chip.width, 5 * s);
                Fill(bar, new Color(0, 0, 0, .45f));
                Fill(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(placed / (float)Mathf.Max(1, need)), bar.height), placed >= need ? Ready : Accent);
                if (!over) continue;
                hover = ResourceTypeNames.Korean(cost.Type) + " " + placed + "/" + need + " 넣음 (가방에 " + (_store != null ? _store.Get(cost.Type) : 0) + " 더)  ·  좌클릭: 1개 넣기  ·  우클릭: 가방으로 빼기";
                if (e.type == EventType.MouseDown && (e.button == 0 || e.button == 1))
                {
                    if (e.button == 0) Add(cost.Type, 1);
                    else ReturnType(cost.Type);
                    e.Use();
                }
            }

            // 만들기 버튼
            var button = new Rect(area.x + pad, chipTop + chipHeight + pad, area.width - pad * 2, buttonHeight);
            bool complete = Complete(recipe);
            string reason = null;
            bool can = complete && _crafter != null && _crafter.CanStart(recipe, out reason);
            bool overButton = button.Contains(e.mousePosition) && !ItemDrag.Pending;
            Fill(button, can ? (overButton ? new Color(.62f, .5f, .26f) : new Color(.5f, .4f, .2f)) : SlotColor);
            _center.normal.textColor = can ? Color.white : Muted;
            GUI.Label(button, complete ? "만들기" : "재료를 다 넣으면 만들 수 있어요  (" + Mathf.RoundToInt(overall * 100) + "%)", _center);
            if (overButton)
            {
                hover = can ? "좌클릭: " + recipe.Name + " 만들어 가방에 넣기" : complete ? reason : "부족한 재료: " + Missing(recipe);
                if (can && e.type == EventType.MouseDown && e.button == 0)
                {
                    // 올려 둔 재료를 가방에 되돌린 뒤 보통 제작으로 만든다(멀티에서는 방장이 가방 사본으로 판정).
                    // 거절되면 재료는 가방에 그대로 있고, 다시 넣으면 된다.
                    ReturnAll();
                    _crafter.TryCraftNow(recipe);
                    e.Use();
                }
            }
            return Message(area, s) ?? hover;
        }

        private string Message(Rect area, float s)
        {
            string message = Time.unscaledTime < _noticeUntil ? _notice : _crafter != null ? _crafter.Message : null;
            if (message == null) return null;
            _small.normal.textColor = Accent;
            GUI.Label(new Rect(area.x, area.yMax - 22 * s, area.width, 20 * s), message, Centered(_small));
            return null;
        }

        private float Overall(CraftingRecipe recipe)
        {
            int need = 0, placed = 0;
            foreach (var cost in recipe.Costs)
            {
                need += cost.Amount;
                placed += Mathf.Min(cost.Amount, Placed(cost.Type));
            }
            return need > 0 ? placed / (float)need : 1f;
        }

        private string Missing(CraftingRecipe recipe)
        {
            var text = new System.Text.StringBuilder();
            foreach (var cost in recipe.Costs)
            {
                int left = Need(recipe, cost.Type) - Placed(cost.Type);
                if (left <= 0) continue;
                if (text.Length > 0) text.Append(", ");
                text.Append(ResourceTypeNames.Korean(cost.Type)).Append(' ').Append(left);
            }
            return text.ToString();
        }

        // 재료가 채우는 부분 이름(사용자 예: 돌 → 도끼날, 나무 → 손잡이, 끈 → 끈 부분).
        private static string PartName(ResourceType type) => type switch
        {
            ResourceType.Stone => "날·머리",
            ResourceType.Wood => "손잡이·몸통",
            ResourceType.Herb => "끈",
            ResourceType.Cloth => "천",
            ResourceType.Hide => "가죽",
            ResourceType.Feather => "깃",
            _ => "재료",
        };

        // 가방 + 이미 올려 둔 것으로 만들 수 있는지(목록 밝기).
        private bool HasAll(CraftingRecipe recipe)
        {
            if (_store == null) return false;
            foreach (var cost in recipe.Costs)
                if (_store.Get(cost.Type) + (recipe == _selected ? Placed(cost.Type) : 0) < cost.Amount) return false;
            return true;
        }

        private bool OnGround => _place == CraftingRecipe.Place.Hand;

        // 땅바닥 배경: 흙 띠와 풀·돌 몇 점(모델 밑에 깔림).
        private static void DrawGround(Rect rect, float s)
        {
            float h = 26 * s;
            var soil = new Rect(rect.x, rect.yMax - h, rect.width, h);
            Fill(soil, new Color(.33f, .26f, .17f, .95f));
            Fill(new Rect(soil.x, soil.y, soil.width, 3 * s), new Color(.42f, .36f, .2f, 1f));
            for (int i = 0; i < 9; i++)
            {
                float x = rect.x + rect.width * ((i * 37 % 100) / 100f);
                bool stone = i % 3 == 0;
                var dot = stone
                    ? new Rect(x, soil.y + 8 * s + (i % 2) * 6 * s, 9 * s, 6 * s)
                    : new Rect(x, soil.y - 6 * s, 3 * s, 9 * s);
                Fill(dot, stone ? new Color(.5f, .48f, .44f, 1f) : new Color(.38f, .5f, .25f, 1f));
            }
        }

        private static string CostText(CraftingRecipe recipe)
        {
            var text = new System.Text.StringBuilder();
            foreach (var cost in recipe.Costs)
            {
                if (text.Length > 0) text.Append(" · ");
                text.Append(ResourceTypeNames.Korean(cost.Type)).Append(' ').Append(cost.Amount);
            }
            return text.ToString();
        }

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
                _title = new GUIStyle(GUI.skin.label) { font = font, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
                _name = new GUIStyle(_title);
                _small = new GUIStyle(_name) { fontStyle = FontStyle.Normal, clipping = TextClipping.Clip };
                _right = new GUIStyle(_small) { alignment = TextAnchor.MiddleRight };
                _centered = new GUIStyle(_small) { alignment = TextAnchor.MiddleCenter };
                _center = new GUIStyle(_small) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = true };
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
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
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
