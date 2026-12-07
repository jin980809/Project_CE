namespace ProjectCE.Core.Api
{
    /// <summary>참가 허락을 받으면 오는 방장 주소. Mirror StartClient에 넘긴다.</summary>
    public sealed class JoinRoomResult
    {
        public string Address { get; set; }
        public int Port { get; set; }
    }
}