using Microsoft.AspNetCore.Diagnostics;

namespace CastEmber.Lobby.Api.Infrastructure.Errors;

/// <summary>
/// 처리되지 않은 예외를 { code, message } JSON으로 바꾼다.
/// 예상하지 못한 예외는 내부 내용을 숨기고 INTERNAL_ERROR만 보낸다.
/// </summary>
public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, error) = exception switch
        {
            ApiException api => (api.StatusCode, new ApiError(api.Code, api.Message)),
            // JSON 형식이 틀렸거나 본문이 없는 요청
            BadHttpRequestException bad => (bad.StatusCode, new ApiError(ErrorCodes.InvalidRequest, "요청 형식이 올바르지 않습니다.")),
            _ => (StatusCodes.Status500InternalServerError, new ApiError(ErrorCodes.InternalError, "서버 오류가 발생했습니다.")),
        };

        if (status >= 500)
        {
            logger.LogError(exception, "처리되지 않은 예외: {Path}", httpContext.Request.Path);
        }

        httpContext.Response.StatusCode = status;
        await httpContext.Response.WriteAsJsonAsync(error, cancellationToken);
        return true;
    }
}
