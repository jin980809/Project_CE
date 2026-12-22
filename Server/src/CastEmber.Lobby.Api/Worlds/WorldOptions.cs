namespace CastEmber.Lobby.Api.Worlds;

/// <summary>
/// 월드 규칙 중 기획·운영이 바꿀 수 있는 값. appsettings.json의 "World" 구역에서 읽는다.
/// </summary>
public sealed class WorldOptions
{
    public const string SectionName = "World";

    /// <summary>한 계정이 가질 수 있는 월드 수. (기획 결정 12/03)</summary>
    public int MaxWorldsPerAccount { get; set; } = 3;

    /// <summary>
    /// 새 월드에 줄 섬 시드. 당분간 모든 월드가 같은 섬(본 게임 씬 Island.unity와 같은 12345)을 쓴다. (12/08 결정)
    /// 0으로 두면 월드마다 무작위 시드(1~999,999,999)를 준다.
    /// </summary>
    public long FixedSeed { get; set; } = 12345;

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

    /// <summary>올리다 만 저장 파일(서버가 꺼져 남은 임시 파일)을 지우기까지의 시간. 1보다 작게 적어도 1시간은 남긴다.</summary>
    public int AbandonedUploadHours { get; set; } = 24;
}
