using System;

namespace ProjectCE.Core.Api
{
    /// <summary>내 월드 목록의 한 줄.</summary>
    public sealed class WorldSummary
    {
        public long WorldId { get; set; }
        public string Name { get; set; }

        /// <summary>섬 시드. 월드를 만들 때 서버가 정한다. 이 시드로 기본 섬을 만든다.</summary>
        public long Seed { get; set; }

        /// <summary>마지막 저장본을 만든 섬 생성기 버전. 0이면 저장본 없음. 내 생성기 버전과 다르면 열지 않는다.</summary>
        public int GenVersion { get; set; }

        public int DaysSurvived { get; set; }
        /// <summary>이 섬에서 탈출에 성공한 적이 있는지. 저장본을 올릴 때 서버에 남는다.</summary>
        public bool Escaped { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        /// <summary>가장 최근 저장본. 아직 올린 적 없으면 null.</summary>
        public SaveInfo Latest { get; set; }

        /// <summary>그날 아침 저장본 (롤백용). 아직 올린 적 없으면 null.</summary>
        public SaveInfo Morning { get; set; }
    }
}