using System;

namespace ProjectCE.Core.Api
{
    /// <summary>방 목록의 한 줄.</summary>
    public sealed class RoomSummary
    {
        public long RoomId { get; set; }
        public string Name { get; set; }
        public string HostNickname { get; set; }
        public int CurrentPlayers { get; set; }
        public int MaxPlayers { get; set; }
        public int DaysSurvived { get; set; }

        /// <summary>비밀번호가 걸린 방.</summary>
        public bool Locked { get; set; }

        /// <summary>내가 전에 이 월드에서 플레이한 적이 있다.</summary>
        public bool Joined { get; set; }
        public DateTimeOffset? LastPlayedAt { get; set; }
    }
}