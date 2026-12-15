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

        /// <summary>방장 섬에 그 대상이 없다(이미 누가 회수·채집함, 또는 번호가 틀림).</summary>
        public const string NotFound = "NOT_FOUND";

        /// <summary>위에 다른 부품이 올라가 있어 먼저 그것부터 회수해야 한다.</summary>
        public const string HasDependents = "HAS_DEPENDENTS";

        /// <summary>없는 레시피.</summary>
        public const string BadRecipe = "BAD_RECIPE";

        /// <summary>작업대 레시피인데 가까이에 작업대가 없다.</summary>
        public const string NoWorkbench = "NO_WORKBENCH";

        /// <summary>이미 다 캔 채집물.</summary>
        public const string Depleted = "DEPLETED";

        /// <summary>같은 일을 너무 빨리 반복했다(공격 간격 등).</summary>
        public const string TooFast = "TOO_FAST";

        /// <summary>그 공격에 맞는 무기(창·활)가 가방에 없다.</summary>
        public const string NoWeapon = "NO_WEAPON";

        /// <summary>누가 타고 있다(뗏목).</summary>
        public const string Occupied = "OCCUPIED";

        /// <summary>화면 안내용 짧은 문구.</summary>
        public static string Korean(string reason)
        {
            switch (reason)
            {
                case TooFar: return "너무 멀어요";
                case Occupied: return "누가 타고 있어요";
                case NotFound: return "이미 없어요";
                case HasDependents: return "위에 연결된 부품을 먼저 회수하세요";
                case NotEnough: return "재료가 모자라요";
                case NoWorkbench: return "작업대 가까이에서 만들 수 있어요";
                case BagUnknown: return "방장이 아직 가방을 확인하는 중이에요. 잠시 뒤 다시 해 보세요";
                default: return "방장이 허락하지 않았어요";
            }
        }
    }
}
