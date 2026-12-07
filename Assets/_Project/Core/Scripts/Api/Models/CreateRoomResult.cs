namespace ProjectCE.Core.Api
{
    public sealed class CreateRoomResult
    {
        public long RoomId { get; set; }

        /// <summary>이 간격(초)마다 HeartbeatAsync를 보내야 방 목록에 남는다.</summary>
        public int HeartbeatIntervalSeconds { get; set; }
    }
}