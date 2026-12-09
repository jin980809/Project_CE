namespace ProjectCE.Core.Api
{
    /// <summary>
    /// 서버가 돌려주는 실패 코드 목록. 서버의 ErrorCodes와 같은 값이다. (서버에서 이름을 바꾸지 않기로 약속한 값)
    /// <c>catch (ApiException e) when (e.Code == ApiErrorCodes.WorldLimitReached)</c> 처럼 쓴다.
    /// </summary>
    public static class ApiErrorCodes
    {
        // ---- 클라이언트에서만 만드는 코드 ----

        /// <summary>서버에 닿지 못했다. (인터넷 끊김, 서버 꺼짐, 시간 초과)</summary>
        public const string NetworkError = "NETWORK_ERROR";
        /// <summary>서버 응답을 읽지 못했다. (서버와 클라이언트 버전이 안 맞을 때 등)</summary>
        public const string BadResponse = "BAD_RESPONSE";

        // ---- 공통 ----
        public const string InvalidRequest = "INVALID_REQUEST";
        public const string InternalError = "INTERNAL_ERROR";
        /// <summary>너무 자주 요청했다. 잠시 뒤 다시 시도.</summary>
        public const string RateLimited = "RATE_LIMITED";

        // ---- 가입·로그인 ----
        public const string LoginIdInvalid = "LOGIN_ID_INVALID";
        public const string LoginIdTaken = "LOGIN_ID_TAKEN";
        public const string PasswordInvalid = "PASSWORD_INVALID";
        /// <summary>아이디나 비밀번호가 틀렸다. (어느 쪽이 틀렸는지는 알려 주지 않는다)</summary>
        public const string LoginFailed = "LOGIN_FAILED";
        public const string RecoveryFailed = "RECOVERY_FAILED";
        public const string PasswordMismatch = "PASSWORD_MISMATCH";

        // ---- 세션 (이 셋이 오면 로그인 화면으로 돌아간다. LobbyApi.SessionLost 이벤트도 같이 온다) ----
        public const string Unauthorized = "UNAUTHORIZED";
        public const string SessionExpired = "SESSION_EXPIRED";
        /// <summary>다른 곳에서 같은 계정으로 로그인해서 이 세션이 끊겼다.</summary>
        public const string SessionReplaced = "SESSION_REPLACED";

        // ---- 닉네임·외형 ----
        public const string NicknameInvalid = "NICKNAME_INVALID";
        public const string NicknameTaken = "NICKNAME_TAKEN";
        public const string NicknameProfanity = "NICKNAME_PROFANITY";
        public const string AppearanceInvalid = "APPEARANCE_INVALID";
        /// <summary>방을 만들려면 닉네임이 먼저 있어야 한다.</summary>
        public const string NicknameRequired = "NICKNAME_REQUIRED";

        // ---- 방 ----
        public const string RoomNameInvalid = "ROOM_NAME_INVALID";
        public const string RoomNameProfanity = "ROOM_NAME_PROFANITY";
        public const string RoomPasswordInvalid = "ROOM_PASSWORD_INVALID";
        public const string RoomAddressInvalid = "ROOM_ADDRESS_INVALID";
        /// <summary>없는 방, 닫힌 방, 방장 연결이 끊긴 방.</summary>
        public const string RoomNotFound = "ROOM_NOT_FOUND";
        public const string RoomPasswordWrong = "ROOM_PASSWORD_WRONG";
        public const string RoomFull = "ROOM_FULL";
        /// <summary>방장만 할 수 있는 요청(하트비트, 닫기)을 다른 사람이 보냈다.</summary>
        public const string RoomNotHost = "ROOM_NOT_HOST";
        /// <summary>참가표가 없거나, 만료됐거나, 다른 방의 것이다. 방 목록에서 다시 참가해야 한다.</summary>
        public const string RoomTicketInvalid = "ROOM_TICKET_INVALID";

        // ---- 월드·저장본 ----
        public const string WorldNameInvalid = "WORLD_NAME_INVALID";
        public const string WorldNameProfanity = "WORLD_NAME_PROFANITY";
        /// <summary>월드를 더 만들 수 없다. (계정당 3개) 기존 월드를 지워야 한다.</summary>
        public const string WorldLimitReached = "WORLD_LIMIT_REACHED";
        public const string WorldNotFound = "WORLD_NOT_FOUND";
        public const string SaveInvalid = "SAVE_INVALID";
        public const string SaveTooLarge = "SAVE_TOO_LARGE";
        /// <summary>서버에 더 최근 저장본이 있다. (다른 PC에서 더 나중에 올렸음)</summary>
        public const string SaveIndexStale = "SAVE_INDEX_STALE";
        /// <summary>그 칸에 아직 올린 저장본이 없다.</summary>
        public const string SaveNotFound = "SAVE_NOT_FOUND";

        /// <summary>다시 로그인해야 하는 코드인지.</summary>
        public static bool IsSessionLost(string code) =>
            code == Unauthorized || code == SessionExpired || code == SessionReplaced;
    }
}
