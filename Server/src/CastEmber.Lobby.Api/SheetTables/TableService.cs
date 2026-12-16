using CastEmber.Lobby.Api.Accounts;
using CastEmber.Lobby.Api.Infrastructure.Database;
using CastEmber.Lobby.Api.Infrastructure.Errors;
using Dapper;
using Microsoft.Extensions.Options;
using MySqlConnector;
using ProjectCE.Shared.Tables;

namespace CastEmber.Lobby.Api.SheetTables;

/// <summary>
/// 기획 수치표 버전 관리. (12/16 결정)
/// - 올리기: 엑셀을 Unity와 같은 코드로 검사한다. 오류가 없을 때만 새 버전(배포 전)으로 저장한다.
/// - 배포: 그 버전이 "지금 버전"이 된다. 예전 버전을 배포하면 되돌리기이고, 그보다 새 버전들은 내려간다.
/// - 게임: 자기 빌드의 구조를 모두 갖춘 표 중 가장 새 것을 받는다. 열이 지워진 새 표는 예전 빌드에 주지 않는다.
/// </summary>
public sealed class TableService(DbConnectionFactory db, IOptions<TableOptions> options, AccountService accounts, TimeProvider time)
{
    private const int NoteMaxChars = 200;
    private const string Live = "published_at IS NOT NULL AND withdrawn_at IS NULL";

    // 배포가 겹쳐 "지금 버전" 확인을 건너뛰지 않게 한 번에 하나씩 한다. 서버가 EC2 한 대라 프로세스 안 잠금으로 충분하다.
    private readonly SemaphoreSlim _publishing = new(1, 1);

    private DateTime UtcNow => time.GetUtcNow().UtcDateTime;

    public bool IsEditor(long accountId) => options.Value.EditorAccountIds.Contains(accountId);

    // ---- 게임 ----

    /// <summary>이 구조의 빌드가 읽을 수 있는 가장 새 표. 없으면 null(빌드에 든 표를 쓰면 된다).</summary>
    public async Task<string?> FindForBuildAsync(IReadOnlyList<string> structure, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var releases = await connection.QueryAsync<StructureRow>(
            $"SELECT release_id AS Version, structure AS Structure FROM table_release WHERE {Live} ORDER BY release_id DESC");
        var match = releases.FirstOrDefault(r => SheetTableStructure.IsCompatible(structure, Lines(r.Structure)));
        return match is null ? null : await PackageAsync(connection, match.Version);
    }

    /// <summary>번호로 받기. 참가자가 방장과 같은 표를 쓸 때. 섬을 하는 중에 내려간 버전도 준다.</summary>
    public async Task<string> GetAsync(long version, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        return await PackageAsync(connection, version) ?? throw NotFound();
    }

    private static async Task<string?> PackageAsync(MySqlConnection connection, long version)
    {
        var json = await connection.ExecuteScalarAsync<string?>(
            "SELECT tables_json FROM table_release WHERE release_id = @Version AND published_at IS NOT NULL", new { Version = version });
        return json is null ? null : $$"""{"version":{{version}},"tables":{{json}}}""";
    }

    // ---- 기획자 ----

