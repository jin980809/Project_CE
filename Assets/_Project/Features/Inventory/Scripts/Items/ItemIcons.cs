using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    internal static class ItemIcons
    {
        private static readonly Dictionary<ResourceType, Texture2D> Icons = new();

        public static void Draw(Rect rect, ResourceType type, float brightness = 1f, Color? wash = null)
        {
            if (!Icons.TryGetValue(type, out var icon))
            {
                icon = CosmeticIcons.Of(type);
                if (icon == null && (Crops.IsCrop(type) || Crops.IsSeed(type) || Crops.IsCaughtAnimal(type)
                    || type is ResourceType.Hoe or ResourceType.Lasso or ResourceType.TroughKit))
                    icon = Resources.Load<Texture2D>("CEFarm/Icons/" + type);
                if (icon == null) icon = Resources.Load<Texture2D>("InventoryIcons/" + type);
                // 종류별 고기의 그림이 아직 없으면 원래 고기 그림을 쓴다.
                if (icon == null) icon = Resources.Load<Texture2D>("InventoryIcons/" + RawMeats.Original(type));
                Icons[type] = icon;
            }

            Color previous = GUI.color;
            Color tint = icon != null ? Color.white : ItemColors.Of(type);
            if (wash.HasValue) tint *= wash.Value;
            GUI.color = previous * tint * new Color(brightness, brightness, brightness, 1f);
            GUI.DrawTexture(rect, icon != null ? icon : Texture2D.whiteTexture, ScaleMode.ScaleToFit);
            GUI.color = previous;
        }
    }
}
