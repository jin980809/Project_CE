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
    
        // ---- 섬 상태 (LocalWorldSync) ----
        // From은 보낸 사람 자리 번호(LocalSession.Slot). 방장이 접속 정보로 채워서 다시 보내므로 참가자가 속일 수 없다.

        /// <summary>방장 → 모두: 섬 시계. 1초마다.</summary>
        public struct ClockSync : NetworkMessage
        {
            public int Day;
            public float Time;
        }

        /// <summary>누가 채집물을 캤다. 참가자 → 방장 → 모두.</summary>
        public struct NodeHarvested : NetworkMessage
        {
            public int NodeId;
            public int From;
        }

        /// <summary>방장 → 늦게 들어온 사람: 지금 숨어 있는 채집물과 다시 나타날 때까지 남은 시간.</summary>
        public struct NodeSnapshot : NetworkMessage
        {
            public int[] NodeIds;
            public float[] Remaining;
        }

        /// <summary>바닥 아이템이 생겼다. 만든 PC → 방장 → 모두.</summary>
        public struct ItemSpawned : NetworkMessage
        {
            public long Id;
            public int Type;
            public int Amount;
            public UnityEngine.Vector3 Position;
            public UnityEngine.Vector3 Velocity;
            public int From;
        }

        /// <summary>이 아이템을 줍고 싶다. 참가자 → 방장. 방장은 먼저 온 한 사람에게만 ItemTaken을 보낸다.</summary>
        public struct ItemClaim : NetworkMessage
        {
            public long Id;
        }

        /// <summary>방장 → 모두: By가 이 아이템을 가져갔다. By 본인은 줍고, 나머지는 지운다.</summary>
        public struct ItemTaken : NetworkMessage
        {
            public long Id;
            public int By;
        }

        /// <summary>방장 → 늦게 들어온 사람: 지금 바닥에 있는 아이템.</summary>
        public struct ItemSnapshot : NetworkMessage
        {
            public long[] Ids;
            public int[] Types;
            public int[] Amounts;
            public UnityEngine.Vector3[] Positions;
        }
    }
}
