using System;
using System.Collections.Generic;

namespace ProjectCE.Core
{
    /// <summary>
    /// 회수(도끼 우클릭·철거)할 때 돌려줄 것을 만들 때 든 재료로 분해한다(12-18 사용자 결정: 모두 재료로, 전부).
    /// 시설 킷(놓아서 시설이 되는 아이템)은 그 제작법의 재료로 풀고, 재료 중에 또 킷이 있으면 그것도 푼다(망루 → 통나무 묶음 → 목재·밧줄).
    /// 밧줄·그릇처럼 킷이 아닌 재료는 그대로 돌려준다. 제작법이 없는 킷도 그대로 돌려준다.
    /// 제작법은 인벤토리 기능이 가지고 있어서 <see cref="RecipeOf"/>로 넘겨받는다(기능끼리 직접 참조하지 않으려고).
    /// </summary>
    public static class Salvage
    {
        // 킷 안의 킷을 푸는 깊이 한도(제작법이 서로를 가리키는 실수가 있어도 끝나게).
        private const int MaxDepth = 4;

        /// <summary>그 아이템의 제작법: 한 번 만들 때 드는 재료와 나오는 개수. 제작법이 없으면 Costs가 null.</summary>
        public static Func<ResourceType, (IReadOnlyList<ResourceCost> Costs, int Makes)> RecipeOf { private get; set; }

        /// <summary>돌려줄 것들을 재료로 분해해 종류별로 합친다(처음 나온 순서대로).</summary>
        public static List<ResourceCost> Breakdown(IEnumerable<ResourceCost> items)
        {
            var totals = new Dictionary<ResourceType, int>();
            var order = new List<ResourceType>();
            if (items != null)
                foreach (var item in items) Add(item.Type, item.Amount, 0, totals, order);
            var result = new List<ResourceCost>(order.Count);
            foreach (var type in order)
                if (totals[type] > 0) result.Add(new ResourceCost(type, totals[type]));
            return result;
        }

        private static void Add(ResourceType type, int amount, int depth, Dictionary<ResourceType, int> totals, List<ResourceType> order)
        {
            if (amount <= 0) return;
            if (depth < MaxDepth && Facilities.KindFor(type) != FacilityKind.None && RecipeOf != null)
            {
                var (costs, makes) = RecipeOf(type);
                if (costs != null && costs.Count > 0)
                {
                    // 한 번에 여러 개 나오는 제작법이면 한 개 몫만(내림) 돌려준다.
                    makes = Math.Max(1, makes);
                    foreach (var cost in costs) Add(cost.Type, cost.Amount * amount / makes, depth + 1, totals, order);
                    return;
                }
            }
            if (!totals.ContainsKey(type))
            {
                totals[type] = 0;
                order.Add(type);
            }
            totals[type] += amount;
        }
    }
}
