namespace ProjectCE.Core.Api
{
    /// <summary>참가 허락을 받으면 오는 방장 주소. Mirror StartClient에 넘긴다.</summary>
    public sealed class JoinRoomResult
    {
        public string Address { get; set; }
        public int Port { get; set; }

        /// <summary>참가표. 방장 PC에 접속할 때 내민다(방장이 로비 API로 확인, 30분 동안 쓸 수 있음).</summary>
        public string Ticket { get; set; }
    }
}