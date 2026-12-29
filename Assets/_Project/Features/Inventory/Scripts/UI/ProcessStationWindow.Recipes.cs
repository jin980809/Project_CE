using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    // 모닥불 창 왼쪽의 요리법 목록(12-29 사용자): 대표 요리의 그림, 이름, 필요한 재료. 가방에 있는 재료는 밝게, 없는 재료는 붉게 보인다.
    // 냄비나 프라이팬이 올라가 있으면 그것으로 만드는 요리만 보이고, 누르면 가방의 재료를 칸에 골라 담는다.
    public partial class ProcessStationWindow
    {
        private const float RecipeWidth = 250f, RecipeRow = 38f, RecipeSection = 20f, RecipeTitle = 28f, RecipePad = 12f;
        private static readonly Color Lacking = new Color(1f, .6f, .5f);
        private static readonly SignatureDishes.Tool[] Tools = { SignatureDishes.Tool.Pot, SignatureDishes.Tool.Pan };

        // 넣은 것과 가방에 있는 것을 더한 개수. 독 열매도 열매로 센다(가려 내면 독을 알아챈다).
        private int Owned(ResourceType need)
        {
            int n = 0;
            for (int i = 0; i < _bag.SlotCount; i++)
            {
                var slot = _bag.GetSlot(i);
                if (!slot.Empty && SignatureDishes.Counts(slot.Type, need)) n += slot.Count;
            }
            return n + InPot(need);
        }

        private int InPot(ResourceType need)
        {
            int n = 0;
            if (PotShown && !Closed)
                for (int i = 0; i < CookingPot.SlotCount; i++)
                    if (_station.Pot.Item(i) is ResourceType type && SignatureDishes.Counts(type, need)) n++;
            return n;
        }

        // 그린 자리를 돌려준다. panel은 모닥불 창.
        private Rect DrawRecipes(Rect panel, float s)
        {
            var only = PotShown ? _station.Pot.Tool : (SignatureDishes.Tool?)null;
            float height = RecipePad * 2 + RecipeTitle;
            foreach (var tool in Tools)
            {
                if (only.HasValue && only != tool) continue;
                height += RecipeSection;
                foreach (var dish in SignatureDishes.All)
                    if (dish.Tool == tool) height += RecipeRow;
            }
            height *= s;
            float width = RecipeWidth * s;
            var area = new Rect(Mathf.Max(8 * s, panel.x - width - 12 * s), Mathf.Max(8 * s, Mathf.Min(panel.y, Screen.height - height - 8 * s)), width, height);
            GameUi.Panel(area);
            float x = area.x + RecipePad * s, y = area.y + RecipePad * s, inner = width - RecipePad * 2 * s;
            GameUi.Text(new Rect(x, y, inner, (RecipeTitle - 6) * s), "요리법", 14, GameUi.Gold, TextAnchor.MiddleLeft, true);
            y += RecipeTitle * s;
            foreach (var tool in Tools)
            {
                if (only.HasValue && only != tool) continue;
                GameUi.Text(new Rect(x, y, inner, RecipeSection * s), tool == SignatureDishes.Tool.Pan ? "프라이팬 · 물 없이" : "냄비 · 물 1잔과 함께", 10.5f, GameUi.Muted, TextAnchor.MiddleLeft);
                y += RecipeSection * s;
                foreach (var dish in SignatureDishes.All)
                {
                    if (dish.Tool != tool) continue;
                    DrawRecipe(new Rect(x, y, inner, (RecipeRow - 3) * s), dish, only.HasValue && !Closed, s);
                    y += RecipeRow * s;
                }
            }
            return area;
        }

        private void DrawRecipe(Rect row, SignatureDishes.Dish dish, bool pickable, float s)
        {
            var e = Event.current;
            bool over = pickable && !ItemDrag.Pending && row.Contains(e.mousePosition);
            if (over) GameUi.Rounded(row, new Color(1f, .9f, .65f, .14f), 6 * s);
            bool ready = !dish.Salt || Owned(ResourceType.Salt) > 0;
            foreach (var need in dish.Needs) ready &= Owned(need.Type) >= need.Amount;
            DishIcons.Draw(new Rect(row.x + 2 * s, row.y, row.height, row.height), dish, ready ? 1f : .6f);
            float left = row.x + row.height + 9 * s, width = row.xMax - left;
            GameUi.Text(new Rect(left, row.y + 1 * s, width, 17 * s), dish.Name, 12, ready ? GameUi.Gold : GameUi.Paper, TextAnchor.MiddleLeft, true);
            var line = new Rect(left, row.y + 18 * s, width, 15 * s);
            foreach (var need in dish.Needs) DrawNeed(ref line, need.Type, need.Amount, s);
            if (dish.Salt) DrawNeed(ref line, ResourceType.Salt, 1, s);
            if (!over || e.type != EventType.MouseDown || e.button != 0) return;
            Pick(dish);
            e.Use();
        }

        private void DrawNeed(ref Rect line, ResourceType type, int amount, float s)
        {
            string text = ResourceTypeNames.Korean(type) + (amount > 1 ? " " + amount : "");
            GameUi.Text(line, text, 10, Owned(type) >= amount ? GameUi.Good : Lacking, TextAnchor.MiddleLeft);
            line.xMin += GameUi.TextWidth(text, 10) + 7 * s;
        }

        // 요리에 모자란 것을 가방에서 골라 칸에 담는다. 가방에 없는 것은 비워 두고 알려 준다.
        private void Pick(SignatureDishes.Dish dish)
        {
            ClearPlan();
            string missing = null;
            foreach (var need in dish.Needs) PickNeed(need.Type, need.Amount, ref missing);
            if (dish.Salt) PickNeed(ResourceType.Salt, 1, ref missing);
            if (dish.Tool == SignatureDishes.Tool.Pot && !_station.Pot.Item(CookingPot.WaterSlot).HasValue && !PickOne(StewRules.IsWater)) missing ??= "물";
            if (missing != null) Notice("모자란 재료 · " + missing);
        }

        private void PickNeed(ResourceType need, int amount, ref string missing)
        {
            for (int left = amount - InPot(need); left > 0; left--)
                if (!PickOne(type => SignatureDishes.Counts(type, need)))
                {
                    missing ??= ResourceTypeNames.Korean(need);
                    return;
                }
        }

        // 가방 앞 칸부터 맞는 것 하나를 고른다.
        private bool PickOne(System.Predicate<ResourceType> fits)
        {
            for (int i = 0; i < _bag.SlotCount; i++)
            {
                var slot = _bag.GetSlot(i);
                if (slot.Empty || !fits(slot.Type) || Planned(slot.Type) >= _bag.Get(slot.Type)) continue;
                int free = FreePlace(slot.Type);
                if (free < 0) return false;
                _plan[free] = slot.Type;
                return true;
            }
            return false;
        }
    }
}
