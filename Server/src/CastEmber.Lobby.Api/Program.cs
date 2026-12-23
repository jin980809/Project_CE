using System.Reflection;
using System.Threading.RateLimiting;
using CastEmber.Lobby.Api.Accounts;
using CastEmber.Lobby.Api.Infrastructure;
using CastEmber.Lobby.Api.Infrastructure.Database;
using CastEmber.Lobby.Api.Infrastructure.Errors;
using CastEmber.Lobby.Api.Rooms;
using CastEmber.Lobby.Api.SheetTables;
using CastEmber.Lobby.Api.Worlds;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// 비밀 값(DB 비밀번호 등)은 저장소 밖 파일에서 읽는다. 공개 저장소라 appsettings.json에는 넣지 않는다.
// 파일 위치는 환경 변수 CE_SECRETS_FILE로 지정하고, 상대 경로면 실행 폴더(ContentRoot) 기준이다.
var secretsFile = Environment.GetEnvironmentVariable("CE_SECRETS_FILE") ?? "server.secret.json";
builder.Configuration.AddJsonFile(
    Path.GetFullPath(secretsFile, builder.Environment.ContentRootPath),
    optional: true,
    reloadOnChange: false);

builder.Services.Configure<AccountOptions>(builder.Configuration.GetSection(AccountOptions.SectionName));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<DbConnectionFactory>();
builder.Services.AddSingleton<MigrationRunner>();
builder.Services.AddSingleton<ProfanityFilter>();
builder.Services.AddSingleton<AccountService>();
builder.Services.Configure<RoomOptions>(builder.Configuration.GetSection(RoomOptions.SectionName));
builder.Services.AddSingleton<JoinTickets>();
builder.Services.AddSingleton<RoomService>();
builder.Services.Configure<WorldOptions>(builder.Configuration.GetSection(WorldOptions.SectionName));
builder.Services.AddSingleton<ISaveStorage, FileSaveStorage>();
builder.Services.AddSingleton<WorldService>();
builder.Services.Configure<TableOptions>(builder.Configuration.GetSection(TableOptions.SectionName));
builder.Services.AddSingleton<TableService>();
builder.Services.AddHostedService<DailyCleanup>();

builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddRateLimiter(limiter =>
{
    limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    limiter.AddPolicy(AccountEndpoints.AuthRateLimitPolicy, http =>
    {
        var perMinute = http.RequestServices.GetRequiredService<IOptions<AccountOptions>>().Value.AuthRequestsPerMinute;
        return RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1) });
    });
    // 저장본은 수 MB라서 너무 자주 올리고 받지 못하게 한다. (정상 사용은 아침·종료·수동 저장 정도)
    limiter.AddPolicy(WorldEndpoints.SaveRateLimitPolicy, http =>
    {
        var perMinute = http.RequestServices.GetRequiredService<IOptions<WorldOptions>>().Value.SaveRequestsPerMinute;
        return RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1) });
    });
    limiter.AddPolicy(TableEndpoints.RateLimitPolicy, http =>
    {
        var perMinute = http.RequestServices.GetRequiredService<IOptions<TableOptions>>().Value.RequestsPerMinute;
        return RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1) });
    });
    limiter.OnRejected = (context, ct) => new ValueTask(context.HttpContext.Response.WriteAsJsonAsync(
        new ApiError(ErrorCodes.RateLimited, "요청이 너무 많습니다. 잠시 후 다시 시도하세요."), ct));
});

builder.Services.AddOpenApi();

var app = builder.Build();

// "migrate" 인자로 실행하면 DB 테이블만 만들고 끝난다. 배포 스크립트가 서버를 재시작하기 전에 부른다.
//   dotnet CastEmber.Lobby.Api.dll migrate
if (args.Contains("migrate"))
{
    var applied = await app.Services.GetRequiredService<MigrationRunner>().RunAsync();
    app.Logger.LogInformation("마이그레이션 {Count}개를 적용했습니다.", applied);
    return;
}

// 저장 폴더 설정이 빠졌으면 요청을 받기 전에 바로 멈추도록 여기서 미리 만든다.
app.Services.GetRequiredService<ISaveStorage>();

app.UseExceptionHandler();
app.UseRateLimiter();

// API 문서. 클라이언트 팀이 브라우저에서 /scalar 로 보고 바로 호출해 볼 수 있다.
// 주소 목록만 보여 주고 비밀 값은 없으므로 운영 서버에서도 켜 둔다.
app.MapOpenApi();
app.MapScalarApiReference();

var version = Assembly.GetExecutingAssembly()
    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

// 상태 확인용. 클라이언트와 운영자가 "서버가 살아 있는지"를 볼 때 쓴다.
app.MapGet("/health", () => Results.Ok(new HealthResponse("ok", version, DateTimeOffset.UtcNow)))
    .WithTags("Health");

app.MapAccountEndpoints();
app.MapRoomEndpoints();
app.MapWorldEndpoints();
app.MapTableEndpoints();

app.Run();

public record HealthResponse(string Status, string Version, DateTimeOffset ServerTime);

// WebApplicationFactory<Program>로 통합 테스트를 하기 위해 Program을 공개한다.
public partial class Program;
