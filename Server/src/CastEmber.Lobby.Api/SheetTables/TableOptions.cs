namespace CastEmber.Lobby.Api.SheetTables;

/// <summary>기획 수치표 업로드·배포 설정. "Tables" 구역에서 읽는다.</summary>
public sealed class TableOptions
{
    public const string SectionName = "Tables";

    /// <summary>
    /// 표를 올리고 배포할 수 있는 계정 번호. 비밀 파일(server.secret.json)에 적는다. 비어 있으면 아무도 못 올린다.
    /// 아이디로 적지 않는 이유: 계정을 지우면 같은 아이디를 다른 사람이 다시 만들 수 있다.
    /// </summary>
    public long[] EditorAccountIds { get; set; } = [];

    /// <summary>엑셀 묶음 최대 크기(압축을 푼 xlsx 파일들의 합). 12/16 기준 전체가 약 360KB.</summary>
    public long MaxUploadBytes { get; set; } = 8L * 1024 * 1024;

    /// <summary>표 주소들의 요청 수 제한 (IP당 1분).</summary>
    public int RequestsPerMinute { get; set; } = 120;
}
