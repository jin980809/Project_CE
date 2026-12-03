using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// Tab(또는 I)으로 여닫는 가방 창. 왼쪽은 가방 칸(PlayerInventory), 오른쪽은 장면의 다른 IInventorySection(식량·사냥감 등).
    /// 재료 칸에 커서를 올리면 그 재료로 만들 수 있는 것(맨손 제작, 작업대 가까이면 작업대 제작도)이 옆에 뜨고, 좌클릭하면 만들기 시작합니다.
    /// 칸에 커서를 올리면 이름과 개수, 우클릭하면 그 칸을 통째로 앞쪽 바닥에 버립니다.
    /// 창이 열려 있는 동안 커서가 보이고(PlayerFocus.CursorNeeded), 걸어 다닐 수는 있습니다.
    /// </summary>
    public class InventoryWindow : MonoBehaviour
    {
        [SerializeField] private Font _font;
        // 오른쪽 목록을 다시 모으는 간격(초). 매 프레임 문자열을 만들지 않으려고 둡니다.
        [SerializeField, Min(.05f)] private float _refreshSeconds = .2f;
        private const int Columns = 5;
        private static readonly Color PanelColor = new Color(.055f, .075f, .075f, .92f);
        private static readonly Color HeaderColor = new Color(.11f, .14f, .13f, 1);
        private static readonly Color SlotColor = new Color(.13f, .16f, .15f, 1);
        private static readonly Color SlotHover = new Color(.22f, .26f, .24f, 1);
        private static readonly Color Accent = new Color(.93f, .76f, .42f, 1);
        private static readonly Color Muted = new Color(1, 1, 1, .45f);

        private sealed class Section
        {
            public IInventorySection Source;
            public string Title;
            public readonly List<InventoryLine> Lines = new List<InventoryLine>();
        }

        private readonly List<Section> _sections = new List<Section>();
        private PlayerInventory _inventory;
        private ResourceGatherer _gatherer;
        private Crafter _crafter;
        private Quickbar _quickbar;
        private FacilityPlacement _placement;
        private readonly System.Text.StringBuilder _text = new System.Text.StringBuilder();
        private GUIStyle _big, _title, _name, _value, _muted, _footer, _count, _slotName;
        private float _nextRefresh;
        // 재료 칸 위에 뜨는 제작 메뉴: 그 칸 번호(없으면 -1), 재료, 칸·메뉴 자리, 보여 줄 제작법.
        private int _menuSlot = -1;
        private ResourceType _menuType;
        private Rect _menuSlotRect, _menuRect;
        private bool _menuNeedsBench;
        private readonly List<CraftingRecipe> _menuRecipes = new List<CraftingRecipe>();
        // 제작법 말고 그 물건으로 바로 하는 일(먹기·장작 넣기·모닥불 피우기).
        private enum ItemAction { Eat, Feed, Light }
        private readonly List<ItemAction> _menuActions = new List<ItemAction>();
        private IEater _eater;
        // 모닥불에 장작을 넣을 수 있는 거리(m).
        private const float FeedReach = 2.5f;

        public bool IsOpen { get; private set; }

        private float Scale => Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);

        private void Awake()
        {
            _inventory = GetComponent<PlayerInventory>();
            _gatherer = GetComponent<ResourceGatherer>();
            // 예전에 만든 씬에는 Crafter가 없으므로 여기서 붙인다.
            _crafter = GetComponent<Crafter>();
            if (_crafter == null) _crafter = gameObject.AddComponent<Crafter>();
            _quickbar = GetComponent<Quickbar>();
            if (_quickbar == null) _quickbar = gameObject.AddComponent<Quickbar>();
            _eater = GetComponent<IEater>();
            _placement = GetComponent<FacilityPlacement>();
            if (_placement == null) _placement = gameObject.AddComponent<FacilityPlacement>();
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && (keyboard.tabKey.wasPressedThisFrame || keyboard.iKey.wasPressedThisFrame))
                SetOpen(!IsOpen);
            if (keyboard != null && IsOpen && keyboard.escapeKey.wasPressedThisFrame) SetOpen(false);
            if (IsOpen && Time.unscaledTime >= _nextRefresh) Refresh();
        }

        private void SetOpen(bool open)
        {
            IsOpen = open;
            PlayerFocus.CursorNeeded = open;
            _menuSlot = -1;
            if (!open) return;
            FindSections();
            Refresh();
        }

        private void OnDisable()
        {
            if (IsOpen) SetOpen(false);
        }

        // 여는 순간 한 번만 찾습니다(사냥 쪽은 Start 뒤에 생기므로 Awake에서 찾으면 놓칠 수 있습니다).
        private void FindSections()
        {
            _sections.Clear();
            foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                if (behaviour is IInventorySection source && behaviour.isActiveAndEnabled)
                    _sections.Add(new Section { Source = source });
            _sections.Sort((a, b) => a.Source.Order.CompareTo(b.Source.Order));
        }

        private void Refresh()
        {
            _nextRefresh = Time.unscaledTime + _refreshSeconds;
            foreach (var section in _sections)
            {
                section.Lines.Clear();
                section.Title = section.Source.Title;
                section.Source.Fill(section.Lines);
            }
        }

        private void OnGUI()
        {
            if (!IsOpen) return;
            if (_title == null) MakeStyles();
            float s = Scale;
            _title.fontSize = Mathf.RoundToInt(18 * s);
            _name.fontSize = _value.fontSize = _muted.fontSize = Mathf.RoundToInt(16 * s);
            _footer.fontSize = Mathf.RoundToInt(13 * s);
            _big.fontSize = Mathf.RoundToInt(22 * s);
            _count.fontSize = Mathf.RoundToInt(15 * s);
            _slotName.fontSize = Mathf.RoundToInt(12 * s);

            int slotCount = _inventory != null ? _inventory.SlotCount : 0;
            int rows = Mathf.Max(1, Mathf.CeilToInt(slotCount / (float)Columns));
            float pad = 16 * s, cell = 62 * s, gap = 6 * s, row = 26 * s, header = 34 * s;
            float bagWidth = Columns * cell + (Columns - 1) * gap, sideWidth = 260 * s;
            float width = pad * 3 + bagWidth + sideWidth;
            float bagHeight = header + rows * cell + (rows - 1) * gap;
            float sideHeight = 0;
            foreach (var section in _sections) sideHeight += header + Mathf.Max(1, section.Lines.Count) * row + 8 * s;
            float height = pad * 2 + 40 * s + Mathf.Max(bagHeight, sideHeight) + 30 * s;
            height = Mathf.Min(height, Screen.height - 40 * s);
            var panel = new Rect((Screen.width - width) * .5f, (Screen.height - height) * .5f, width, height);
            Draw(panel, PanelColor);
            GUI.Label(new Rect(panel.x, panel.y + pad, width, 32 * s), "가방", _big);
            float top = panel.y + pad + 40 * s;

            var mouse = Event.current.mousePosition;
            // 제작 메뉴 위에 있으면 그 아래 칸은 가리킨 것으로 치지 않는다(메뉴가 다른 칸으로 옮겨 가지 않게).
            bool inMenu = _menuSlot >= 0 && _menuRect.Contains(mouse);
            string hover = DrawBag(new Rect(panel.x + pad, top, bagWidth, bagHeight), cell, gap, header, inMenu, out int materialSlot, out Rect materialRect);
            DrawSections(new Rect(panel.x + pad * 2 + bagWidth, top, sideWidth, panel.yMax - top - pad - 24 * s), row, header);
            UpdateMenu(materialSlot, materialRect, inMenu, mouse);
            string menuHover = DrawRecipeMenu();

            string footer = menuHover ?? hover ?? "재료·음식 위에 커서: 할 수 있는 것   ·   칸 위에서 1~5: 퀵슬롯에 넣기   ·   우클릭: 버리기   ·   Tab 닫기";
            GUI.Label(new Rect(panel.x, panel.yMax - pad - 20 * s, width, 20 * s), footer, _footer);
        }

        // 가방 칸을 그리고, 커서가 올라간 칸의 설명을 돌려줍니다. 우클릭한 칸은 버립니다.
        // 커서가 재료 칸에 있으면 materialSlot에 그 칸 번호(없으면 -1).
        private string DrawBag(Rect area, float cell, float gap, float header, bool blocked, out int materialSlot, out Rect materialRect)
        {
            float s = Scale;
            materialSlot = -1;
            materialRect = default;
            string title = _inventory == null ? "가방 없음" : "가방  " + _inventory.UsedSlots + " / " + _inventory.SlotCount + "칸";
            Draw(new Rect(area.x, area.y, area.width, header - 6 * s), HeaderColor);
            GUI.Label(new Rect(area.x + 10 * s, area.y, area.width - 20 * s, header - 6 * s), title, _title);
            if (_inventory == null) return null;
            var e = Event.current;
            string hover = null;
            for (int i = 0; i < _inventory.SlotCount; i++)
            {
                int c = i % Columns, r = i / Columns;
                var rect = new Rect(area.x + c * (cell + gap), area.y + header + r * (cell + gap), cell, cell);
                bool over = !blocked && rect.Contains(e.mousePosition);
                var slot = _inventory.GetSlot(i);
                bool menuOpen = i == _menuSlot;
                Draw(rect, over || menuOpen ? SlotHover : SlotColor);
                if (slot.Empty) continue;
                // 재료 색 네모를 아이콘 대신 씁니다.
                var icon = new Rect(rect.x + 8 * s, rect.y + 8 * s, rect.width - 16 * s, rect.height - 30 * s);
                Draw(icon, ItemColors.Of(slot.Type));
                GUI.Label(new Rect(rect.x, rect.yMax - 22 * s, rect.width - 5 * s, 20 * s), slot.Count.ToString(), _count);
                GUI.Label(new Rect(rect.x + 5 * s, rect.yMax - 22 * s, rect.width, 20 * s), ResourceTypeNames.Korean(slot.Type), _slotName);
                if (!over) continue;
                if (HasMenu(slot.Type))
                {
                    materialSlot = i;
                    materialRect = rect;
                }
                bool holdable = Quickbar.CanSlot(slot.Type);
                hover = ResourceTypeNames.Korean(slot.Type) + " " + slot.Count + " / " + _inventory.StackFor(slot.Type)
                    + (holdable ? "   ·   1~5: 퀵슬롯에 넣기" : "") + "   ·   우클릭: 버리기";
                // 커서를 올린 채 숫자키를 누르면 그 퀵슬롯에 넣는다.
                var keyboard = Keyboard.current;
                if (holdable && _quickbar != null && keyboard != null)
                    for (int k = 0; k < Quickbar.Count; k++)
                        if (Quickbar.NumberKey(keyboard, k).wasPressedThisFrame) _quickbar.Assign(k, slot.Type);
                if (e.type == EventType.MouseDown && e.button == 1 && _gatherer != null)
                {
                    _gatherer.DropSlot(_inventory, i);
                    e.Use();
                }
            }
            return hover;
        }

        // 재료·음식 칸에 커서를 올리면 그것으로 할 수 있는 것 메뉴를 연다. 커서가 그 칸이나 메뉴 위에 있는 동안 열려 있다.
        private void UpdateMenu(int materialSlot, Rect materialRect, bool inMenu, Vector2 mouse)
        {
            if (materialSlot >= 0)
            {
                var type = _inventory.GetSlot(materialSlot).Type;
                if (materialSlot != _menuSlot || type != _menuType)
                {
                    _menuSlot = materialSlot;
                    _menuType = type;
                    _menuSlotRect = materialRect;
                }
                CollectMenu(_menuType);
                return;
            }
            if (_menuSlot < 0) return;
            var slot = _inventory.GetSlot(_menuSlot);
            bool stillThere = !slot.Empty && slot.Type == _menuType;
            if (!stillThere || !(inMenu || _menuSlotRect.Contains(mouse))) _menuSlot = -1;
            else CollectMenu(_menuType);
        }

        // 메뉴를 띄울 물건: 제작 재료, 음식, 모닥불 세트.
        private static bool HasMenu(ResourceType type)
        {
            if (ResourceTypeNames.IsMaterial(type) || Food.IsFood(type) || type == ResourceType.CampfireKit) return true;
            foreach (var recipe in CraftingRecipe.All)
                foreach (var cost in recipe.Costs)
                    if (cost.Type == type) return true;
            return false;
        }

        // 위치가 바뀌면(모닥불·작업대에 다가감) 메뉴도 바뀌므로 열려 있는 동안 매번 다시 모은다.
        // 바로 하는 일: 음식은 먹기, 나무는 모닥불 가까이에서 장작 넣기, 모닥불 세트는 피우기.
        // 제작법: 맨손 제작은 늘, 작업대 제작은 작업대 가까이에 있을 때만.
        private void CollectMenu(ResourceType material)
        {
            _menuActions.Clear();
            if (Food.IsFood(material)) _menuActions.Add(ItemAction.Eat);
            if (material == ResourceType.Wood && FireSource.NearestFeedable(transform.position, FeedReach) != null) _menuActions.Add(ItemAction.Feed);
            if (material == ResourceType.CampfireKit) _menuActions.Add(ItemAction.Light);
            _menuRecipes.Clear();
            _menuNeedsBench = false;
            bool nearBench = _crafter != null && _crafter.NearWorkbench;
            foreach (var recipe in CraftingRecipe.All)
            {
                bool uses = false;
                foreach (var cost in recipe.Costs) if (cost.Type == material) uses = true;
                if (!uses) continue;
                if (recipe.Where == CraftingRecipe.Place.Workbench && !nearBench) _menuNeedsBench = true;
                else _menuRecipes.Add(recipe);
            }
        }

        // 메뉴를 재료 칸 바로 오른쪽(붙여서)에 그린다. 줄을 좌클릭하면 만들기 시작. 커서가 올라간 줄의 설명을 돌려준다.
        private string DrawRecipeMenu()
        {
            if (_menuSlot < 0 || _crafter == null) return null;
            float s = Scale, line = 42 * s, width = 270 * s, head = 28 * s;
            int rows = Mathf.Max(1, _menuActions.Count + _menuRecipes.Count) + (_menuNeedsBench ? 1 : 0);
            float height = head + rows * line + 6 * s;
            float x = _menuSlotRect.xMax, y = _menuSlotRect.y;
            // 화면 밖으로 나가면 칸 왼쪽이나 위로 붙인다.
            if (x + width > Screen.width) x = _menuSlotRect.x - width;
            if (y + height > Screen.height) y = Screen.height - height;
            _menuRect = new Rect(x, y, width, height);
            Draw(new Rect(x - 2 * s, y - 2 * s, width + 4 * s, height + 4 * s), Accent * new Color(1, 1, 1, .9f));
            Draw(_menuRect, new Color(.07f, .09f, .09f, .98f));
            GUI.Label(new Rect(x + 10 * s, y, width - 20 * s, head), ResourceTypeNames.Korean(_menuType), _title);
            var e = Event.current;
            string hover = null;
            float rowY = y + head;
            foreach (var action in _menuActions)
            {
                var rect = new Rect(x + 4 * s, rowY, width - 8 * s, line - 4 * s);
                rowY += line;
                string row = DrawAction(action, rect, e);
                if (row != null) hover = row;
            }
            if (_menuActions.Count + _menuRecipes.Count == 0)
            {
                GUI.Label(new Rect(x + 10 * s, rowY, width - 20 * s, line), _menuNeedsBench ? "맨손으로는 만들 수 없어요" : "지금 할 수 있는 것이 없어요", _muted);
                rowY += line;
            }
            foreach (var recipe in _menuRecipes)
            {
                var rect = new Rect(x + 4 * s, rowY, width - 8 * s, line - 4 * s);
                rowY += line;
                bool can = _crafter.CanCraft(recipe, out var reason);
                bool making = _crafter.Current == recipe;
                bool over = rect.Contains(e.mousePosition);
                Draw(rect, over && can ? SlotHover : SlotColor);
                if (making) Draw(new Rect(rect.x, rect.y, rect.width * _crafter.Progress, rect.height), new Color(Accent.r, Accent.g, Accent.b, .35f));
                var color = recipe.PlacesWorkbench ? new Color(.5f, .34f, .2f) : ItemColors.Of(recipe.Output);
                if (!(can || making)) color *= .45f;
                color.a = 1;
                float icon = rect.height - 10 * s;
                Draw(new Rect(rect.x + 5 * s, rect.y + 5 * s, icon, icon), color);
                string label = recipe.Where == CraftingRecipe.Place.Workbench ? recipe.Name + "  (작업대)" : recipe.Name;
                _name.normal.textColor = can || making ? Color.white : Muted;
                GUI.Label(new Rect(rect.x + icon + 12 * s, rect.y, rect.width - icon - 14 * s, 20 * s), label, _name);
                _name.normal.textColor = Color.white;
                GUI.Label(new Rect(rect.x + icon + 12 * s, rect.y + 18 * s, rect.width - icon - 14 * s, 18 * s), CostText(recipe), _slotName);
                if (!over) continue;
                hover = making ? recipe.Name + " 만드는 중 " + Mathf.RoundToInt(_crafter.Progress * 100) + "%  ·  이동 키를 누르면 그만둠(재료 돌려받음)"
                    : can && recipe.PlacesWorkbench ? "좌클릭: 창을 닫고 " + recipe.Name + " 놓을 자리 고르기 (" + recipe.Seconds + "초)"
                    : can ? "좌클릭: " + recipe.Name + " 만들기 (" + recipe.Seconds + "초, 이동 키로 그만두기)" : reason;
                if (can && e.type == EventType.MouseDown && e.button == 0)
                {
                    // 작업대는 창을 닫고 놓을 자리를 커서로 고른다(건설 모드처럼 미리보기).
                    if (!recipe.PlacesWorkbench) _crafter.TryStart(recipe);
                    else if (_placement.BeginRecipe(recipe)) SetOpen(false);
                    e.Use();
                }
            }
            if (_menuNeedsBench)
                GUI.Label(new Rect(x + 10 * s, rowY, width - 20 * s, line), "작업대 가까이에서 더 만들 수 있어요", _muted);
            return hover;
        }

        // 먹기·장작 넣기·모닥불 피우기 줄 하나. 좌클릭하면 바로 한다. 커서가 올라가 있으면 설명을 돌려준다.
        private string DrawAction(ItemAction action, Rect rect, Event e)
        {
            float s = Scale;
            string name, detail, reason = null;
            bool can;
            FireSource fire = null;
            switch (action)
            {
                case ItemAction.Eat:
                    name = "먹기";
                    detail = "허기 +" + Food.Hunger(_menuType) + (Food.IsRaw(_menuType) ? " · 날것이라 배탈 날 수 있음" : "");
                    can = _eater != null && _eater.CanEat(out reason);
                    if (_eater == null) reason = "먹을 사람이 없어요";
                    break;
                case ItemAction.Feed:
                    fire = FireSource.NearestFeedable(transform.position, FeedReach);
                    name = "모닥불에 장작 넣기";
                    detail = fire == null ? "" : "+" + FireSource.Duration(FireSource.WoodSeconds) + " · 지금 " + FireSource.Duration(fire.Fuel) + " 남음";
                    can = fire != null && fire.WoodSpace > 0;
                    reason = fire == null ? "모닥불에서 멀어요" : "모닥불에 장작이 가득해요";
                    break;
                default:
                    name = "모닥불 피우기";
                    detail = "창을 닫고 피울 자리 고르기";
                    can = Facilities.TryGet(FacilityKind.Campfire, out _);
                    reason = "이 장면에서는 모닥불을 피울 수 없어요";
                    break;
            }
            bool over = rect.Contains(e.mousePosition);
            Draw(rect, over && can ? SlotHover : SlotColor);
            var color = action == ItemAction.Eat ? ItemColors.Of(_menuType) : new Color(.95f, .55f, .18f);
            if (!can) color *= .45f;
            color.a = 1;
            float icon = rect.height - 10 * s;
            Draw(new Rect(rect.x + 5 * s, rect.y + 5 * s, icon, icon), color);
            _name.normal.textColor = can ? Color.white : Muted;
            GUI.Label(new Rect(rect.x + icon + 12 * s, rect.y, rect.width - icon - 14 * s, 20 * s), name, _name);
            _name.normal.textColor = Color.white;
            GUI.Label(new Rect(rect.x + icon + 12 * s, rect.y + 18 * s, rect.width - icon - 14 * s, 18 * s), detail, _slotName);
            if (!over) return null;
            if (can && e.type == EventType.MouseDown && e.button == 0)
            {
                var one = new[] { new ResourceCost(_menuType, 1) };
                switch (action)
                {
                    case ItemAction.Eat:
                        if (_inventory.TrySpend(one, null)) _eater.Eat(_menuType);
                        break;
                    case ItemAction.Feed:
                        if (_inventory.TrySpend(one, null)) fire.AddWood(1);
                        break;
                    default:
                        if (_placement.BeginItem(ResourceType.CampfireKit, FacilityKind.Campfire)) SetOpen(false);
                        break;
                }
                e.Use();
            }
            return can ? "좌클릭: " + name : reason;
        }

        // "돌 2 · 나무 1 · 풀잎 1 · 2.5초"
        private string CostText(CraftingRecipe recipe)
        {
            _text.Clear();
            foreach (var cost in recipe.Costs)
            {
                if (_text.Length > 0) _text.Append(" · ");
                _text.Append(ResourceTypeNames.Korean(cost.Type)).Append(' ').Append(cost.Amount);
            }
            return _text.Append(" · ").Append(recipe.Seconds).Append("초").ToString();
        }

        private void DrawSections(Rect area, float row, float header)
        {
            float s = Scale, y = area.y;
            foreach (var section in _sections)
            {
                if (y > area.yMax - row) break;
                Draw(new Rect(area.x, y, area.width, header - 6 * s), HeaderColor);
                GUI.Label(new Rect(area.x + 10 * s, y, area.width - 20 * s, header - 6 * s), section.Title, _title);
                y += header;
                if (section.Lines.Count == 0)
                {
                    GUI.Label(new Rect(area.x + 10 * s, y, area.width - 20 * s, row), "없음", _muted);
                    y += row;
                }
                foreach (var line in section.Lines)
                {
                    GUI.Label(new Rect(area.x + 10 * s, y, area.width - 20 * s, row), line.Name, _name);
                    GUI.Label(new Rect(area.x + 10 * s, y, area.width - 20 * s, row), line.Value, _value);
                    y += row;
                }
                y += 8 * s;
            }
        }

        private void MakeStyles()
        {
            _title = new GUIStyle(GUI.skin.label) { font = _font, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _title.normal.textColor = Accent;
            _name = new GUIStyle(GUI.skin.label) { font = _font, alignment = TextAnchor.MiddleLeft };
            _name.normal.textColor = Color.white;
            _value = new GUIStyle(_name) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold };
            _footer = new GUIStyle(_name) { alignment = TextAnchor.MiddleCenter };
            _footer.normal.textColor = Muted;
            _muted = new GUIStyle(_name);
            _muted.normal.textColor = Muted;
            _big = new GUIStyle(_title) { alignment = TextAnchor.MiddleCenter };
            _count = new GUIStyle(_value) { alignment = TextAnchor.MiddleRight };
            _slotName = new GUIStyle(_name) { alignment = TextAnchor.MiddleLeft };
            _slotName.normal.textColor = new Color(1, 1, 1, .75f);
        }

        private static void Draw(Rect rect, Color color)
        {
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
