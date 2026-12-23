namespace ProjectCE.Core
{
    /// <summary>선착장(대기실)에 있는 사람 한 명.</summary>
    public sealed class DockPerson
    {
        /// <summary>방장이 매긴 접속 번호.</summary>
        public int Id { get; }

        public string Nickname { get; }
        public bool IsMe { get; }
        public bool IsHost { get; }
        public bool Ready { get; }
        public CharacterLook Look { get; }

        public DockPerson(int id, string nickname, bool isMe, bool isHost, bool ready, CharacterLook look)
        {
            Id = id;
            Nickname = nickname;
            IsMe = isMe;
            IsHost = isHost;
            Ready = ready;
            Look = look;
        }
    }
}
