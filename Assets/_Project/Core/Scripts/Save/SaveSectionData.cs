using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ProjectCE.Core
{
    /// <summary>저장 파일 안 한 칸의 내용: 칸 형식 버전과 기능이 만든 JSON.</summary>
    public sealed class SaveSectionData
    {
        [JsonProperty("v")]
        public int Version { get; set; }

        [JsonProperty("data")]
        public JToken Data { get; set; }
    }
}
