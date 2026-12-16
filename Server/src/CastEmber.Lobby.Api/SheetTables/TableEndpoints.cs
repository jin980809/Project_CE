using System.Reflection;
using CastEmber.Lobby.Api.Accounts;
using CastEmber.Lobby.Api.Infrastructure.Errors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace CastEmber.Lobby.Api.SheetTables;

/// <summary>
/// 기획 수치표 주소 목록. 게임이 받는 주소는 로그인 전에도 쓰고(게임을 켤 때 받음),
/// 올리고 배포하는 주소는 로그인 + 설정에 적힌 계정만 쓸 수 있다.
/// </summary>
public static class TableEndpoints
{
    public const string RateLimitPolicy = "tables";

    private const int MaxStructureLines = 20000;

    public static void MapTableEndpoints(this IEndpointRouteBuilder app)
    {
        MapPage(app);

        var tables = app.MapGroup("/api/v1/tables").WithTags("Tables").RequireRateLimiting(RateLimitPolicy);

        tables.MapPost("/current", async (FindTablesRequest request, TableService service, CancellationToken ct) =>
            {
                if (request.Structure is not { Count: > 0 and <= MaxStructureLines } structure)
                {
                    throw new ApiException(400, ErrorCodes.InvalidRequest, "structure가 필요합니다.");
                }

                var package = await service.FindForBuildAsync(structure, ct);
                return package is null ? Results.NoContent() : Results.Text(package, "application/json");
            })
            .WithSummary("이 빌드가 읽을 수 있는 가장 새 표. { version, tables: [...] }. 없으면 204이고 빌드에 든 표를 쓴다. 로그인 필요 없음.")
            .Produces(StatusCodes.Status200OK, contentType: "application/json")
            .Produces(StatusCodes.Status204NoContent);

        tables.MapGet("/versions/{version:long}", async (long version, TableService service, CancellationToken ct) =>
                Results.Text(await service.GetAsync(version, ct), "application/json"))
            .WithSummary("번호로 표 받기. 참가자가 방장과 같은 표를 쓸 때. 로그인 필요 없음.")
            .Produces(StatusCodes.Status200OK, contentType: "application/json")
            .Produces<ApiError>(StatusCodes.Status404NotFound);

        var admin = app.MapGroup("/api/v1/tables/admin")
            .WithTags("Tables")
            .RequireRateLimiting(RateLimitPolicy)
            .AddEndpointFilter(AccountEndpoints.RequireSessionAsync)
            .AddEndpointFilter(RequireEditorAsync)
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status401Unauthorized, typeof(ApiError), ["application/json"]))
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status403Forbidden, typeof(ApiError), ["application/json"]));

        admin.MapGet("/versions", async (TableService service, CancellationToken ct) => Results.Ok(await service.ListAsync(ct)))
            .WithSummary("올린 버전 목록 (최근 100개).")
            .Produces<IReadOnlyList<TableRelease>>();

        // 파일을 매개변수로 받으면 쿠키용 위조 방지 토큰을 요구한다. 여기는 Bearer 토큰만 쓰므로 폼을 직접 읽는다.
        admin.MapPost("/versions", async (HttpContext http, TableService service, IOptions<TableOptions> options, CancellationToken ct) =>
            {
                if (!http.Request.HasFormContentType)
                {
                    throw new ApiException(400, ErrorCodes.InvalidRequest, "파일을 multipart/form-data로 보내야 합니다.");
                }

                if (http.Request.ContentLength > options.Value.MaxUploadBytes + 1024 * 1024)
                {
                    throw new ApiException(413, ErrorCodes.TablesTooLarge, "엑셀 파일이 너무 큽니다.");
                }

                var form = await http.Request.ReadFormAsync(ct);
                return Results.Ok(await service.UploadAsync(
                    AccountEndpoints.AccountId(http), form.Files, form["note"], form["replaceAll"] == "true", ct));
            })
            .WithSummary("엑셀 올리기(multipart: files 여러 개, note, replaceAll). 검사 결과와 지금 버전과의 차이를 돌려준다. 배포는 되지 않는다.")
            .Accepts<IFormFileCollection>("multipart/form-data")
            .Produces<UploadTablesResponse>()
            .Produces<ApiError>(StatusCodes.Status400BadRequest)
            .Produces<ApiError>(StatusCodes.Status413PayloadTooLarge);

        admin.MapGet("/versions/{version:long}/diff", async (long version, TableService service, CancellationToken ct) =>
                Results.Json(await service.DiffAsync(version, ct)))
            .WithSummary("지금 버전을 이 버전으로 바꾸면 달라지는 것. 배포한 것이 없으면 null.")
            .Produces<TableDiff>()
            .Produces<ApiError>(StatusCodes.Status404NotFound);

        admin.MapPost("/versions/{version:long}/publish", async (
                long version, [FromBody] PublishTablesRequest request, HttpContext http, TableService service, CancellationToken ct) =>
            {
                await service.PublishAsync(AccountEndpoints.AccountId(http), version, request.ExpectedCurrent, ct);
                return Results.NoContent();
            })
            .WithSummary("이 버전을 배포. 예전 버전이면 되돌리기.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ApiError>(StatusCodes.Status404NotFound)
            .Produces<ApiError>(StatusCodes.Status409Conflict);

        admin.MapGet("/versions/{version:long}/source", async (long version, TableService service, CancellationToken ct) =>
                Results.File(await service.SourceAsync(version, ct), "application/zip", $"tables-v{version}.zip"))
            .WithSummary("그 버전의 엑셀 원본 묶음(zip).")
            .Produces(StatusCodes.Status200OK, contentType: "application/zip")
            .Produces<ApiError>(StatusCodes.Status404NotFound);
    }

    private static async ValueTask<object?> RequireEditorAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var accountId = AccountEndpoints.AccountId(context.HttpContext);
        if (!context.HttpContext.RequestServices.GetRequiredService<TableService>().IsEditor(accountId))
        {
            throw new ApiException(403, ErrorCodes.TablesNotEditor,
                $"이 계정은 표를 올릴 권한이 없습니다. 서버 담당자에게 계정 번호 {accountId}번을 알려 주세요.");
        }

        return await next(context);
    }

    // 업로드 페이지. 파일은 실행 파일 안에 들어 있다(csproj의 tables-page/).
    private static void MapPage(IEndpointRouteBuilder app)
    {
        foreach (var (path, file, type) in new[]
                 {
                     ("/tables", "index.html", "text/html; charset=utf-8"),
                     ("/tables/app.css", "app.css", "text/css; charset=utf-8"),
                     ("/tables/app.js", "app.js", "text/javascript; charset=utf-8"),
                 })
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("tables-page/" + file)!;
            using var reader = new StreamReader(stream);
            var content = reader.ReadToEnd();
            app.MapGet(path, (HttpContext http) =>
            {
                // 시트에서 온 글자가 화면에서 코드로 실행되거나, 다른 사이트 안에 이 페이지가 끼워지지 않게 한다.
                http.Response.Headers.ContentSecurityPolicy = "default-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
                http.Response.Headers.XContentTypeOptions = "nosniff";
                http.Response.Headers.CacheControl = "no-cache";
                return Results.Text(content, type);
            }).ExcludeFromDescription();
        }
    }
}
