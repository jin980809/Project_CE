using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>대표 요리 그림(Resources/DishIcons/요리 Id). 요리는 아이템이 아니라 ItemIcons와 따로 둔다.</summary>
    internal static class DishIcons
    {
        private static readonly Dictionary<string, Texture2D> Icons = new();

        public static void Draw(Rect rect, SignatureDishes.Dish dish, float brightness = 1f)
        {
            if (!Icons.TryGetValue(dish.Id, out var icon)) Icons[dish.Id] = icon = Resources.Load<Texture2D>("DishIcons/" + dish.Id);
            if (icon == null || Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            GUI.color = old * new Color(brightness, brightness, brightness, 1f);
            GUI.DrawTexture(rect, icon, ScaleMode.ScaleToFit);
            GUI.color = old;
        }
    }
}
