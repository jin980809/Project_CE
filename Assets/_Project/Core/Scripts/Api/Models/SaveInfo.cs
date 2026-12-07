using System;

namespace ProjectCE.Core.Api
{
    /// <summary>클라우드에 올라간 저장본 한 칸의 정보. (파일 내용은 없음)</summary>
    public sealed class SaveInfo
    {
        /// <summary>저장 번호. 저장할 때마다 1씩 커진다. 로컬 저장 번호와 비교해서 어느 쪽이 최신인지 정한다.</summary>
        public long SaveIndex { get; set; }
        public long SizeBytes { get; set; }

        /// <summary>gzip 파일의 SHA-256 (소문자 16진수 64글자).</summary>
        public string Sha256 { get; set; }
        public int DaysSurvived { get; set; }
        public DateTimeOffset SavedAt { get; set; }
    }
}