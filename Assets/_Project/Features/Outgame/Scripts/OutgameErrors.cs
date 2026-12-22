namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 아웃게임에서만 생기는 실패 코드. 서버 실패 코드(<see cref="ProjectCE.Core.Api.ApiErrorCodes"/>)와 같은 자리(<see cref="OutgameFlow.ErrorCode"/>)에 들어간다.
    /// </summary>
    public static class OutgameErrors
    {
        /// <summary>방장 PC에서 Mirror 호스트를 켜지 못했다. (포트가 이미 쓰이는 중 등)</summary>
        public const string HostStartFailed = "HOST_START_FAILED";

        /// <summary>방장에게 접속하지 못했거나 연결이 끊겼다. (방장 종료, 방화벽, 주소 오류)</summary>
        public const string Disconnected = "DISCONNECTED";

        /// <summary>회원가입에서 비밀번호와 비밀번호 확인이 다르다.</summary>
        public const string PasswordMismatch = "PASSWORD_MISMATCH";

        /// <summary>닉네임 바꾸기에서 지금 닉네임과 같은 닉네임을 넣었다.</summary>
        public const string NicknameSame = "NICKNAME_SAME";

        /// <summary>입력값이 비어 있다. (서버에 보내기 전에 막음)</summary>
        public const string InputRequired = "INPUT_REQUIRED";

        /// <summary>
        /// 이 월드를 열 수 없다. (섬 생성기 버전이 다름, 저장본이 깨짐 등) 자세한 이유는 Console에 남는다.
        /// </summary>
        public const string WorldCannotOpen = "WORLD_CANNOT_OPEN";

        /// <summary>빌드에 서버 설정 파일(Config/client.secret.json)이 없어 로그인할 서버를 모른다.</summary>
        public const string ServerConfigMissing = "SERVER_CONFIG_MISSING";

        /// <summary>예상하지 못한 오류. Console에 자세한 내용이 남는다.</summary>
        public const string Unknown = "UNKNOWN";
    }
}
