namespace ProjectCE.Core.Api
{
    /// <summary>참가 허락을 받으면 오는 방장 주소. Mirror StartClient에 넘긴다.</summary>
    public sealed class JoinRoomResult
    {
        /// <summary>방장의 같은 공유기용 IP.</summary>
        public string Address { get; set; }

        /// <summary>방장의 인터넷용 EOS 주소("eos:..."). 방장이 EOS를 못 쓰면 null. 내 PC가 EOS를 쓸 수 있으면 이쪽으로 접속한다.</summary>
        public string OnlineAddress { get; set; }

        public int Port { get; set; }

        /// <summary>참가표. 방장 PC에 접속할 때 내민다(방장이 로비 API로 확인, 30분 동안 쓸 수 있음).</summary>
        public string Ticket { get; set; }

        /// <summary>방장 월드의 섬 시드. 이미 출발한 방이면 이걸로 선착장에서 섬을 미리 계산한다. 모르면 0.</summary>
        public long Seed { get; set; }
    }
}