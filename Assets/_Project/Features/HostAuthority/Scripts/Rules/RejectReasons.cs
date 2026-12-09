namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 방장이 요청을 거절한 이유 코드. 참가자 화면 안내와 Console 로그에 쓴다.
    /// 메시지로 오가므로 이미 쓰는 값은 바꾸지 않고, 새 이유는 추가만 한다.
    /// </summary>
    public static class RejectReasons
    {
        /// <summary>방장이 이 참가자의 가방을 아직 모른다. (접속 직후, 가방 보고 전)</summary>
        public const string BagUnknown = "BAG_UNKNOWN";

        /// <summary>없는 칸 번호.</summary>
        public const string BadSlot = "BAD_SLOT";

        /// <summary>개수가 0 이하.</summary>
        public const string BadAmount = "BAD_AMOUNT";

        /// <summary>그 칸이 비어 있다.</summary>
        public const string SlotEmpty = "SLOT_EMPTY";

        /// <summary>그 칸에 요청한 만큼 없다.</summary>
        public const string NotEnough = "NOT_ENOUGH";

        /// <summary>플레이어 위치에서 너무 멀다.</summary>
        public const string TooFar = "TOO_FAR";

        /// <summary>값이 숫자가 아니거나(NaN 등) 말이 안 된다.</summary>
        public const string BadValue = "BAD_VALUE";
    }
}
