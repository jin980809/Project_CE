using Mirror;
using UnityEngine;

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

        /// <summary>모두 → 방장: 선착장에서 내가 선 자리(초당 약 10번, 잃어버려도 되는 채널). Order가 작은 것은 늦게 온 옛것이라 버린다.</summary>
        public struct Pose : NetworkMessage
        {
            public uint Order;
            public Vector3 Position;
            public float Yaw;
            public byte Motion;
            /// <summary>섬 준비 진행률(0~100).</summary>
            public byte Prep;
            /// <summary>선착장에서 손에 든 것(DockPose.Flags).</summary>
            public byte Flags;
        }

        /// <summary>방장 → 모두: 그 사람(접속 번호)의 자리.</summary>
        public struct PoseOf : NetworkMessage
        {
            public int Id;
            public Pose Pose;
        }

        /// <summary>모두 → 방장: 선착장에서 함께 쓰는 것에 대한 부탁(<see cref="ProjectCE.Core.DockAsk"/>).</summary>
        public struct TeamAsk : NetworkMessage
        {
            public byte What;
            public int Number;
            public Vector3 Foot;
            public Vector3 Top;
            public Vector3 Landing;
            public Vector3 Front;
        }

        /// <summary>방장 → 한 사람: 선착장의 공동 상태 전체(<see cref="ProjectCE.Core.DockTeamView"/>). 산 것과 돌아온 사다리는 받는 사람 것이다.</summary>
        public struct TeamState : NetworkMessage
        {
            public int[] LadderIds;
            /// <summary>사다리마다 네 개씩: 발, 꼭대기, 올라설 자리, 앞 방향.</summary>
            public Vector3[] LadderPoints;
            public bool Made;
            public bool Top;
            public int Money;
            public int[] Bought;
            public int Returned;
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
            /// <summary>받는 사람 자신의 접속 번호.</summary>
            public int You;
            public int[] Ids;
            public string[] Nicknames;
            public bool[] Ready;
            public bool[] IsHost;
            public string[] Looks;
            public bool Started;
        }
    }
}
