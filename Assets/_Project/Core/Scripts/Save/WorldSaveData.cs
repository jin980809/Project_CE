using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace ProjectCE.Core
{
    /// <summary>
    /// 저장 파일 하나의 내용. 머리(번호·시드 등)는 저장 시스템이 채우고, Sections는 각 기능(<see cref="ISaveSection"/>)이 채운다.
    /// 파일로는 JSON을 gzip으로 압축해서 둔다(<see cref="WorldSaveFile"/>).
    /// </summary>
    public sealed class WorldSaveData
    {
        /// <summary>파일 형식 버전. 머리 모양을 바꿀 때만 올린다. (칸 안 형식은 칸마다 따로)</summary>
        public const int CurrentFormat = 1;

        [JsonProperty("format")]
        public int Format { get; set; } = CurrentFormat;

        [JsonProperty("worldId")]
        public long WorldId { get; set; }

        /// <summary>저장 번호. 저장할 때마다 커지고 줄지 않는다. 로컬·클라우드 중 큰 쪽이 최신.</summary>
        [JsonProperty("saveIndex")]
        public long SaveIndex { get; set; }

        [JsonProperty("seed")]
        public long Seed { get; set; }

        /// <summary>이 저장본의 섬을 만든 생성기 버전. 지금 버전과 다르면 열지 않는다.</summary>
        [JsonProperty("genVersion")]
        public int GenVersion { get; set; }

        /// <summary>쓴 수치표 버전. 서버 표 배포 전까지는 "builtin".</summary>
        [JsonProperty("tableVersion")]
        public string TableVersion { get; set; } = "builtin";

        [JsonProperty("daysSurvived")]
        public int DaysSurvived { get; set; }

        /// <summary>이 섬에서 탈출에 성공한 적이 있는지. 저장본을 올릴 때 서버에 같이 알린다.</summary>
        [JsonProperty("escaped", DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool Escaped { get; set; }

        [JsonProperty("savedAt")]
        public DateTimeOffset SavedAt { get; set; }

        /// <summary>칸 이름 → 칸 내용. 지금 등록되지 않은 칸도 지우지 않고 그대로 다시 저장한다.</summary>
        [JsonProperty("sections")]
        public Dictionary<string, SaveSectionData> Sections { get; set; } = new Dictionary<string, SaveSectionData>(StringComparer.Ordinal);
    }
}
