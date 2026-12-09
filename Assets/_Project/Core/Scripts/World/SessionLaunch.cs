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

        public static bool Pending => Role != Kind.None;

        public static void SetHost(string roomName, string nickname)
        {
            Role = Kind.Host;
            Address = "";
            RoomName = roomName ?? "";
            Nickname = nickname ?? "";
        }

        public static void SetGuest(string address, string nickname)
        {
            Role = Kind.Guest;
            Address = address ?? "";
            RoomName = "";
            Nickname = nickname ?? "";
        }

        public static void Clear()
        {
            Role = Kind.None;
            Address = "";
            RoomName = "";
            Nickname = "";
        }

#if UNITY_5_3_OR_NEWER
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => Clear();
#endif
    }
}
