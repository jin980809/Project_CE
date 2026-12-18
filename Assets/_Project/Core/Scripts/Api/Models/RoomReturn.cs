namespace ProjectCE.Core.Api
{
    /// <summary>섬에서 끊긴 참가자가 "돌아가도 되나요?"를 물었을 때 로비 서버의 답. 방장이 돌아올 때까지 몇 초마다 다시 묻는다.</summary>
    public sealed class RoomReturn
    {
        /// <summary>방장이 방을 닫았다. 기다리지 않는다.</summary>
        public const string Closed = "closed";

        /// <summary>방장 소식이 끊겼다. 기다린다.</summary>
        public const string HostLost = "host_lost";

        /// <summary>방장이 게임을 다시 켜서 같은 월드로 방을 열었지만 아직 출발 전이다. 기다린다.</summary>
        public const string Waiting = "waiting";

        /// <summary>아래 주소와 참가표로 바로 접속한다.</summary>
        public const string Ready = "ready";

        public string State { get; set; }

        /// <summary>지금 방 번호. 방장이 게임을 다시 켰으면 처음 방과 다르다.</summary>
        public long RoomId { get; set; }

        public string Address { get; set; }
        public int Port { get; set; }
        public string OnlineAddress { get; set; }
        public string Ticket { get; set; }
    }
}
