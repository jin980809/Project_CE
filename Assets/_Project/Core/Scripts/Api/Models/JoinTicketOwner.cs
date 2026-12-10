namespace ProjectCE.Core.Api
{
    /// <summary>방장이 확인한 참가표의 주인. 방장 PC는 이 계정 번호로 참가자를 구분한다(세이브의 플레이어 칸 등).</summary>
    public sealed class JoinTicketOwner
    {
        public long AccountId { get; set; }
        public string Nickname { get; set; }
    }
}
