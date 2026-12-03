using System.Collections.Generic;
using System.Text;

namespace ProjectCE.Core
{
    /// <summary>재료 이름과 "나무 2, 돌 4" 같은 표시 문자열을 만듭니다.</summary>
    public static class ResourceTypeNames
    {
        public static string Korean(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.Wood: return "나무";
                case ResourceType.Stone: return "돌";
                case ResourceType.Cloth: return "천";
                case ResourceType.Herb: return "풀잎";
                default: return type.ToString();
            }
        }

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