    public async Task<IReadOnlyList<TableRelease>> ListAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var current = await CurrentVersionAsync(connection);
        var rows = await connection.QueryAsync<ReleaseRow>(
            """
            SELECT release_id AS Version, note AS Note, uploaded_by_name AS UploadedBy, created_at AS CreatedAt,
                   published_by_name AS PublishedBy, published_at AS PublishedAt, withdrawn_at AS WithdrawnAt
            FROM table_release ORDER BY release_id DESC LIMIT 100
            """);
        return rows.Select(r => new TableRelease(r.Version, r.Note, r.UploadedBy, ToUtc(r.CreatedAt), r.PublishedBy,
            r.PublishedAt is { } at ? ToUtc(at) : null,
            r.Version == current ? "current" : r.PublishedAt is null ? "draft" : r.WithdrawnAt is null ? "old" : "withdrawn")).ToList();
    }

    /// <param name="replaceAll">true면 올린 파일만으로 표를 만든다. false면 올리지 않은 파일은 지금 버전의 것을 쓴다.</param>
    public async Task<UploadTablesResponse> UploadAsync(
        long accountId, IFormFileCollection uploads, string? note, bool replaceAll, CancellationToken ct)
    {
        var bundle = new TableBundle(options.Value.MaxUploadBytes);
        foreach (var upload in uploads)
        {
            await using var stream = upload.OpenReadStream();
            await bundle.AddAsync(upload.FileName, stream, ct);
        }

        if (bundle.Files.Count == 0)
        {
            throw new ApiException(400, ErrorCodes.TablesInvalid, "올린 파일 중에 엑셀(.xlsx)이 없습니다.");
        }

        await using var connection = await db.OpenAsync(ct);
        var currentVersion = await CurrentVersionAsync(connection);
        var current = currentVersion is { } v ? await ContentAsync(connection, v) : null;
        if (current is not null && !replaceAll)
        {
            await bundle.FillFromAsync(current.SourceZip, ct);
        }

        var found = new List<TableIssue>();
        var tables = SheetWorkbookSet.Read(
            bundle.Files.Select(f => new KeyValuePair<string, Func<Stream>>(f.Key, () => new MemoryStream(f.Value))), found);
        if (tables.Count == 0)
        {
            found.Add(new TableIssue(true, "전체", 0, null, "추출할 표가 하나도 없습니다."));
        }

        var issues = found.OrderByDescending(i => i.IsError)
            .Select(i => new TableIssueInfo(i.IsError, i.Table, i.Row, i.Column, i.Message)).ToList();
        var files = bundle.Files.Keys.ToList();
        if (found.Any(i => i.IsError))
        {
            return new UploadTablesResponse(null, false, issues, files, null);
        }

        var ordered = tables.OrderBy(t => t.Name, StringComparer.Ordinal).ToList();
        var json = "[" + string.Join(",", ordered.Select(SheetTableJson.Write)) + "]";
        var structure = SheetTableStructure.Describe(ordered);
        var structureText = string.Join('\n', structure);
        if (current is not null && current.TablesJson == json && current.Structure == structureText)
        {
            return new UploadTablesResponse(null, true, issues, files, null);
        }

        var version = await connection.ExecuteScalarAsync<long>(
            """
            INSERT INTO table_release (uploaded_by_id, uploaded_by_name, note, tables_json, structure, source_zip, created_at)
            VALUES (@AccountId, @Name, @Note, @Json, @Structure, @Zip, @Now);
            SELECT LAST_INSERT_ID();
            """,
            new
            {
                AccountId = accountId,
                Name = await NameOfAsync(accountId, ct),
                Note = Clip(note),
                Json = json,
                Structure = structureText,
                Zip = bundle.ToZip(),
                Now = UtcNow,
            });
        var diff = current is null
            ? null
            : TableComparer.Compare(currentVersion!.Value, current.TablesJson, Lines(current.Structure), json, structure);
        return new UploadTablesResponse(version, false, issues, files, diff);
    }

    /// <summary>지금 버전에서 이 버전으로 바꾸면 무엇이 달라지는지. 아직 배포한 것이 없으면 null.</summary>
    public async Task<TableDiff?> DiffAsync(long version, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var target = await ContentAsync(connection, version) ?? throw NotFound();
        if (await CurrentVersionAsync(connection) is not { } currentVersion)
        {
            return null;
        }

        var current = (await ContentAsync(connection, currentVersion))!;
        return TableComparer.Compare(currentVersion, current.TablesJson, Lines(current.Structure), target.TablesJson, Lines(target.Structure));
    }

    public async Task PublishAsync(long accountId, long version, long? expectedCurrent, CancellationToken ct)
    {
        var name = await NameOfAsync(accountId, ct);
        await _publishing.WaitAsync(ct);
        try
        {
            await using var connection = await db.OpenAsync(ct);
            await using var tx = await connection.BeginTransactionAsync(ct);
            if (await CurrentVersionAsync(connection, tx) != expectedCurrent)
            {
                throw new ApiException(409, ErrorCodes.TablesChanged, "그 사이 다른 버전이 배포됐습니다. 바뀐 내용을 다시 확인해 주세요.");
            }

            var now = UtcNow;
            var updated = await connection.ExecuteAsync(
                """
                UPDATE table_release SET published_at = @Now, published_by_name = @Name, withdrawn_at = NULL
                WHERE release_id = @Version
                """,
                new { Now = now, Name = name, Version = version }, tx);
            if (updated == 0)
            {
                throw NotFound();
            }

            await connection.ExecuteAsync(
                $"UPDATE table_release SET withdrawn_at = @Now WHERE release_id > @Version AND {Live}",
                new { Now = now, Version = version }, tx);
            await tx.CommitAsync(ct);
        }
        finally
        {
            _publishing.Release();
        }
    }

    public async Task<byte[]> SourceAsync(long version, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        return (await ContentAsync(connection, version) ?? throw NotFound()).SourceZip;
    }

    private static Task<long?> CurrentVersionAsync(MySqlConnection connection, MySqlTransaction? tx = null) =>
        connection.ExecuteScalarAsync<long?>($"SELECT MAX(release_id) FROM table_release WHERE {Live}", transaction: tx);

    private static Task<ContentRow?> ContentAsync(MySqlConnection connection, long version) =>
        connection.QuerySingleOrDefaultAsync<ContentRow>(
            "SELECT tables_json AS TablesJson, structure AS Structure, source_zip AS SourceZip FROM table_release WHERE release_id = @Version",
            new { Version = version });

    private async Task<string> NameOfAsync(long accountId, CancellationToken ct)
    {
        var profile = await accounts.GetProfileAsync(accountId, ct);
        return profile.Nickname ?? profile.LoginId;
    }

    private static string Clip(string? note)
    {
        var text = (note ?? string.Empty).Trim();
        return text.Length <= NoteMaxChars ? text : text[..NoteMaxChars];
    }

    private static string[] Lines(string structure) => structure.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static DateTimeOffset ToUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static ApiException NotFound() => new(404, ErrorCodes.TablesNotFound, "없는 표 버전입니다.");

    private sealed class StructureRow
    {
        public long Version { get; init; }
        public string Structure { get; init; } = "";
    }

    private sealed class ContentRow
    {
        public string TablesJson { get; init; } = "";
        public string Structure { get; init; } = "";
        public byte[] SourceZip { get; init; } = [];
    }

    private sealed class ReleaseRow
    {
        public long Version { get; init; }
        public string Note { get; init; } = "";
        public string UploadedBy { get; init; } = "";
        public DateTime CreatedAt { get; init; }
        public string? PublishedBy { get; init; }
        public DateTime? PublishedAt { get; init; }
        public DateTime? WithdrawnAt { get; init; }
    }
}
