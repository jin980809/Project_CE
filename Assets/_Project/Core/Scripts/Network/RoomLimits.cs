namespace ProjectCE.Core
{
    /// <summary>방 인원 규칙. 대기실과 섬이 같은 값을 쓰게 한곳에 둔다.</summary>
    public static class RoomLimits
    {
        /// <summary>한 방 최대 인원(방장 포함). 서버 RoomOptions.MaxPlayers와 같아야 한다. 서버가 더 작으면 방장의 하트비트가 거절된다.</summary>
        public const int MaxPlayers = 6;
    }
}
