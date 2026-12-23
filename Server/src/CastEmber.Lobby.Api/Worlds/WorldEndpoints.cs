using CastEmber.Lobby.Api.Accounts;
using CastEmber.Lobby.Api.Infrastructure.Errors;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace CastEmber.Lobby.Api.Worlds;

/// <summary>
/// 월드 API 주소 목록. 모두 로그인이 필요하고, 내 월드에만 쓸 수 있다.
/// </summary>
public static class WorldEndpoints
{
    public const string SaveRateLimitPolicy = "save";

    // 저장본 정보를 실어 보내는 헤더. 파일 본문이 gzip 바이트라서 JSON 대신 헤더를 쓴다.
    public const string SaveIndexHeader = "X-Save-Index";
    public const string DaysSurvivedHeader = "X-Days-Survived";
    public const string Sha256Header = "X-Save-Sha256";
    public const string GenVersionHeader = "X-Gen-Version";
    public const string EscapedHeader = "X-Escaped";

    public static void MapWorldEndpoints(this IEndpointRouteBuilder app)
    {
        var worlds = app.MapGroup("/api/v1/worlds")
            .WithTags("Worlds")
            .AddEndpointFilter(AccountEndpoints.RequireSessionAsync)
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status401Unauthorized, typeof(ApiError), ["application/json"]));

        worlds.MapGet("/", async (HttpContext http, WorldService service, CancellationToken ct) =>
                Results.Ok(await service.ListAsync(AccountEndpoints.AccountId(http), ct)))
            .WithSummary("내 월드 목록 (만든 순). 저장본 번호를 로컬 저장본과 비교해 어느 쪽을 쓸지 정한다.")
            .Produces<IReadOnlyList<WorldSummary>>();

        worlds.MapPost("/", async (CreateWorldRequest request, HttpContext http, WorldService service, CancellationToken ct) =>
                Results.Created("/api/v1/worlds", await service.CreateAsync(AccountEndpoints.AccountId(http), request, ct)))
            .WithSummary("월드 만들기. 계정당 3개까지. 섬 시드는 서버가 정해서 돌려준다.")
            .Produces<WorldSummary>(StatusCodes.Status201Created)
            .Produces<ApiError>(StatusCodes.Status400BadRequest)
            .Produces<ApiError>(StatusCodes.Status409Conflict);

        worlds.MapDelete("/{worldId:long}", async (long worldId, HttpContext http, WorldService service, CancellationToken ct) =>
            {
                await service.DeleteAsync(AccountEndpoints.AccountId(http), worldId, ct);
                return Results.NoContent();
            })
            .WithSummary("월드 삭제 (주인만). 클라우드 저장본도 지워지고, 이 월드로 열린 방은 닫힌다. 되돌릴 수 없다.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ApiError>(StatusCodes.Status404NotFound);

        worlds.MapPut("/{worldId:long}/saves/{slot}", async (
                long worldId,
                string slot,
                [FromHeader(Name = SaveIndexHeader)] long? saveIndex,
                [FromHeader(Name = DaysSurvivedHeader)] int? daysSurvived,
                [FromHeader(Name = GenVersionHeader)] int? genVersion,
                [FromHeader(Name = EscapedHeader)] bool? escaped,
                HttpContext http,
                WorldService service,
                IOptions<WorldOptions> options,
                CancellationToken ct) =>
            {
                // 서버 기본 본문 제한(약 30MB)보다 큰 저장본도 받도록 이 주소만 제한을 설정값으로 바꾼다.
                var bodyLimit = http.Features.Get<IHttpMaxRequestBodySizeFeature>();
                if (bodyLimit is { IsReadOnly: false })
                {
                    bodyLimit.MaxRequestBodySize = options.Value.MaxSaveBytes + 1;
                }

                var info = await service.UploadAsync(AccountEndpoints.AccountId(http), worldId, slot, saveIndex, daysSurvived, genVersion, escaped ?? false,
                    http.Request.ContentLength, http.Request.Body, ct);
                return Results.Ok(info);
            })
            .RequireRateLimiting(SaveRateLimitPolicy)
            .Accepts<Stream>("application/gzip", "application/octet-stream")
            .WithSummary("저장본 올리기 (주인만). 본문 = gzip 압축한 저장 파일. slot = latest 또는 morning(아침 저장, latest도 같이 갱신). "
                + "헤더 X-Save-Index(서버 번호보다 커야 함), X-Days-Survived, X-Gen-Version(섬 생성기 버전) 필요. X-Escaped: true면 탈출한 섬으로 남긴다(선택).")
            .Produces<SaveInfo>()
            .Produces<ApiError>(StatusCodes.Status400BadRequest)
            .Produces<ApiError>(StatusCodes.Status404NotFound)
            .Produces<ApiError>(StatusCodes.Status409Conflict)
            .Produces<ApiError>(StatusCodes.Status413PayloadTooLarge);

        worlds.MapGet("/{worldId:long}/saves/{slot}", async (long worldId, string slot, HttpContext http, WorldService service, CancellationToken ct) =>
            {
                var download = await service.DownloadAsync(AccountEndpoints.AccountId(http), worldId, slot, ct);
                http.Response.Headers[SaveIndexHeader] = download.Info.SaveIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);
                http.Response.Headers[DaysSurvivedHeader] = download.Info.DaysSurvived.ToString(System.Globalization.CultureInfo.InvariantCulture);
                http.Response.Headers[Sha256Header] = download.Info.Sha256;
                return Results.Stream(download.Content, "application/gzip");
            })
            .RequireRateLimiting(SaveRateLimitPolicy)
            .WithSummary("저장본 받기 (주인만). 응답 = gzip 파일. 헤더 X-Save-Index, X-Days-Survived, X-Save-Sha256(받은 파일과 비교).")
            .Produces(StatusCodes.Status200OK, contentType: "application/gzip")
            .Produces<ApiError>(StatusCodes.Status404NotFound);
    }
}
