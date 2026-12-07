using Mirror;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>로컬 멀티에서 주고받는 메시지 모음. Mirror Weaver가 직렬화 코드를 만든다.</summary>
    public static class LocalMultiMessages
    {
        // ---- 방 찾기 (UDP 브로드캐스트, LocalRoomDiscovery) ----

        /// <summary>참가자 → 같은 공유기의 모든 PC: "열린 방 있어요?"</summary>
        public struct RoomQuery : NetworkMessage
        {
            public int Protocol;
        }

        /// <summary>방장 → 참가자: 방 정보. 버전이 다르거나 다 찬 방은 답하지 않는다.</summary>
        public struct RoomInfo : NetworkMessage
        {
            public long ServerId;
            public string RoomName;
            public string HostNickname;
            public int Players;
            public int MaxPlayers;
            public ushort Port;
        }

        // ---- 접속 인증 (LocalAuthenticator) ----

        /// <summary>참가자 → 방장: 접속 직후 내 닉네임과 버전.</summary>
        public struct JoinRequest : NetworkMessage
        {
            public string Nickname;
            public int Protocol;
            public int GenVersion;
        }

        /// <summary>방장 → 참가자: 받아 줬는지, 섬 시드와 자리 번호. 거절이면 Reason에 문구.</summary>
        public struct JoinReply : NetworkMessage
        {
            public bool Accepted;
            public string Reason;
            public ulong Seed;
            public int Slot;
            public string Nickname;
            public string RoomName;
        }
    }
}
