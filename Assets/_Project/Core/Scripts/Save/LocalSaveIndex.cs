using Newtonsoft.Json;

namespace ProjectCE.Core
{
    /// <summary>
    /// 로컬 저장 폴더의 index.json. 저장 파일을 열지 않고도 번호를 비교하려고 따로 둔다. 0 = 없음.
    /// </summary>
    public sealed class LocalSaveIndex
    {
        [JsonProperty("latest")]
        public long Latest { get; set; }

        [JsonProperty("morning")]
        public long Morning { get; set; }

        /// <summary>latest.sav를 만든 섬 생성기 버전.</summary>
        [JsonProperty("genVersion")]
        public int GenVersion { get; set; }

        /// <summary>클라우드에 올린(또는 받아 온) 번호. 로컬 번호보다 작으면 아직 못 올린 것.</summary>
        [JsonProperty("uploadedLatest")]
        public long UploadedLatest { get; set; }

        [JsonProperty("uploadedMorning")]
        public long UploadedMorning { get; set; }

        /// <summary>지금까지 본 가장 큰 번호(로컬·클라우드 모두). 다음 저장은 이것 + 1. 되감기 뒤에도 줄지 않는다.</summary>
        [JsonProperty("highest")]
        public long Highest { get; set; }
    }
}
