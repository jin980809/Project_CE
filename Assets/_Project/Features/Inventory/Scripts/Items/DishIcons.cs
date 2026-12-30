using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>요리 그림(Resources/DishIcons, 이름은 Meal.ArtId). 요리는 아이템이 아니라 ItemIcons와 따로 둔다.</summary>
    internal static class DishIcons
    {
        private static readonly Dictionary<string, Texture2D> Icons = new();

        public static void Draw(Rect rect, string id, float brightness = 1f) =>
            Picture(rect, id, new Color(brightness, brightness, brightness, 1f));

        /// <summary>먹고 남은 만큼(left 0~1)의 그림. 단계 그림 사이를 서서히 바꿔 조금씩 사라지는 것처럼 보인다.</summary>
        public static void DrawEaten(Rect rect, string id, float left)
        {
            float at = Mathf.Clamp01(left) * SignatureDishes.EatStages;
            int below = Mathf.Min((int)at, SignatureDishes.EatStages - 1);
            Picture(rect, Stage(id, below), Color.white);
            Picture(rect, Stage(id, below + 1), new Color(1f, 1f, 1f, at - below));
        }

        private static string Stage(string id, int stage) => stage == SignatureDishes.EatStages ? id : id + "_" + stage;

        private static void Picture(Rect rect, string name, Color color)
        {
            if (!Icons.TryGetValue(name, out var icon)) Icons[name] = icon = Resources.Load<Texture2D>("DishIcons/" + name);
            if (icon == null || color.a <= 0f || Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            GUI.color = old * color;
            GUI.DrawTexture(rect, icon, ScaleMode.ScaleToFit);
            GUI.color = old;
        }
    }
}
