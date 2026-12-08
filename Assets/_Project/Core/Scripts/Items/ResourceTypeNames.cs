using System.Collections.Generic;
using System.Text;

namespace ProjectCE.Core
{
    /// <summary>재료 이름과 "나무 2, 돌 4" 같은 표시 문자열을 만듭니다. 이름·겹침 같은 값은 items.json(ItemDatabase)에서 읽습니다.</summary>
    public static class ResourceTypeNames
    {
        /// <summary>표시 이름. items.json의 name 칸을 읽습니다.</summary>
        public static string Korean(ResourceType type) => ItemDatabase.Find(type)?.Name ?? type.ToString();

        /// <summary>채집으로 얻는 기본 재료인지(나무·돌·천·풀잎). 왼쪽 위 재료 표시에 씁니다.</summary>
        public static bool IsMaterial(ResourceType type) => type <= ResourceType.Herb;

        /// <summary>한 칸에 하나만 들어가는 도구·장비인지. items.json의 category가 tool·equipment인 것.</summary>
        public static bool IsTool(ResourceType type)
        {
            var def = ItemDatabase.Find(type);
            return def != null && (def.Category == ItemCategory.Tool || def.Category == ItemCategory.Equipment);
        }

        /// <summary>한 칸에 몇 개까지 쌓이는지. items.json의 stack 칸이고, 0이면 가방·상자 기본값(normal)을 씁니다.</summary>
        public static int StackLimit(ResourceType type, int normal)
        {
            var def = ItemDatabase.Find(type);
            return def != null && def.Stack > 0 ? def.Stack : normal;
        }

        /// <summary>퀵슬롯(1~5)에 넣어 손에 드는 것(items.json의 hold 칸). 횃불은 F로 따로 꺼내므로 넣지 않습니다.
        /// 방패는 칸에 넣지 않고, 칼을 들 때 가방에 있으면 왼손에 같이 듭니다(칼+방패 한 칸).</summary>
        public static bool IsHoldable(ResourceType type) => ItemDatabase.Find(type)?.Hold ?? false;

        public static string Format(IReadOnlyList<ResourceCost> costs)
        {
            if (costs == null || costs.Count == 0) return "재료 없음";
            var builder = new StringBuilder();
            foreach (var cost in costs)
            {
                if (cost.Amount <= 0) continue;
                if (builder.Length > 0) builder.Append(", ");
                builder.Append(Korean(cost.Type)).Append(' ').Append(cost.Amount);
            }
            return builder.Length > 0 ? builder.ToString() : "재료 없음";
        }
    }
}
