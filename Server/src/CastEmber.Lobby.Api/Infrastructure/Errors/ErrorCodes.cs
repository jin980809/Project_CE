namespace CastEmber.Lobby.Api.Infrastructure.Errors;

/// <summary>
/// 클라이언트와 약속한 실패 코드. 이미 배포한 코드의 이름은 바꾸지 않는다. (클라이언트가 이 값으로 분기한다)
/// </summary>
public static class ErrorCodes
{
    public const string InvalidRequest = "INVALID_REQUEST";
    public const string InternalError = "INTERNAL_ERROR";
    public const string RateLimited = "RATE_LIMITED";

    // 가입·로그인
    public const string LoginIdInvalid = "LOGIN_ID_INVALID";
    public const string LoginIdTaken = "LOGIN_ID_TAKEN";
    public const string PasswordInvalid = "PASSWORD_INVALID";
    public const string LoginFailed = "LOGIN_FAILED";
    public const string RecoveryFailed = "RECOVERY_FAILED";
    public const string PasswordMismatch = "PASSWORD_MISMATCH";

    // 세션
    public const string Unauthorized = "UNAUTHORIZED";
    public const string SessionExpired = "SESSION_EXPIRED";
    /// <summary>다른 곳에서 같은 계정으로 로그인해서 이 세션이 끊겼다.</summary>
    public const string SessionReplaced = "SESSION_REPLACED";

    // 닉네임·외형
    public const string NicknameInvalid = "NICKNAME_INVALID";
    public const string NicknameTaken = "NICKNAME_TAKEN";
    public const string NicknameProfanity = "NICKNAME_PROFANITY";
    public const string AppearanceInvalid = "APPEARANCE_INVALID";
    /// <summary>방을 만들려면 닉네임이 먼저 있어야 한다. (방 목록에 방장 닉네임이 보이므로)</summary>
    public const string NicknameRequired = "NICKNAME_REQUIRED";

    // 방
    public const string RoomNameInvalid = "ROOM_NAME_INVALID";
    public const string RoomNameProfanity = "ROOM_NAME_PROFANITY";
    public const string RoomPasswordInvalid = "ROOM_PASSWORD_INVALID";
    public const string RoomAddressInvalid = "ROOM_ADDRESS_INVALID";
    /// <summary>없는 방, 닫힌 방, 방장 하트비트가 끊긴 방.</summary>
    public const string RoomNotFound = "ROOM_NOT_FOUND";
    public const string RoomPasswordWrong = "ROOM_PASSWORD_WRONG";
    public const string RoomFull = "ROOM_FULL";
    /// <summary>방장만 할 수 있는 요청(하트비트, 닫기)을 다른 사람이 보냈다.</summary>
    public const string RoomNotHost = "ROOM_NOT_HOST";
    /// <summary>참가표가 없거나, 만료됐거나, 다른 방의 것이다. 참가자는 방 목록에서 다시 참가해야 한다.</summary>
    public const string RoomTicketInvalid = "ROOM_TICKET_INVALID";

    // 월드·저장본
    public const string WorldNameInvalid = "WORLD_NAME_INVALID";
    public const string WorldNameProfanity = "WORLD_NAME_PROFANITY";
    /// <summary>한 계정이 가질 수 있는 월드 수(기본 3개)를 넘었다. 기존 월드를 지워야 만들 수 있다.</summary>
    public const string WorldLimitReached = "WORLD_LIMIT_REACHED";
    /// <summary>없는 월드이거나 내 월드가 아니다. (남의 월드가 있는지 알려 주지 않으려고 같은 코드를 쓴다)</summary>
    public const string WorldNotFound = "WORLD_NOT_FOUND";
    /// <summary>저장 칸 이름, 저장 번호·버틴 일수 헤더가 없거나 틀렸다. 또는 gzip이 아니다.</summary>
    public const string SaveInvalid = "SAVE_INVALID";
    public const string SaveTooLarge = "SAVE_TOO_LARGE";
    /// <summary>서버에 있는 저장본보다 저장 번호가 크지 않다. (다른 PC가 더 최근에 올렸음)</summary>
    public const string SaveIndexStale = "SAVE_INDEX_STALE";
    /// <summary>그 칸에 아직 올린 저장본이 없다.</summary>
    public const string SaveNotFound = "SAVE_NOT_FOUND";

    // 기획 수치표
    /// <summary>표를 올릴 수 있는 계정이 아니다. (Tables:EditorAccountIds)</summary>
    public const string TablesNotEditor = "TABLES_NOT_EDITOR";
    /// <summary>엑셀이 아닌 파일, 깨진 zip 등. 표 내용의 오류는 실패가 아니라 검사 결과로 돌려준다.</summary>
    public const string TablesInvalid = "TABLES_INVALID";
    public const string TablesTooLarge = "TABLES_TOO_LARGE";
    public const string TablesNotFound = "TABLES_NOT_FOUND";
    /// <summary>비교해 보는 사이 다른 사람이 배포했다. 다시 비교한 뒤 배포해야 한다.</summary>
    public const string TablesChanged = "TABLES_CHANGED";
}
