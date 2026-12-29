using System.Net;
using System.Text;
using CastEmber.Lobby.Api.Accounts;
using CastEmber.Lobby.Api.Infrastructure.Database;
using CastEmber.Lobby.Api.Infrastructure.Errors;
using CastEmber.Lobby.Api.Worlds;
using Dapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace CastEmber.Lobby.Api.Rooms;

/// <summary>
/// 로비 방 목록. 게임 자체는 방장 PC가 돌리고, 서버는 "어떤 방이 열려 있고 어디로 접속하면 되는지"만 관리한다.
/// 방장 클라이언트: 방 만들기 → 주기적으로 하트비트 → 나갈 때 닫기.
/// 참가자 클라이언트: 목록 → 참가(비밀번호 확인) → 받은 주소로 Mirror 접속.
/// </summary>
public sealed class RoomService(
    DbConnectionFactory db,
    IOptions<RoomOptions> options,
    ProfanityFilter profanity,
    JoinTickets tickets,
    TimeProvider time)
{
    private static readonly PasswordHasher<object> Hasher = new();
    private static readonly object HashUser = new();

    private RoomOptions Options => options.Value;

    private DateTime UtcNow => time.GetUtcNow().UtcDateTime;

    // 하트비트가 이 시각보다 오래됐으면 방장이 꺼진 것으로 본다.
    private DateTime AliveSince => UtcNow.AddSeconds(-Options.HeartbeatTimeoutSeconds);

    public async Task<CreateRoomResponse> CreateAsync(long accountId, CreateRoomRequest request, CancellationToken ct)
    {
        var name = (request.Name ?? string.Empty).Trim().Normalize(NormalizationForm.FormC);
        if (name.Length == 0 || name.Length > Options.NameMaxChars || name.Any(char.IsControl))
        {
            throw new ApiException(400, ErrorCodes.RoomNameInvalid, $"방 이름은 1~{Options.NameMaxChars}글자여야 합니다.");
        }

        if (profanity.Contains(name))
        {
            throw new ApiException(400, ErrorCodes.RoomNameProfanity, "사용할 수 없는 단어가 들어 있습니다.");
        }

        // 빈 문자열은 공개방으로 본다. (클라이언트 입력칸을 비워 두면 "" 로 올 수 있음)
        var password = string.IsNullOrEmpty(request.Password) ? null : request.Password;
        if (password is not null && password.Length > Options.PasswordMaxLength)
        {
            throw new ApiException(400, ErrorCodes.RoomPasswordInvalid, $"비밀번호는 {Options.PasswordMaxLength}자 이하여야 합니다.");
        }

        // 방장 주소는 두 개다: 같은 공유기용 IP(address)와 인터넷용 EOS 주소(onlineAddress, 선택).
        // 참가자는 자기가 EOS를 쓸 수 있으면 EOS로, 아니면 IP로 접속한다. 그래서 EOS 설정이 없는 사람도 같은 공유기면 들어올 수 있다.
        var address = NormalizeHostAddress(request.Address);
        var onlineAddress = string.IsNullOrWhiteSpace(request.OnlineAddress) ? null : NormalizeHostAddress(request.OnlineAddress);
        if (address is null || request.Port is not (>= 1 and <= 65535) ||
            (!string.IsNullOrWhiteSpace(request.OnlineAddress) && (onlineAddress is null || !onlineAddress.StartsWith(EosAddressPrefix, StringComparison.Ordinal))))
        {
            throw new ApiException(400, ErrorCodes.RoomAddressInvalid, "방장 주소(IP·EOS 주소)와 포트(1~65535)가 올바르지 않습니다.");
        }

        await using var connection = await db.OpenAsync(ct);
        var nickname = await connection.ExecuteScalarAsync<string?>(
            "SELECT nickname FROM account WHERE account_id = @AccountId",
            new { AccountId = accountId });
        if (nickname is null)
        {
            throw new ApiException(400, ErrorCodes.NicknameRequired, "닉네임을 먼저 정해야 방을 만들 수 있습니다.");
        }

        // 월드를 지정했으면 내 월드인지 확인하고, 목록에 보일 버틴 일수를 월드에서 가져온다.
        var daysSurvived = request.WorldId is { } worldId
            ? await WorldService.RequireOwnedAsync(connection, accountId, worldId)
            : 0;

        var now = UtcNow;
        await using var tx = await AccountService.BeginLockedAsync(connection, accountId, ct);

        // 방장 한 명은 방 하나만 연다. 게임이 비정상 종료돼 남은 이전 방은 여기서 닫는다.
        await connection.ExecuteAsync(
            "UPDATE room SET closed_at = @Now WHERE host_account_id = @AccountId AND closed_at IS NULL",
            new { Now = now, AccountId = accountId },
            tx);

        var roomId = await connection.ExecuteScalarAsync<long>(
            """
            INSERT INTO room (host_account_id, world_id, name, password_hash, address, online_address, port, max_players, current_players,
                              days_survived, created_at, last_heartbeat_at)
            VALUES (@AccountId, @WorldId, @Name, @PasswordHash, @Address, @OnlineAddress, @Port, @MaxPlayers, 1, @Days, @Now, @Now);
            SELECT LAST_INSERT_ID();
            """,
            new
            {
                AccountId = accountId,
                request.WorldId,
                Days = daysSurvived,
                Name = name,
                PasswordHash = password is null ? null : Hasher.HashPassword(HashUser, password),
                Address = address,
                OnlineAddress = onlineAddress,
                Port = request.Port,
                Options.MaxPlayers,
                Now = now,
            },
            tx);

        // 방장도 자기 월드의 참여 기록을 남긴다. (마지막 플레이 시각)
        if (request.WorldId is { } playedWorld)
        {
            await WorldService.RecordParticipationAsync(connection, playedWorld, accountId, now, tx);
        }

        await tx.CommitAsync(ct);

        return new CreateRoomResponse(roomId, Options.HeartbeatIntervalSeconds);
    }

    /// <param name="viewerAccountId">목록을 보는 사람. 이 사람의 참여 기록으로 Joined, LastPlayedAt을 채운다.</param>
    public async Task<IReadOnlyList<RoomSummary>> ListAsync(long viewerAccountId, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<RoomListRow>(
            """
            SELECT r.room_id AS RoomId, r.name AS Name, a.nickname AS HostNickname,
                   r.current_players AS CurrentPlayers, r.max_players AS MaxPlayers, r.days_survived AS DaysSurvived,
                   r.password_hash IS NOT NULL AS Locked, p.last_played_at AS LastPlayedAt,
                   r.started_at IS NOT NULL AS InProgress
            FROM room r
            JOIN account a ON a.account_id = r.host_account_id
            LEFT JOIN world_participant p ON p.world_id = r.world_id AND p.account_id = @Viewer
            WHERE r.closed_at IS NULL AND r.last_heartbeat_at >= @AliveSince
              AND r.current_players < r.max_players
            ORDER BY r.created_at DESC
            LIMIT @Limit
            """,
            new { Viewer = viewerAccountId, AliveSince, Limit = Options.ListLimit });

        return rows
            .Select(r => new RoomSummary(r.RoomId, r.Name, r.HostNickname ?? string.Empty, r.CurrentPlayers, r.MaxPlayers,
                r.DaysSurvived, r.Locked,
                Joined: r.LastPlayedAt is not null,
                LastPlayedAt: r.LastPlayedAt is { } played ? new DateTimeOffset(DateTime.SpecifyKind(played, DateTimeKind.Utc)) : null,
                InProgress: r.InProgress))
            .ToList();
    }

    public async Task<JoinRoomResponse> JoinAsync(long accountId, long roomId, JoinRoomRequest request, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var room = await FindOpenAsync(connection, roomId)
            ?? throw new ApiException(404, ErrorCodes.RoomNotFound, "방이 없거나 닫혔습니다.");

        if (room.PasswordHash is not null
            && (string.IsNullOrEmpty(request.Password)
                || Hasher.VerifyHashedPassword(HashUser, room.PasswordHash, request.Password) == PasswordVerificationResult.Failed))
        {
            throw new ApiException(403, ErrorCodes.RoomPasswordWrong, "비밀번호가 올바르지 않습니다.");
        }

        // 인원은 하트비트 주기만큼 늦게 반영된다. 최종 인원 제한은 방장 쪽 Mirror(maxConnections)가 한다.
        if (room.CurrentPlayers >= room.MaxPlayers)
        {
            throw new ApiException(409, ErrorCodes.RoomFull, "방이 가득 찼습니다.");
        }

        // 참가표에 닉네임을 담아 두면 방장이 확인할 때 다시 DB를 보지 않아도 된다.
        var nickname = await connection.ExecuteScalarAsync<string?>(
            "SELECT nickname FROM account WHERE account_id = @AccountId",
            new { AccountId = accountId });
        if (nickname is null)
        {
            throw new ApiException(400, ErrorCodes.NicknameRequired, "닉네임을 먼저 정해야 방에 참가할 수 있습니다.");
        }

        var seed = room.WorldId is { } worldId
            ? await connection.ExecuteScalarAsync<long>("SELECT seed FROM world WHERE world_id = @WorldId", new { WorldId = worldId })
            : 0;

        // 참여 기록("이 월드에서 플레이함")은 방장이 참가표를 확인할 때 남긴다(실제로 방장 PC에 접속한 사람만).
        return new JoinRoomResponse(room.Address, room.Port, tickets.Issue(roomId, accountId, nickname), room.OnlineAddress, seed);
    }

    /// <summary>
    /// 섬에서 끊긴 참가자가 돌아갈 수 있는지 본다. 방장이 게임을 다시 켜면 방 번호가 바뀌므로, 이어서 연 방까지 따라간다.
    ///
    /// 비밀번호를 다시 묻지 않는 대신, 그 방에서 실제로 놀던 사람(방장이 참가표를 확인해 준 사람)만 쓸 수 있다.
    /// 인원은 보지 않는다: 방금 끊긴 내 자리가 아직 인원에 들어 있을 수 있다. 최종 인원 제한은 방장이 한다.
    /// </summary>
    public async Task<ReturnRoomResponse> ReturnAsync(long accountId, long roomId, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var room = await connection.QuerySingleOrDefaultAsync<ReturnRoomRow>(
            ReturnRoomSelect +
            """
             JOIN world_participant p ON p.world_id = r.world_id AND p.account_id = @AccountId AND p.last_played_at >= r.created_at
            WHERE r.room_id = @RoomId
            """,
            new { RoomId = roomId, AccountId = accountId })
            ?? throw new ApiException(404, ErrorCodes.RoomNotFound, "방이 없거나 이 방에서 플레이한 기록이 없습니다.");

        // 방장이 튕긴 뒤 같은 월드로 새 방을 만들면 이전 방은 그 순간에 닫힌다(CreateAsync가 같은 시각을 적음).
        // 방장이 직접 닫은 방은 시각이 같은 새 방이 없어서 여기서 이어지지 않는다. 방장이 여러 번 튕겼으면 여러 번 따라간다.
        while (room.ClosedAt is not null)
        {
            var next = await connection.QueryFirstOrDefaultAsync<ReturnRoomRow>(
                ReturnRoomSelect +
                """
                 JOIN room prev ON prev.room_id = @RoomId
                WHERE r.room_id > prev.room_id AND r.host_account_id = prev.host_account_id
                  AND r.world_id = prev.world_id AND r.created_at = prev.closed_at
                """,
                new { room.RoomId });
            if (next is null)
            {
                return new ReturnRoomResponse(ReturnStates.Closed, room.RoomId);
            }

            room = next;
        }

        if (room.LastHeartbeatAt < AliveSince)
        {
            return new ReturnRoomResponse(ReturnStates.HostLost, room.RoomId);
        }

        if (!room.Started)
        {
            return new ReturnRoomResponse(ReturnStates.Waiting, room.RoomId);
        }

        var nickname = await connection.ExecuteScalarAsync<string?>(
            "SELECT nickname FROM account WHERE account_id = @AccountId",
            new { AccountId = accountId });
        return new ReturnRoomResponse(ReturnStates.Ready, room.RoomId, room.Address, room.Port, room.OnlineAddress,
            tickets.Issue(room.RoomId, accountId, nickname ?? string.Empty));
    }

    /// <summary>
    /// 방장: 접속해 온 사람이 내민 참가표를 확인한다. 이 방의 살아 있는 참가표면 주인(계정 번호, 닉네임)을 돌려주고 참여 기록을 남긴다.
    /// 하트비트가 잠깐 늦은 방도 방장 본인이면 확인할 수 있다.
    /// </summary>
    public async Task<VerifyTicketResponse> VerifyTicketAsync(long hostAccountId, long roomId, VerifyTicketRequest request, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var room = await FindHostedAsync(connection, hostAccountId, roomId);
        var owner = tickets.Find(roomId, request.Ticket)
            ?? throw new ApiException(400, ErrorCodes.RoomTicketInvalid, "참가표가 없거나 만료됐습니다. 방 목록에서 다시 참가해 주세요.");

        if (room.WorldId is { } worldId && owner.AccountId != hostAccountId)
        {
            await WorldService.RecordParticipationAsync(connection, worldId, owner.AccountId, UtcNow);
        }

        return new VerifyTicketResponse(owner.AccountId, owner.Nickname);
    }

    public async Task HeartbeatAsync(long accountId, long roomId, RoomHeartbeatRequest request, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var room = await FindHostedAsync(connection, accountId, roomId);

        if (request.CurrentPlayers is not { } players || players < 1 || players > room.MaxPlayers
            || request.DaysSurvived is not { } days || days < 0)
        {
            throw new ApiException(400, ErrorCodes.InvalidRequest, $"currentPlayers는 1~{room.MaxPlayers}, daysSurvived는 0 이상이어야 합니다.");
        }

        await connection.ExecuteAsync(
            """
            UPDATE room SET current_players = @Players, days_survived = @Days, last_heartbeat_at = @Now,
                            started_at = CASE WHEN @Started AND started_at IS NULL THEN @Now ELSE started_at END
            WHERE room_id = @RoomId
            """,
            new { Players = players, Days = days, Now = UtcNow, Started = request.Started, RoomId = roomId });
    }

    public async Task CloseAsync(long accountId, long roomId, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await FindHostedAsync(connection, accountId, roomId);
        await connection.ExecuteAsync(
            "UPDATE room SET closed_at = @Now WHERE room_id = @RoomId",
            new { Now = UtcNow, RoomId = roomId });
    }

    /// <summary>
    /// 닫히거나 방장이 사라진 지 오래된 방 기록을 지우고 지운 개수를 돌려준다. 월드(섬)와 저장본, 참여 기록은 그대로 남는다.
    /// 방장 게임이 튕기면 닫힌 시각이 비어 있으므로 마지막 하트비트도 본다.
    /// </summary>
    public async Task<int> DeleteOldAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        return await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM room WHERE last_heartbeat_at < @Before AND (closed_at IS NULL OR closed_at < @Before)",
            new { Before = UtcNow.AddDays(-Math.Max(1, Options.KeepDays)) },
            cancellationToken: ct));
    }

    // 방장 본인의 열린 방. 하트비트가 잠깐 늦었어도(타임아웃 지남) 방장이 다시 보내면 살아나도록 하트비트 시각은 보지 않는다.
    private async Task<RoomRow> FindHostedAsync(MySqlConnection connection, long accountId, long roomId)
    {
        var room = await connection.QuerySingleOrDefaultAsync<RoomRow>(
            RoomSelect + " WHERE room_id = @RoomId AND closed_at IS NULL",
            new { RoomId = roomId })
            ?? throw new ApiException(404, ErrorCodes.RoomNotFound, "방이 없거나 닫혔습니다.");

        return room.HostAccountId == accountId
            ? room
            : throw new ApiException(403, ErrorCodes.RoomNotHost, "방장만 할 수 있습니다.");
    }

    private Task<RoomRow?> FindOpenAsync(MySqlConnection connection, long roomId) =>
        connection.QuerySingleOrDefaultAsync<RoomRow>(
            RoomSelect + " WHERE room_id = @RoomId AND closed_at IS NULL AND last_heartbeat_at >= @AliveSince",
            new { RoomId = roomId, AliveSince });

    private const string RoomSelect =
        """
        SELECT room_id AS RoomId, host_account_id AS HostAccountId, world_id AS WorldId, password_hash AS PasswordHash,
               address AS Address, online_address AS OnlineAddress, port AS Port, max_players AS MaxPlayers, current_players AS CurrentPlayers
        FROM room
        """;

    private sealed class RoomRow
    {
        public long RoomId { get; init; }
        public long HostAccountId { get; init; }
        public long? WorldId { get; init; }
        public string? PasswordHash { get; init; }
        public string Address { get; init; } = string.Empty;
        public string? OnlineAddress { get; init; }
        public int Port { get; init; }
        public int MaxPlayers { get; init; }
        public int CurrentPlayers { get; init; }
    }

    private const string ReturnRoomSelect =
        """
        SELECT r.room_id AS RoomId, r.address AS Address, r.online_address AS OnlineAddress, r.port AS Port,
               r.started_at IS NOT NULL AS Started, r.last_heartbeat_at AS LastHeartbeatAt, r.closed_at AS ClosedAt
        FROM room r
        """;

    /// <summary>ReturnRoomResponse.State 값. 클라이언트와 약속한 글자라 바꾸지 않는다.</summary>
    private static class ReturnStates
    {
        public const string Closed = "closed";
        public const string HostLost = "host_lost";
        public const string Waiting = "waiting";
        public const string Ready = "ready";
    }

    private sealed class ReturnRoomRow
    {
        public long RoomId { get; init; }
        public string Address { get; init; } = string.Empty;
        public string? OnlineAddress { get; init; }
        public int Port { get; init; }
        public bool Started { get; init; }
        public DateTime LastHeartbeatAt { get; init; }
        public DateTime? ClosedAt { get; init; }
    }

    private sealed class RoomListRow
    {
        public long RoomId { get; init; }
        public string Name { get; init; } = string.Empty;
        public string? HostNickname { get; init; }
        public int CurrentPlayers { get; init; }
        public int MaxPlayers { get; init; }
        public int DaysSurvived { get; init; }
        public bool Locked { get; init; }
        public DateTime? LastPlayedAt { get; init; }
        public bool InProgress { get; init; }
    }

    public const string EosAddressPrefix = "eos:";

    /// <summary>방장 주소 확인. IP는 표준 모양으로 바꾸고, EOS 주소는 그대로 돌려준다. 올바르지 않으면 null.</summary>
    internal static string? NormalizeHostAddress(string? raw)
    {
        var value = raw?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (value.StartsWith(EosAddressPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var id = value[EosAddressPrefix.Length..];
            return id.Length == 32 && id.All(Uri.IsHexDigit) ? EosAddressPrefix + id : null;
        }

        return IPAddress.TryParse(value, out var ip) ? ip.ToString() : null;
    }
}
