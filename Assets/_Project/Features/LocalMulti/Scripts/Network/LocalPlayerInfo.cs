namespace ProjectCE.Features.LocalMulti
{
    /// <summary>방장 PC가 접속(connection)마다 기억하는 참가자 정보. Mirror의 conn.authenticationData에 넣는다.</summary>
    public sealed class LocalPlayerInfo
    {
        public string Nickname;
        public int Slot;
    }
}
