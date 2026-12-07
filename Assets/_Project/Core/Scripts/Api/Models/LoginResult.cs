using System;

namespace ProjectCE.Core.Api
{
    public sealed class LoginResult
    {
        /// <summary>세션 토큰. LobbyApi가 알아서 보관하고 이후 요청에 붙이므로 직접 쓸 일은 없다.</summary>
        public string Token { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public AccountProfile Account { get; set; }
    }
}