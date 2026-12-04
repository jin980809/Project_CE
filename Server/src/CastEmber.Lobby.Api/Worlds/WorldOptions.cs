namespace CastEmber.Lobby.Api.Worlds;

/// <summary>
/// 월드 규칙 중 기획·운영이 바꿀 수 있는 값. appsettings.json의 "World" 구역에서 읽는다.
/// </summary>
public sealed class WorldOptions
{
    public const string SectionName = "World";

    /// <summary>한 계정이 가질 수 있는 월드 수. (기획 결정 12/03)</summary>
    public int MaxWorldsPerAccount { get; set; } = 3;

    /// <summary>월드 이름 최대 글자 수.</summary>
    public int NameMaxChars { get; set; } = 24;

    /// <summary>
    /// 저장 파일을 둘 폴더. 상대 경로면 실행 폴더(ContentRoot) 기준이다.
    /// 운영 서버는 배포 때 통째로 바뀌는 /opt/ce/api 밖(/var/lib/ce/saves)을 써야 한다. (ce-api.service에서 지정)
    /// 비워 두면 개발 환경에서만 "saves"를 쓰고, 그 밖의 환경에서는 서버가 시작하지 않는다.
    /// </summary>
    public string? SaveRoot { get; set; }

    /// <summary>저장 파일(gzip) 최대 크기. 후반 압축본 예상 5MB의 여유를 둔 값. (12/04 합의)</summary>
    public long MaxSaveBytes { get; set; } = 50L * 1024 * 1024;

    /// <summary>저장본 올리기·받기 요청 수 제한 (IP당 1분).</summary>
    public int SaveRequestsPerMinute { get; set; } = 30;
}
