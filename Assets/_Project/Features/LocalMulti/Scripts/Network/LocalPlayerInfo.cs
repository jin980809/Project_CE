namespace ProjectCE.Features.LocalMulti
{
    /// <summary>방장 PC가 접속(connection)마다 기억하는 참가자 정보. Mirror의 conn.authenticationData에 넣는다.</summary>
    public sealed class LocalPlayerInfo
    {
        public string Nickname;
        public int Slot;

        /// <summary>이름표 색 번호(PlayerColors).</summary>
        public int Color;

        /// <summary>참가표로 확인한 로비 계정 번호(A1). 방장 자신이거나 같은 공유기 방 손님이면 0.</summary>
        public long AccountId;
    }
}
