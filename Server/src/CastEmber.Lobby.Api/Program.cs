using System.Reflection;

var builder = WebApplication.CreateBuilder(args);

// 비밀 값(DB 비밀번호 등)은 저장소 밖 파일에서 읽는다. 공개 저장소라 appsettings.json에는 넣지 않는다.
// 파일 위치는 환경 변수 CE_SECRETS_FILE로 지정하고, 상대 경로면 실행 폴더(ContentRoot) 기준이다.
var secretsFile = Environment.GetEnvironmentVariable("CE_SECRETS_FILE") ?? "server.secret.json";
builder.Configuration.AddJsonFile(
    Path.GetFullPath(secretsFile, builder.Environment.ContentRootPath),
    optional: true,
    reloadOnChange: false);

var app = builder.Build();

var version = Assembly.GetExecutingAssembly()
    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

// 상태 확인용. 클라이언트와 운영자가 "서버가 살아 있는지"를 볼 때 쓴다.
app.MapGet("/health", () => Results.Ok(new HealthResponse("ok", version, DateTimeOffset.UtcNow)));

app.Run();

public record HealthResponse(string Status, string Version, DateTimeOffset ServerTime);

// WebApplicationFactory<Program>로 통합 테스트를 하기 위해 Program을 공개한다.
public partial class Program;
