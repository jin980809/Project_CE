using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>퀵슬롯·가방·장비·보관 상자 칸 맨 아래의 얇은 내구도 막대(OnGUI). 새것이거나 닳지 않는 것은 그리지 않습니다.</summary>
    public static class DurabilityBar
    {
        private static readonly Color Back = new Color(0, 0, 0, .55f);
        private static readonly Color Good = new Color(.45f, .8f, .4f), Worn = new Color(.95f, .75f, .3f), Bad = new Color(.92f, .33f, .27f);

        /// <summary>곧 부서지는 도구의 퀵슬롯 그림에 입히는 빨강(GDD 7-3).</summary>
        public static readonly Color LowTint = new Color(1f, .32f, .26f);

        /// <summary>남은 내구도가 시트 DurabilityWarnRate(만분율, 기본 10%) 이하인지.</summary>
        public static bool Low(ResourceType type, int durability)
        {
            int max = ItemDurability.Max(type);
            if (max <= 0 || durability <= 0) return false;
            return durability * 10000L <= (long)max * (GameTables.ConfigOrNull("DurabilityWarnRate") ?? 1000);
        }

        public static void Draw(Rect slot, ResourceType type, int durability, float scale)
        {
            if (Event.current.type != EventType.Repaint) return;
            int max = ItemDurability.Max(type);
            if (max <= 0 || durability <= 0 || durability >= max) return;
            float left = durability / (float)max;
            var bar = new Rect(slot.x + 3 * scale, slot.yMax - 4 * scale, slot.width - 6 * scale, 3 * scale);
            Fill(bar, Back);
            Fill(new Rect(bar.x, bar.y, bar.width * left, bar.height), left > .5f ? Good : left > .2f ? Worn : Bad);
        }

        /// <summary>"내구도 37 / 100". 닳지 않는 것이면 null.</summary>
        public static string Text(ResourceType type, int durability)
        {
            int max = ItemDurability.Max(type);
            return max > 0 ? "내구도 " + ItemDurability.Normalize(type, durability) + " / " + max + (ItemDurability.ByDay(type) ? "일" : "") : null;
        }

        private static void Fill(Rect rect, Color color)
        {
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
