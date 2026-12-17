namespace ProjectCE.Core
{
    /// <summary>
    /// 아웃게임 대기실 START → 섬 접속으로 넘겨주는 상자 (T01·T02).
    ///
    /// 대기실 접속(아웃게임)과 섬 접속(LocalMulti)은 다른 NetworkManager를 쓴다. 그래서 START를 누르면
    /// 아웃게임이 대기실 접속을 닫고 여기에 "방장으로 열기 / 이 주소로 참가"를 적은 뒤 로비 씬을 연다.
    /// 로비 씬이 열리면 섬 접속 쪽이 이걸 읽어 같은 방장 PC에 다시 접속하고, 그 뒤는 지금 로컬 멀티와 같다.
    /// 섬 seed는 <see cref="WorldLaunch.Seed"/>(방장)를 쓴다.
    ///
    /// 기능끼리 직접 참조하지 않으려고 Core에 둔다.
    /// </summary>
    public static class SessionLaunch
    {
        public enum Kind
        {
            None,
            Host,
            Guest,
        }

        /// <summary>할 일. None이면 아웃게임을 거치지 않았다(임시 로비를 직접 씀).</summary>
        public static Kind Role { get; private set; }

        /// <summary>참가자: 방장 주소.</summary>
        public static string Address { get; private set; } = "";

        /// <summary>계정 닉네임. 섬에서 이름표와 자리 정하기에 쓴다.</summary>
        public static string Nickname { get; private set; } = "";

        /// <summary>방 이름(방장).</summary>
        public static string RoomName { get; private set; } = "";

        /// <summary>로비 서버의 방 번호. 방장은 섬에서 참가자의 참가표를 확인할 때, 참가자는 방장이 튕겼을 때 돌아갈 방을 물을 때 쓴다.</summary>
        public static long LobbyRoomId { get; private set; }

        /// <summary>참가자: 로비에서 받은 참가표. 섬 방장에게 접속할 때 낸다.</summary>
        public static string Ticket { get; private set; } = "";

        public static bool Pending => Role != Kind.None;

        /// <summary>아웃게임 씬 이름. 섬에서 로그아웃되어 돌아갈 때 쓴다.</summary>
        public const string OutgameScene = "Outgame";

        /// <summary>
        /// 섬에 있는 동안 로그인이 끊긴 이유(ApiErrorCodes, 예: SESSION_REPLACED). 섬 쪽이 적고 아웃게임이 열릴 때 꺼내 안내한다.
        /// 섬 → 아웃게임 방향이라 <see cref="Clear"/>로는 지우지 않는다.
        /// </summary>
        public static string LoggedOutCode { get; private set; }

        public static void SetLoggedOut(string code) => LoggedOutCode = code;

        /// <summary>로그인이 끊긴 이유를 꺼내고 지운다. 없으면 null.</summary>
        public static string TakeLoggedOut()
        {
            var code = LoggedOutCode;
            LoggedOutCode = null;
            return code;
        }

        /// <summary>
        /// 섬에서 아웃게임 타이틀로 돌아올 때 보여 줄 안내(예: "방장이 방을 닫았어요."). 섬 쪽이 적고 아웃게임이 열릴 때 꺼낸다.
        /// 로그인이 끊긴 경우는 <see cref="LoggedOutCode"/>를 쓴다.
        /// </summary>
        public static string ReturnNotice { get; private set; }

        public static void SetReturnNotice(string text) => ReturnNotice = string.IsNullOrEmpty(text) ? null : text;

        /// <summary>돌아온 이유를 꺼내고 지운다. 없으면 null.</summary>
        public static string TakeReturnNotice()
        {
            var text = ReturnNotice;
            ReturnNotice = null;
            return text;
        }

        public static void SetHost(string roomName, string nickname, long lobbyRoomId = 0)
        {
            Role = Kind.Host;
            Address = "";
            RoomName = roomName ?? "";
            Nickname = nickname ?? "";
            LobbyRoomId = lobbyRoomId;
            Ticket = "";
        }

        public static void SetGuest(string address, string nickname, string ticket = null, long lobbyRoomId = 0)
        {
            Role = Kind.Guest;
            Address = address ?? "";
            RoomName = "";
            Nickname = nickname ?? "";
            LobbyRoomId = lobbyRoomId;
            Ticket = ticket ?? "";
        }

        public static void Clear()
        {
            Role = Kind.None;
            Address = "";
            RoomName = "";
            Nickname = "";
            LobbyRoomId = 0;
            Ticket = "";
        }

#if UNITY_5_3_OR_NEWER
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            Clear();
            LoggedOutCode = null;
            ReturnNotice = null;
        }
#endif
    }
}
