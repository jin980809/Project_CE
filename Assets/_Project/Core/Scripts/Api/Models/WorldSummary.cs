using System;

namespace ProjectCE.Core.Api
{
    /// <summary>내 월드 목록의 한 줄.</summary>
    public sealed class WorldSummary
    {
        public long WorldId { get; set; }
        public string Name { get; set; }
        public int DaysSurvived { get; set; }
        public DateTimeOffset CreatedAt { get; set; }

        /// <summary>가장 최근 저장본. 아직 올린 적 없으면 null.</summary>
        public SaveInfo Latest { get; set; }

        /// <summary>그날 아침 저장본 (롤백용). 아직 올린 적 없으면 null.</summary>
        public SaveInfo Morning { get; set; }
    }
}