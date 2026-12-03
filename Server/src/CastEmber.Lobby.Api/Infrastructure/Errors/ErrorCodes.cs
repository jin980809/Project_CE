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
}
