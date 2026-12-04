namespace CastEmber.Lobby.Api.Infrastructure.Errors;

/// <summary>모든 실패 응답의 본문 형식.</summary>
public sealed record ApiError(string Code, string Message);
