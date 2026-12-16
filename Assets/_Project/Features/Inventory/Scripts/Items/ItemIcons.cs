using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    internal static class ItemIcons
    {
        private static readonly Dictionary<ResourceType, Texture2D> Icons = new();

        public static void Draw(Rect rect, ResourceType type, float brightness = 1f)
        {
            if (!Icons.TryGetValue(type, out var icon))
            {
                icon = CosmeticIcons.Of(type);
                if (icon == null) icon = Resources.Load<Texture2D>("InventoryIcons/" + type);
                Icons[type] = icon;
            }

            Color previous = GUI.color;
            Color tint = icon != null ? Color.white : ItemColors.Of(type);
            GUI.color = previous * tint * new Color(brightness, brightness, brightness, 1f);
            GUI.DrawTexture(rect, icon != null ? icon : Texture2D.whiteTexture, ScaleMode.ScaleToFit);
            GUI.color = previous;
        }
    }
}
