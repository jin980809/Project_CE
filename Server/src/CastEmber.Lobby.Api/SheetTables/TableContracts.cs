namespace CastEmber.Lobby.Api.SheetTables;

/// <param name="Structure">이 빌드의 코드가 기대하는 표·열 목록(SheetTableStructure). 이것을 모두 갖춘 가장 새 표를 받는다.</param>
public sealed record FindTablesRequest(IReadOnlyList<string>? Structure);

/// <param name="Note">목록에 보이는 메모. 없으면 빈 글자.</param>
/// <param name="State">draft(배포 안 함) | current(지금 쓰는 버전) | old(지난 버전) | withdrawn(되돌려서 내린 버전)</param>
public sealed record TableRelease(
    long Version, string Note, string UploadedBy, DateTimeOffset UploadedAt, string? PublishedBy, DateTimeOffset? PublishedAt, string State);

public sealed record TableIssueInfo(bool IsError, string Table, int Row, string? Column, string Message);

/// <param name="Kind">added | removed | changed</param>
/// <param name="Label">그 행을 알아볼 이름(Key, Name 같은 첫 글자 칸). 없으면 null.</param>
public sealed record TableChange(string Table, long Id, string? Label, string Kind, string? Column, string? Before, string? After);

/// <param name="Changes">바뀐 것. 많으면 앞부분만 담는다(전체 수는 TotalChanges).</param>
/// <param name="AddedStructure">새로 생긴 표·열·설정 Key. 게임에서 쓰려면 개발자가 코드를 만들어야 한다.</param>
/// <param name="RemovedStructure">없어지거나 종류가 바뀐 표·열·설정 Key. 하나라도 있으면 예전 빌드는 이 표를 받지 않는다.</param>
public sealed record TableDiff(
    long? BaseVersion, IReadOnlyList<TableChange> Changes, int TotalChanges,
    IReadOnlyList<string> AddedStructure, IReadOnlyList<string> RemovedStructure);

/// <param name="Version">새로 만들어진 버전. 오류가 있거나 바뀐 것이 없으면 null.</param>
/// <param name="Files">검사에 쓴 엑셀 파일(올리지 않아 지금 버전에서 채운 것 포함).</param>
public sealed record UploadTablesResponse(
    long? Version, bool Unchanged, IReadOnlyList<TableIssueInfo> Issues, IReadOnlyList<string> Files, TableDiff? Diff);

/// <param name="ExpectedCurrent">화면에서 비교해 본 "지금 버전". 그 사이 다른 사람이 배포했으면 409. 아직 배포한 것이 없으면 null.</param>
public sealed record PublishTablesRequest(long? ExpectedCurrent);
