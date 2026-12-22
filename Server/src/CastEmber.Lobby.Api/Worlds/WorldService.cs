using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using CastEmber.Lobby.Api.Accounts;
using CastEmber.Lobby.Api.Infrastructure.Database;
using CastEmber.Lobby.Api.Infrastructure.Errors;
using Dapper;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace CastEmber.Lobby.Api.Worlds;

/// <summary>
/// 월드(섬)와 클라우드 저장본. 게임 진행은 방장 PC가 하고, 서버는 월드 목록과 저장 파일 보관만 한다.
///
/// 저장 규칙 (12/03~12/04 결정)
/// - 클라우드에 올리는 때: 아침 자동 저장, 방장 종료, 수동 저장 버튼.
/// - 칸은 latest(가장 최근)와 morning(그날 아침) 두 개. 아침 저장은 두 칸을 모두 갱신한다.
/// - 저장 번호는 올라가기만 한다. 서버의 latest 번호보다 큰 번호만 받는다. 롤백도 새 번호로 저장한다.
/// - 저장 파일은 월드 주인만 올리고 받는다. 참가자는 저장 파일 없이 Mirror로만 받는다.
/// - 섬 시드는 월드를 만들 때 서버가 정한다(당분간 고정 시드, WorldOptions.FixedSeed). 섬 생성기 버전은 저장본을 올릴 때 같이 기록한다. (12/08)
/// </summary>
public sealed class WorldService(
    DbConnectionFactory db,
    IOptions<WorldOptions> options,
    ProfanityFilter profanity,
    ISaveStorage storage,
    TimeProvider time)
{
    // 같은 월드의 업로드·삭제가 겹치지 않게 월드마다 잠근다. 서버가 EC2 한 대라 프로세스 안 잠금으로 충분하다.
    // (월드 수가 계정당 3개로 적어서 잠금 객체를 지우지 않고 둔다)
    private readonly ConcurrentDictionary<long, SemaphoreSlim> _locks = new();

    private WorldOptions Options => options.Value;

    private DateTime UtcNow => time.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<WorldSummary>> ListAsync(long accountId, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<WorldRow>(
            WorldSelect + " WHERE w.owner_account_id = @AccountId ORDER BY w.created_at",
            new { AccountId = accountId });
        return rows.Select(ToSummary).ToList();
    }

    public async Task<WorldSummary> CreateAsync(long accountId, CreateWorldRequest request, CancellationToken ct)
    {
        var name = (request.Name ?? string.Empty).Trim().Normalize(NormalizationForm.FormC);
        if (name.Length == 0 || name.Length > Options.NameMaxChars || name.Any(char.IsControl))
        {
            throw new ApiException(400, ErrorCodes.WorldNameInvalid, $"월드 이름은 1~{Options.NameMaxChars}글자여야 합니다.");
        }

        if (profanity.Contains(name))
        {
            throw new ApiException(400, ErrorCodes.WorldNameProfanity, "사용할 수 없는 단어가 들어 있습니다.");
        }

        await using var connection = await db.OpenAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);

        // 동시에 두 번 눌러도 4개째가 생기지 않도록, 개수를 세기 전에 내 계정 행을 잠근다.
        await connection.ExecuteAsync("SELECT account_id FROM account WHERE account_id = @AccountId FOR UPDATE", new { AccountId = accountId }, tx);
        var count = await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM world WHERE owner_account_id = @AccountId", new { AccountId = accountId }, tx);
        if (count >= Options.MaxWorldsPerAccount)
        {
            throw new ApiException(409, ErrorCodes.WorldLimitReached, $"월드는 {Options.MaxWorldsPerAccount}개까지 만들 수 있습니다.");
        }

        var now = UtcNow;
        var seed = NewSeed();
        var worldId = await connection.ExecuteScalarAsync<long>(
            """
            INSERT INTO world (owner_account_id, name, seed, gen_version, days_survived, created_at)
            VALUES (@AccountId, @Name, @Seed, 0, 0, @Now);
            SELECT LAST_INSERT_ID();
            """,
            new { AccountId = accountId, Name = name, Seed = seed, Now = now },
            tx);
        await tx.CommitAsync(ct);

        return new WorldSummary(worldId, name, seed, GenVersion: 0, DaysSurvived: 0, ToUtc(now), Latest: null, Morning: null, Escaped: false);
    }

    public async Task DeleteAsync(long accountId, long worldId, CancellationToken ct)
    {
        var gate = Lock(worldId);
        await gate.WaitAsync(ct);
        try
        {
            await using var connection = await db.OpenAsync(ct);
            await using var tx = await connection.BeginTransactionAsync(ct);
            await RequireOwnedAsync(connection, accountId, worldId, tx);
            await DeleteRowsAsync(connection, tx, [worldId]);
            await tx.CommitAsync(ct);
        }
        finally
        {
            gate.Release();
        }

        // DB를 먼저 지운다. 파일 삭제가 실패해도 아무도 그 파일을 찾을 수 없고, 같은 번호의 월드는 다시 생기지 않는다.
        storage.DeleteWorld(worldId);
    }

    /// <summary>
    /// 저장본 올리기. 순서: 번호 미리 확인 → 임시 파일로 받기 → (잠금) 다시 확인 → 파일 교체 → DB 갱신.
    /// </summary>
    public async Task<SaveInfo> UploadAsync(
        long accountId, long worldId, string? slotName, long? saveIndex, int? daysSurvived, int? genVersion, bool escaped,
        long? contentLength, Stream body, CancellationToken ct)
    {
        if (!SaveSlotNames.TryParse(slotName, out var slot))
        {
            throw new ApiException(400, ErrorCodes.SaveInvalid, "저장 칸은 latest 또는 morning이어야 합니다.");
        }

        if (saveIndex is not { } index || index < 1 || daysSurvived is not { } days || days < 0 || genVersion is not { } gen || gen < 1)
        {
            throw new ApiException(400, ErrorCodes.SaveInvalid, "X-Save-Index(1 이상), X-Days-Survived(0 이상), X-Gen-Version(1 이상) 헤더가 필요합니다.");
        }

        if (contentLength > Options.MaxSaveBytes)
        {
            throw new ApiException(413, ErrorCodes.SaveTooLarge, $"저장 파일은 {Options.MaxSaveBytes / (1024 * 1024)}MB 이하여야 합니다.");
        }

        // 파일을 다 받기 전에 번호부터 본다. 이미 더 새 저장본이 있으면 수 MB를 받을 필요가 없다.
        await using (var connection = await db.OpenAsync(ct))
        {
            await RequireOwnedAsync(connection, accountId, worldId);
            await RequireNewerAsync(connection, worldId, index);
        }

        var staged = await storage.StageAsync(worldId, body, Options.MaxSaveBytes, ct);
        var gate = Lock(worldId);
        try
        {
            await gate.WaitAsync(ct);
        }
        catch
        {
            storage.Discard(staged);
            throw;
        }

        try
        {
            await using var connection = await db.OpenAsync(ct);
            // 받는 동안 다른 업로드가 먼저 끝났거나 월드가 지워졌을 수 있어서 다시 확인한다.
            await RequireOwnedAsync(connection, accountId, worldId);
            await RequireNewerAsync(connection, worldId, index);

            // 아침 저장은 그 시점의 가장 최근 상태이기도 하므로 latest도 같이 바꾼다.
            SaveSlot[] slots = slot == SaveSlot.Morning ? [SaveSlot.Morning, SaveSlot.Latest] : [SaveSlot.Latest];
            await storage.CommitAsync(staged, slots, ct);

            var now = UtcNow;
            await using var tx = await connection.BeginTransactionAsync(ct);
            foreach (var s in slots)
            {
                await connection.ExecuteAsync(
                    """
                    INSERT INTO world_save (world_id, slot, save_index, size_bytes, sha256, days_survived, saved_at)
                    VALUES (@WorldId, @Slot, @Index, @Size, @Sha256, @Days, @Now)
                    ON DUPLICATE KEY UPDATE save_index = VALUES(save_index), size_bytes = VALUES(size_bytes),
                        sha256 = VALUES(sha256), days_survived = VALUES(days_survived), saved_at = VALUES(saved_at)
                    """,
                    new { WorldId = worldId, Slot = s.ToName(), Index = index, Size = staged.SizeBytes, staged.Sha256, Days = days, Now = now },
                    tx);
            }

            await connection.ExecuteAsync(
                """
                UPDATE world SET days_survived = @Days, gen_version = @Gen, escaped_at = IF(@Escaped, COALESCE(escaped_at, @Now), escaped_at)
                WHERE world_id = @WorldId
                """,
                new { Days = days, Gen = gen, Escaped = escaped, Now = now, WorldId = worldId },
                tx);
            await tx.CommitAsync(ct);

            return new SaveInfo(index, staged.SizeBytes, staged.Sha256, days, ToUtc(now));
        }
        finally
        {
            gate.Release();
            // 교체에 성공했으면 임시 파일은 이미 없다. 실패했을 때만 실제로 지워진다.
            storage.Discard(staged);
        }
    }

    public async Task<SaveDownload> DownloadAsync(long accountId, long worldId, string? slotName, CancellationToken ct)
    {
        if (!SaveSlotNames.TryParse(slotName, out var slot))
        {
            throw new ApiException(400, ErrorCodes.SaveInvalid, "저장 칸은 latest 또는 morning이어야 합니다.");
        }

        var gate = Lock(worldId);
        await gate.WaitAsync(ct);
        try
        {
            // 파일을 여는 순간까지만 잠근다. 열린 파일은 그 뒤에 새 저장본으로 바뀌어도 끝까지 읽을 수 있다.
            await using var connection = await db.OpenAsync(ct);
            await RequireOwnedAsync(connection, accountId, worldId);
            var row = await connection.QuerySingleOrDefaultAsync<SaveRow>(
                """
                SELECT save_index AS SaveIndex, size_bytes AS SizeBytes, sha256 AS Sha256,
                       days_survived AS DaysSurvived, saved_at AS SavedAt
                FROM world_save WHERE world_id = @WorldId AND slot = @Slot
                """,
                new { WorldId = worldId, Slot = slot.ToName() });
            var content = row is null ? null : storage.OpenRead(worldId, slot);
            if (row is null || content is null)
            {
                throw new ApiException(404, ErrorCodes.SaveNotFound, "이 칸에 올린 저장본이 없습니다.");
            }

            return new SaveDownload(new SaveInfo(row.SaveIndex, row.SizeBytes, row.Sha256, row.DaysSurvived, ToUtc(row.SavedAt)), content);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>방을 만들 때: 내 월드인지 확인하고 버틴 일수를 돌려준다.</summary>
    public static async Task<int> RequireOwnedAsync(MySqlConnection connection, long accountId, long worldId, MySqlTransaction? tx = null) =>
        await connection.QuerySingleOrDefaultAsync<int?>(
            "SELECT days_survived FROM world WHERE world_id = @WorldId AND owner_account_id = @AccountId",
            new { WorldId = worldId, AccountId = accountId },
            tx)
        ?? throw new ApiException(404, ErrorCodes.WorldNotFound, "월드가 없거나 내 월드가 아닙니다.");

    /// <summary>참여 기록 남기기. 방장이 방을 열 때와 참가자가 참가할 때 부른다.</summary>
    public static Task RecordParticipationAsync(MySqlConnection connection, long worldId, long accountId, DateTime now, MySqlTransaction? tx = null) =>
        connection.ExecuteAsync(
            """
            INSERT INTO world_participant (world_id, account_id, first_played_at, last_played_at)
            VALUES (@WorldId, @AccountId, @Now, @Now)
            ON DUPLICATE KEY UPDATE last_played_at = VALUES(last_played_at)
            """,
            new { WorldId = worldId, AccountId = accountId, Now = now },
            tx);

    /// <summary>
    /// 계정 삭제 때: 이 계정의 월드를 모두 지우고(DB), 다른 월드의 참여 기록도 지운다. 지운 월드 번호를 돌려준다.
    /// 트랜잭션이 커밋된 뒤 DeleteSaveFiles로 파일을 지운다.
    /// </summary>
    public static async Task<IReadOnlyList<long>> DeleteAllOwnedAsync(MySqlConnection connection, MySqlTransaction tx, long accountId)
    {
        var worldIds = (await connection.QueryAsync<long>(
            "SELECT world_id FROM world WHERE owner_account_id = @AccountId", new { AccountId = accountId }, tx)).ToList();
        await DeleteRowsAsync(connection, tx, worldIds);
        await connection.ExecuteAsync("DELETE FROM world_participant WHERE account_id = @AccountId", new { AccountId = accountId }, tx);
        return worldIds;
    }

    public void DeleteSaveFiles(IEnumerable<long> worldIds)
    {
        foreach (var worldId in worldIds)
        {
            storage.DeleteWorld(worldId);
        }
    }

    // 월드를 지우면 그 월드로 열려 있던 방도 닫는다. 저장본·참여 기록은 외래 키 CASCADE로 같이 지워진다.
    private static async Task DeleteRowsAsync(MySqlConnection connection, MySqlTransaction tx, IReadOnlyList<long> worldIds)
    {
        if (worldIds.Count == 0)
        {
            return;
        }

        await connection.ExecuteAsync(
            "UPDATE room SET closed_at = UTC_TIMESTAMP(6) WHERE world_id IN @WorldIds AND closed_at IS NULL",
            new { WorldIds = worldIds }, tx);
        await connection.ExecuteAsync("DELETE FROM world WHERE world_id IN @WorldIds", new { WorldIds = worldIds }, tx);
    }

    // latest 칸이 항상 가장 큰 번호를 갖고 있으므로 그것과만 비교하면 된다.
    private static async Task RequireNewerAsync(MySqlConnection connection, long worldId, long index)
    {
        var current = await connection.ExecuteScalarAsync<long?>(
            "SELECT save_index FROM world_save WHERE world_id = @WorldId AND slot = @Slot",
            new { WorldId = worldId, Slot = SaveSlotNames.Latest });
        if (current is { } stored && index <= stored)
        {
            throw new ApiException(409, ErrorCodes.SaveIndexStale, $"서버 저장본의 번호({stored})보다 커야 합니다.");
        }
    }

    // 당분간은 설정의 고정 시드(기본 12345). 0이면 무작위: 사람이 읽고 입력하기 쉽게 9자리 이하(클라이언트 IslandSeeds.NewRandom과 같은 범위).
    // TODO(시드 검증): 무작위로 바꿀 때는 생성 규칙 검증을 통과한 시드 목록(IslandValidatedSeeds.json)에서 고르게 한다.
    private long NewSeed() => Options.FixedSeed > 0 ? Options.FixedSeed : RandomNumberGenerator.GetInt32(1, 1_000_000_000);

    private SemaphoreSlim Lock(long worldId) => _locks.GetOrAdd(worldId, _ => new SemaphoreSlim(1, 1));

    // DB의 DATETIME은 시간대 정보가 없다. 서버는 항상 UTC로 저장한다.
    private static DateTimeOffset ToUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static WorldSummary ToSummary(WorldRow r) => new(
        r.WorldId,
        r.Name,
        r.Seed,
        r.GenVersion,
        r.DaysSurvived,
        ToUtc(r.CreatedAt),
        r.LatestIndex is { } li ? new SaveInfo(li, r.LatestSize!.Value, r.LatestSha256!, r.LatestDays!.Value, ToUtc(r.LatestSavedAt!.Value)) : null,
        r.MorningIndex is { } mi ? new SaveInfo(mi, r.MorningSize!.Value, r.MorningSha256!, r.MorningDays!.Value, ToUtc(r.MorningSavedAt!.Value)) : null,
        r.EscapedAt is not null);

    private const string WorldSelect =
        """
        SELECT w.world_id AS WorldId, w.name AS Name, w.seed AS Seed, w.gen_version AS GenVersion, w.days_survived AS DaysSurvived, w.escaped_at AS EscapedAt, w.created_at AS CreatedAt,
               l.save_index AS LatestIndex, l.size_bytes AS LatestSize, l.sha256 AS LatestSha256,
               l.days_survived AS LatestDays, l.saved_at AS LatestSavedAt,
               m.save_index AS MorningIndex, m.size_bytes AS MorningSize, m.sha256 AS MorningSha256,
               m.days_survived AS MorningDays, m.saved_at AS MorningSavedAt
        FROM world w
        LEFT JOIN world_save l ON l.world_id = w.world_id AND l.slot = 'latest'
        LEFT JOIN world_save m ON m.world_id = w.world_id AND m.slot = 'morning'
        """;

    private sealed class WorldRow
    {
        public long WorldId { get; init; }
        public string Name { get; init; } = string.Empty;
        public long Seed { get; init; }
        public int GenVersion { get; init; }
        public int DaysSurvived { get; init; }
        public DateTime? EscapedAt { get; init; }
        public DateTime CreatedAt { get; init; }
        public long? LatestIndex { get; init; }
        public long? LatestSize { get; init; }
        public string? LatestSha256 { get; init; }
        public int? LatestDays { get; init; }
        public DateTime? LatestSavedAt { get; init; }
        public long? MorningIndex { get; init; }
        public long? MorningSize { get; init; }
        public string? MorningSha256 { get; init; }
        public int? MorningDays { get; init; }
        public DateTime? MorningSavedAt { get; init; }
    }

    private sealed class SaveRow
    {
        public long SaveIndex { get; init; }
        public long SizeBytes { get; init; }
        public string Sha256 { get; init; } = string.Empty;
        public int DaysSurvived { get; init; }
        public DateTime SavedAt { get; init; }
    }
}
