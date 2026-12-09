using System;

namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// B6 바닥에 버리기 판정. 참가자가 "N번 칸에서 M개 버릴게"라고 하면, 방장 사본 가방에 진짜 있는지 본다.
    /// 예: 사본에 철 3개인데 999개 버리기 → 거절(NOT_ENOUGH).
    /// </summary>
    public static class DropRule
    {
        /// <summary>플레이어 위치에서 버린 물건이 생길 수 있는 최대 거리(m). 손 앞·던지는 시작점 여유를 둔 값.</summary>
        public const float MaxDistance = 3f;

        /// <param name="distanceFromPlayer">버릴 위치와 방장이 아는 그 플레이어 위치 사이 거리(m). 모르면 0.</param>
        public static Verdict Check(HostPlayer player, int slot, int amount, float distanceFromPlayer)
        {
            if (player == null || !player.BagKnown) return Verdict.Deny(RejectReasons.BagUnknown);
            var bag = player.Bag;
            if (!bag.InRange(slot)) return Verdict.Deny(RejectReasons.BadSlot);
            if (amount <= 0) return Verdict.Deny(RejectReasons.BadAmount);
            if (bag.IsEmpty(slot)) return Verdict.Deny(RejectReasons.SlotEmpty);
            if (amount > bag.CountAt(slot)) return Verdict.Deny(RejectReasons.NotEnough);
            if (float.IsNaN(distanceFromPlayer) || float.IsInfinity(distanceFromPlayer)) return Verdict.Deny(RejectReasons.BadValue);
            if (distanceFromPlayer > MaxDistance) return Verdict.Deny(RejectReasons.TooFar);
            return Verdict.Allow;
        }

        /// <summary>허락된 버리기를 사본에 적용한다. 뺀 개수를 돌려준다.</summary>
        public static int Apply(HostPlayer player, int slot, int amount)
        {
            if (player == null) throw new ArgumentNullException(nameof(player));
            return player.Bag.TakeFrom(slot, amount);
        }
    }
}
