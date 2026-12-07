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

        /// <summary>방장이 출발한 방(진행 중). false면 대기실에서 출발을 기다리는 중. 둘 다 빈자리가 있으면 참가할 수 있다.</summary>
        public bool InProgress { get; set; }
    }
}