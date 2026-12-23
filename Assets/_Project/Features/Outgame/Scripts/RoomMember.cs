using ProjectCE.Core;

namespace ProjectCE.Features.Outgame
{
    /// <summary>대기실에 있는 사람 한 명. 방장 PC가 Mirror로 모두에게 알려 준다.</summary>
    public sealed class RoomMember
    {
        /// <summary>방장이 매긴 접속 번호(방장 = 0). 선착장에서 누구의 자리인지 구분한다.</summary>
        public int Id { get; }

        public string Nickname { get; }
        public bool Ready { get; }
        public bool IsHost { get; }

        /// <summary>고른 꾸미기 옷.</summary>
        public CharacterLook Look { get; }

        public RoomMember(int id, string nickname, bool ready, bool isHost, CharacterLook look)
        {
            Id = id;
            Nickname = nickname;
            Ready = ready;
            IsHost = isHost;
            Look = look;
        }
    }
}
