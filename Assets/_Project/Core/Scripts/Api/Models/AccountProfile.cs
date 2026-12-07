using Newtonsoft.Json.Linq;

namespace ProjectCE.Core.Api
{
    /// <summary>내 계정 정보. Nickname이 null이면 닉네임 설정 화면으로 보낸다.</summary>
    public sealed class AccountProfile
    {
        public long AccountId { get; set; }
        public string LoginId { get; set; }
        public string Nickname { get; set; }

        /// <summary>외형 JSON. 저장한 적 없으면 null. <c>Appearance?.ToObject&lt;내외형클래스&gt;()</c>로 읽는다.</summary>
        public JToken Appearance { get; set; }

        public bool HasNickname => !string.IsNullOrEmpty(Nickname);
    }
}