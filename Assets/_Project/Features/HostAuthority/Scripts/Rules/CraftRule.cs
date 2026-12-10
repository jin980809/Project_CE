using System;
using System.Collections.Generic;
using ProjectCE.Core;

namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// C8 제작 판정. 참가자가 "이 레시피 만들게"라고 하면, 방장 사본 가방에 재료가 다 있는지 본다.
    /// 예: 사본에 나무 1개인데 나무 4개짜리 작업대 키트 → 거절(NOT_ENOUGH).
    /// 작업대 레시피는 작업대가 손 닿는 곳에 있어야 한다(거리는 부른 쪽이 재서 넘긴다).
    /// </summary>
    public static class CraftRule
    {
        /// <param name="needsBench">작업대에서만 만드는 레시피인지.</param>
        /// <param name="benchDistance">그 사람과 가장 가까운 작업대 사이 거리(m). 작업대가 없으면 무한대.</param>
        public static Verdict Check(HostPlayer player, IReadOnlyList<ResourceCost> costs, bool needsBench, float benchDistance)
        {
            if (player == null || !player.BagKnown) return Verdict.Deny(RejectReasons.BagUnknown);
            if (costs == null) return Verdict.Deny(RejectReasons.BadRecipe);
            foreach (var cost in costs)
                if (cost.Amount > 0 && player.Bag.Count(cost.Type) < cost.Amount) return Verdict.Deny(RejectReasons.NotEnough);
            if (needsBench && !(benchDistance <= ReachRule.Workbench)) return Verdict.Deny(RejectReasons.NoWorkbench);
            return Verdict.Allow;
        }

        /// <summary>허락된 제작의 재료를 사본에서 뺀다. 참가자 PC(PlayerInventory.TrySpend)처럼 뒤 칸부터 뺀다.</summary>
        public static void Apply(HostPlayer player, IReadOnlyList<ResourceCost> costs)
        {
            if (player == null) throw new ArgumentNullException(nameof(player));
            var bag = player.Bag;
            foreach (var cost in costs)
            {
                int left = cost.Amount;
                for (int i = bag.SlotCount - 1; i >= 0 && left > 0; i--)
                    if (!bag.IsEmpty(i) && bag.TypeAt(i) == cost.Type) left -= bag.TakeFrom(i, left);
            }
        }
    }
}
