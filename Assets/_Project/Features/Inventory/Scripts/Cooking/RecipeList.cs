using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 대표 요리 목록(12-29 사용자): 그림, 이름, 필요한 재료. 가방에 있는 재료는 밝게, 없는 재료는 붉게 보인다.
    /// 모닥불 창 왼쪽에서는 보기만 하고, 조리 화면(CookingWindow)에서는 눌러서 재료를 고른다.
    /// </summary>
    internal static class RecipeList
    {
        public const float Width = 226f;
        private const float Row = 38f, Section = 20f, TitleHeight = 28f;
        private static readonly Color Lacking = new Color(1f, .6f, .5f);
        private static readonly SignatureDishes.Tool[] Tools = { SignatureDishes.Tool.Pot, SignatureDishes.Tool.Pan };

        /// <summary>목록 높이(배율 1 기준). only가 null이면 냄비·프라이팬 요리를 모두 보인다.</summary>
        public static float Height(SignatureDishes.Tool? only)
        {
            float height = TitleHeight;
            foreach (var tool in Tools)
            {
                if (only.HasValue && only != tool) continue;
                height += Section;
                foreach (var dish in SignatureDishes.All)
                    if (dish.Tool == tool) height += Row;
            }
            return height;
        }

        /// <summary>목록을 그린다. pickable이면 누른 요리를 돌려준다.</summary>
        public static SignatureDishes.Dish Draw(float x, float y, PlayerInventory bag, SignatureDishes.Tool? only, bool pickable, float s)
        {
            SignatureDishes.Dish picked = null;
            float width = Width * s;
            GameUi.Text(new Rect(x, y, width, (TitleHeight - 6) * s), "요리법", 14, GameUi.Gold, TextAnchor.MiddleLeft, true);
            y += TitleHeight * s;
            foreach (var tool in Tools)
            {
                if (only.HasValue && only != tool) continue;
                GameUi.Text(new Rect(x, y, width, Section * s), tool == SignatureDishes.Tool.Pan ? "프라이팬 · 물 없이" : "냄비 · 물 1잔과 함께", 10.5f, GameUi.Muted, TextAnchor.MiddleLeft);
                y += Section * s;
                foreach (var dish in SignatureDishes.All)
                {
                    if (dish.Tool != tool) continue;
                    if (DrawRow(new Rect(x, y, width, (Row - 3) * s), dish, bag, pickable, s)) picked = dish;
                    y += Row * s;
                }
            }
            return picked;
        }

        private static bool DrawRow(Rect row, SignatureDishes.Dish dish, PlayerInventory bag, bool pickable, float s)
        {
            var e = Event.current;
            bool over = pickable && row.Contains(e.mousePosition);
            if (over) GameUi.Rounded(row, new Color(1f, .9f, .65f, .14f), 6 * s);
            bool ready = !dish.Salt || Owned(bag, ResourceType.Salt) > 0;
            foreach (var need in dish.Needs) ready &= Owned(bag, need.Type) >= need.Amount;
            DishIcons.Draw(new Rect(row.x + 2 * s, row.y, row.height, row.height), dish.Id, ready ? 1f : .6f);
            float left = row.x + row.height + 9 * s, width = row.xMax - left;
            GameUi.Text(new Rect(left, row.y + 1 * s, width, 17 * s), dish.Name, 12, ready ? GameUi.Gold : GameUi.Paper, TextAnchor.MiddleLeft, true);
            var line = new Rect(left, row.y + 18 * s, width, 15 * s);
            foreach (var need in dish.Needs) DrawNeed(ref line, bag, need.Type, need.Amount, s);
            if (dish.Salt) DrawNeed(ref line, bag, ResourceType.Salt, 1, s);
            if (!over || e.type != EventType.MouseDown || e.button != 0) return false;
            e.Use();
            return true;
        }

        private static void DrawNeed(ref Rect line, PlayerInventory bag, ResourceType type, int amount, float s)
        {
            string text = ResourceTypeNames.Korean(type) + (amount > 1 ? " " + amount : "");
            GameUi.Text(line, text, 10, Owned(bag, type) >= amount ? GameUi.Good : Lacking, TextAnchor.MiddleLeft);
            line.xMin += GameUi.TextWidth(text, 10) + 7 * s;
        }

        // 독 열매도 열매로 센다(가려 내면 독을 알아챈다).
        private static int Owned(PlayerInventory bag, ResourceType need)
        {
            int n = 0;
            for (int i = 0; i < bag.SlotCount; i++)
            {
                var slot = bag.GetSlot(i);
                if (!slot.Empty && SignatureDishes.Counts(slot.Type, need)) n += slot.Count;
            }
            return n;
        }
    }
}
