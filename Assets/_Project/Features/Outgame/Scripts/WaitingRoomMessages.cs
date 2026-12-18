using Mirror;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 대기실에서 Mirror로 주고받는 메시지. 대기실 상태(누가 있나, 준비했나, 출발했나)는 방장 PC가 들고 있고, 바뀔 때마다 모두에게 보낸다.
    /// 로비 서버(EC2)는 이 상태를 모른다.
    /// </summary>
    public static class WaitingRoomMessages
    {
        /// <summary>참가자 → 방장: 접속하면 한 번 보내는 내 닉네임, 참가표(방장이 내 지도를 찾을 때 누구인지 확인), 고른 옷(CharacterLook.Pack).</summary>
        public struct Hello : NetworkMessage
        {
            public string Nickname;
            public string Ticket;
            public string Look;
        }

        /// <summary>참가자 → 방장: 대기실에서 옷을 갈아입었다(CharacterLook.Pack).</summary>
        public struct SetLook : NetworkMessage
        {
            public string Look;
        }

        /// <summary>참가자 → 방장: 준비 / 준비 취소.</summary>
        public struct SetReady : NetworkMessage
        {
            public bool Ready;
        }

        /// <summary>방장 → 참가자 한 명: 이 섬에서 그 사람이 밝힌 지도(<see cref="WaitingMap"/>). 다른 사람 것은 보내지 않는다.</summary>
        public struct MyMap : NetworkMessage
        {
            public byte State;
            public long Seed;
            public int GenVersion;
            public byte[] Revealed;
        }

        /// <summary>방장 → 모두: 대기실 상태 전체. (배열은 같은 순서로 한 사람씩)</summary>
        public struct RoomState : NetworkMessage
        {
            public string[] Nicknames;
            public bool[] Ready;
            public bool[] IsHost;
            public string[] Looks;
            public bool Started;
        }
    }
}
