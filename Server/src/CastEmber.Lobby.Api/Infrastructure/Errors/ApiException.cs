namespace CastEmber.Lobby.Api.Infrastructure.Errors;

/// <summary>
/// 클라이언트에 그대로 알려도 되는 실패. ApiExceptionHandler가 { code, message } JSON으로 바꿔 보낸다.
/// 클라이언트는 message가 아니라 code로 분기한다. (화면 문구는 클라이언트 LANGUAGE 테이블에서 고른다)
/// </summary>
public sealed class ApiException(int statusCode, string code, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;

    public string Code { get; } = code;
}
