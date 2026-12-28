using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using ProjectCE.Features.Inventory;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Dock
{
    // 작업대 창(섬과 같은 제작 목록, 사다리만 열림)과 가방 창, 그리고 안내 상자를 보일 자리.
    public sealed partial class DockPractice
    {
        // 안내를 보이는 거리(m, 기획: ★ 3m 안).
        private const float GuideReach = 3f;
        // 연습 절벽의 동서 범위(선착장 기준 X).
        private const float CliffWest = -7f, CliffEast = 10f;
        private const int Columns = 6, BagSlots = 20, BagColumns = 5;

        private bool _craftWindow, _making, _guide;
        private List<CraftingRecipe> _recipes;
        private CraftingRecipe _picked;

        private bool CraftOpen => DockLobby.WindowOpen && _craftWindow;

        private void CloseWindow() => DockLobby.WindowOpen = false;

        private void TickWindow(bool free)
        {
            _guide = (DockLobby.Room == null || DockLobby.Room.FirstTrip) && NearLesson();
            bool bag = GameKeys.Pressed(GameAction.Bag);
            if (DockLobby.WindowOpen)
            {
                if (MenuOpen || bag || HuntInput.InteractPressed) CloseWindow();
                return;
            }

            if (!free || _building >= 0f) return;
            if (AtWorkbench && HuntInput.InteractPressed)
            {
                _recipes ??= WorkbenchRecipes();
                _picked = _recipes.Count > 0 ? _recipes[0] : null;
            }
            else if (!bag) return;

            _craftWindow = !bag;
            DockLobby.WindowOpen = true;
        }

        // 재료, 작업대, 절벽 가운데 한 곳에 가까이 있는지.
        private bool NearLesson()
        {
            var me = _walker.transform.position;
            if (_workbench != null && Flat(_workbench.position - me) < GuideReach * GuideReach) return true;
            var at = transform.InverseTransformPoint(me);
            if (at.z > CliffSouth - GuideReach && at.x > CliffWest && at.x < CliffEast) return true;
            foreach (var item in DockMaterial.All)
                if (Flat(item.transform.position - me) < GuideReach * GuideReach) return true;
            return false;
        }

        // 섬의 작업대 제작법. 여기서 만들 수 있는 사다리를 맨 앞에 둔다.
        private static List<CraftingRecipe> WorkbenchRecipes()
        {
            var list = new List<CraftingRecipe>();
            foreach (var recipe in RecipeDatabase.All)
            {
                if (recipe.Output == ResourceType.LadderKit) list.Insert(0, recipe);
                else if (recipe.Where == CraftingRecipe.Place.Workbench) list.Add(recipe);
            }

            return list;
        }

        private void DrawWindow()
        {
            GameUi.Backdrop();
            if (_craftWindow) CraftWindow();
            else BagWindow();
        }

        // 가운데 창 하나. 안쪽 영역을 돌려준다.
        private Rect Frame(float width, float height, string title)
        {
            float s = GameUi.Scale;
            var box = new Rect((Screen.width - width * s) * .5f, (Screen.height - height * s) * .5f, width * s, height * s);
            GameUi.Panel(box);
            GameUi.Header(new Rect(box.x + 28f * s, box.y + 20f * s, box.width - 56f * s, 32f * s), title, 16f);
            if (GameUi.Close(new Rect(box.xMax - 54f * s, box.y + 20f * s, 26f * s, 26f * s))) CloseWindow();
            return new Rect(box.x + 28f * s, box.y + 66f * s, box.width - 56f * s, box.height - 92f * s);
        }

        private void CraftWindow()
        {
            float s = GameUi.Scale, cell = 56f * s, gap = 6f * s;
            int rows = Mathf.Max(4, (_recipes.Count + Columns - 1) / Columns);
            var area = Frame(650f, 92f + rows * 62f, "작업대");
            for (int i = 0; i < _recipes.Count; i++)
            {
                var recipe = _recipes[i];
                bool open = recipe.Output == ResourceType.LadderKit;
                var r = new Rect(area.x + i % Columns * (cell + gap), area.y + i / Columns * (cell + gap), cell, cell);
                if (Tile(r, recipe.Output, _picked == recipe, open ? 1f : .35f)) _picked = recipe;
                if (!open) GameUi.Text(new Rect(r.x, r.yMax - 18f * s, r.width, 16f * s), "잠김", 10f, GameUi.Muted);
            }

            float left = area.x + Columns * (cell + gap) + 14f * s;
            Details(new Rect(left, area.y, area.xMax - left, area.height));
        }

        private void Details(Rect r)
        {
            if (_picked == null) return;
            float s = GameUi.Scale;
            bool open = _picked.Output == ResourceType.LadderKit;
            GameUi.Text(new Rect(r.x, r.y, r.width, 26f * s), _picked.Name, 15f, GameUi.Gold, TextAnchor.MiddleLeft, true);
            if (!open)
            {
                GameUi.Text(new Rect(r.x, r.y + 34f * s, r.width, 60f * s), "섬에 가면 만들 수 있어요. 여기서는 사다리만 연습해요", 12f, GameUi.Muted, TextAnchor.UpperLeft, false, true);
                return;
            }

            Cost(new Rect(r.x, r.y + 36f * s, r.width, 34f * s), ResourceType.Wood, _wood, _woodCost);
            Cost(new Rect(r.x, r.y + 74f * s, r.width, 34f * s), ResourceType.Rope, _rope, _ropeCost);
            var button = new Rect(r.x, r.y + 124f * s, r.width, 38f * s);
            if (_making) GameUi.ProgressBar(new Rect(button.x, button.y + 12f * s, button.width, 14f * s), _crafting / CraftSeconds, GameUi.Gold);
            else if (GameUi.Button(button, "만들기", GameUi.ButtonKind.Primary, CanCraft)) _making = true;
            GameUi.Text(new Rect(r.x, button.yMax + 8f * s, r.width, 40f * s), CanCraft ? "" : "작업대 옆에 놓인 나무와 줄을 주워 오세요", 11f, GameUi.Muted, TextAnchor.UpperLeft, false, true);
        }

        private static void Cost(Rect r, ResourceType type, int have, int need)
        {
            if (Event.current.type == EventType.Repaint) ItemIcons.Draw(new Rect(r.x, r.y, r.height, r.height), type);
            GameUi.Text(new Rect(r.x + r.height + 8f * GameUi.Scale, r.y, r.width, r.height), $"{ResourceTypeNames.Korean(type)} {have}/{need}", 13f,
                have >= need ? GameUi.Good : GameUi.Danger, TextAnchor.MiddleLeft, true);
        }

        private void BagWindow()
        {
            float s = GameUi.Scale, cell = 60f * s, gap = 6f * s;
            var area = Frame(380f, 400f, "가방");
            int used = 0;
            for (int i = 0; i < BagSlots; i++)
            {
                var r = new Rect(area.x + i % BagColumns * (cell + gap), area.y + i / BagColumns * (cell + gap), cell, cell);
                var (type, count) = Slot(ref used);
                if (count <= 0)
                {
                    if (Event.current.type == EventType.Repaint) GameUi.Well(r);
                    continue;
                }

                bool ladder = type == ResourceType.LadderKit;
                if (Tile(r, type, ladder && _held, 1f) && ladder) _held = !_held;
                GameUi.Text(new Rect(r.x, r.yMax - 20f * s, r.width - 6f * s, 18f * s), count.ToString(), 12f, GameUi.Paper, TextAnchor.MiddleRight, true);
            }

            string hint = _ladders > 0 ? "사다리를 누르거나 [1]을 누르면 손에 들어요" : "섬으로 출발하면 여기서 얻은 것은 사라져요";
            GameUi.Text(new Rect(area.x, area.yMax - 34f * s, area.width, 34f * s), hint, 12f, GameUi.Muted, TextAnchor.MiddleLeft, false, true);
        }

        // 가진 것을 앞 칸부터 채운다. 더 없으면 개수 0.
        private (ResourceType type, int count) Slot(ref int next)
        {
            while (next < 3)
            {
                var slot = next++ switch
                {
                    0 => (ResourceType.LadderKit, _ladders),
                    1 => (ResourceType.Wood, _wood),
                    _ => (ResourceType.Rope, _rope),
                };
                if (slot.Item2 > 0) return slot;
            }

            return (default, 0);
        }

        // 아이템 한 칸. 눌렸으면 true.
        private static bool Tile(Rect r, ResourceType type, bool selected, float brightness)
        {
            var e = Event.current;
            if (e.type == EventType.Repaint)
            {
                GameUi.Well(r, GameUi.Hover(r), selected);
                float pad = r.width * .14f;
                ItemIcons.Draw(new Rect(r.x + pad, r.y + pad, r.width - pad * 2f, r.height - pad * 2f), type, brightness);
            }

            if (e.type != EventType.MouseDown || e.button != 0 || !r.Contains(e.mousePosition)) return false;
            e.Use();
            return true;
        }
    }
}
