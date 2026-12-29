using System.Data;
using System.Text.Json;
using CastEmber.Lobby.Api.Infrastructure.Database;
using CastEmber.Lobby.Api.Infrastructure.Errors;
using CastEmber.Lobby.Api.Worlds;
using Dapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace CastEmber.Lobby.Api.Accounts;

/// <summary>
/// 계정 기능 본체. 엔드포인트(AccountEndpoints)는 요청을 받아 여기로 넘기기만 한다.
/// 실패는 ApiException을 던지고, ApiExceptionHandler가 { code, message } JSON으로 바꾼다.
/// </summary>
public sealed class AccountService(
    DbConnectionFactory db,
    IOptions<AccountOptions> options,
    ProfanityFilter profanity,
    WorldService worlds,
    TimeProvider time)
{
    private const int StatusActive = 0;
    private const int StatusDeleted = 1;

    // 세션을 끊은 이유. SESSION_REPLACED처럼 클라이언트에 다른 안내를 보여 줘야 할 때 쓴다.
    private const string RevokeReplaced = "replaced";
    private const string RevokeLogout = "logout";
    private const string RevokePasswordReset = "password_reset";
    private const string RevokeDeleted = "deleted";

    // PBKDF2 해시. ASP.NET Core에 들어 있는 구현이라 따로 패키지를 받지 않는다.
    private static readonly PasswordHasher<object> Hasher = new();
    private static readonly object HashUser = new();

    // 없는 아이디로 로그인할 때도 같은 시간만큼 해시를 계산하려고 쓰는 값. (응답 시간으로 아이디 존재 여부를 알아내지 못하게)
    private static readonly string DummyHash = Hasher.HashPassword(HashUser, "dummy-password-for-timing");

    private AccountOptions Options => options.Value;

    private DateTime UtcNow => time.GetUtcNow().UtcDateTime;

    public async Task<RegisterResponse> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var loginId = AccountRules.NormalizeLoginId(request.LoginId);
        if (!AccountRules.IsValidLoginId(loginId))
        {
            throw new ApiException(400, ErrorCodes.LoginIdInvalid, "아이디는 영문 소문자로 시작하는 4~20자(소문자·숫자·_)여야 합니다.");
        }

        if (!AccountRules.IsValidPassword(request.Password))
        {
            throw new ApiException(400, ErrorCodes.PasswordInvalid, AccountRules.PasswordRuleMessage);
        }

        var recoveryCode = SecretTokens.CreateRecoveryCode();
        await using var connection = await db.OpenAsync(ct);
        try
        {
            var accountId = await connection.ExecuteScalarAsync<long>(
                """
                INSERT INTO account (login_id, password_hash, recovery_code_hash, created_at)
                VALUES (@LoginId, @PasswordHash, @RecoveryHash, @Now);
                SELECT LAST_INSERT_ID();
                """,
                new
                {
                    LoginId = loginId,
                    PasswordHash = Hasher.HashPassword(HashUser, request.Password!),
                    RecoveryHash = Hasher.HashPassword(HashUser, SecretTokens.NormalizeRecoveryCode(recoveryCode)),
                    Now = UtcNow,
                });
            return new RegisterResponse(accountId, recoveryCode);
        }
        catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
        {
            // 먼저 SELECT로 확인하지 않고 UNIQUE 제약에 맡긴다. 두 사람이 동시에 같은 아이디로 가입해도 한 명만 성공한다.
            throw new ApiException(409, ErrorCodes.LoginIdTaken, "이미 사용 중인 아이디입니다.");
        }
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var loginId = AccountRules.NormalizeLoginId(request.LoginId);
        await using var connection = await db.OpenAsync(ct);
        var account = await FindActiveByLoginIdAsync(connection, loginId);

        if (account is null || string.IsNullOrEmpty(request.Password))
        {
            Hasher.VerifyHashedPassword(HashUser, DummyHash, request.Password ?? string.Empty);
            throw LoginFailed();
        }

        var verify = Hasher.VerifyHashedPassword(HashUser, account.PasswordHash, request.Password);
        if (verify == PasswordVerificationResult.Failed)
        {
            throw LoginFailed();
        }

        var now = UtcNow;
        var expiresAt = now.AddHours(Options.SessionLifetimeHours);
        var token = SecretTokens.CreateSessionToken();

        await using var tx = await BeginLockedAsync(connection, account.AccountId, ct);

        // 한 계정은 한 곳에서만 로그인한다. 새로 로그인하면 이전 세션은 끊는다. (이전 기기는 SESSION_REPLACED를 받는다)
        await RevokeAllSessionsAsync(connection, tx, account.AccountId, RevokeReplaced, now);
        await connection.ExecuteAsync(
            """
            INSERT INTO auth_session (account_id, token_hash, created_at, expires_at)
            VALUES (@AccountId, @TokenHash, @Now, @ExpiresAt)
            """,
            new { account.AccountId, TokenHash = SecretTokens.HashSessionToken(token), Now = now, ExpiresAt = expiresAt },
            tx);

        // 해시 방식이 오래된 경우(라이브러리 기본값이 바뀐 경우) 로그인 성공한 김에 새 방식으로 다시 저장한다.
        var newHash = verify == PasswordVerificationResult.SuccessRehashNeeded
            ? Hasher.HashPassword(HashUser, request.Password)
            : account.PasswordHash;
        await connection.ExecuteAsync(
            "UPDATE account SET last_login_at = @Now, password_hash = @NewHash WHERE account_id = @AccountId",
            new { Now = now, NewHash = newHash, account.AccountId },
            tx);

        await tx.CommitAsync(ct);

        return new LoginResponse(token, new DateTimeOffset(expiresAt, TimeSpan.Zero), ToProfile(account));
    }

    /// <summary>토큰을 확인하고 계정 번호를 돌려준다. 로그인이 필요한 모든 요청이 거친다.</summary>
    public async Task<long> AuthenticateAsync(string token, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var session = await connection.QuerySingleOrDefaultAsync<SessionRow>(
            """
            SELECT account_id AS AccountId, expires_at AS ExpiresAt, revoked_at AS RevokedAt, revoke_reason AS RevokeReason
            FROM auth_session
            WHERE token_hash = @TokenHash
            """,
            new { TokenHash = SecretTokens.HashSessionToken(token) });

        if (session is null)
        {
            throw new ApiException(401, ErrorCodes.Unauthorized, "로그인이 필요합니다.");
        }

        if (session.RevokedAt is not null)
        {
            throw session.RevokeReason == RevokeReplaced
                ? new ApiException(401, ErrorCodes.SessionReplaced, "다른 곳에서 같은 계정으로 로그인했습니다.")
                : new ApiException(401, ErrorCodes.SessionExpired, "로그인이 만료되었습니다. 다시 로그인하세요.");
        }

        if (session.ExpiresAt <= UtcNow)
        {
            throw new ApiException(401, ErrorCodes.SessionExpired, "로그인이 만료되었습니다. 다시 로그인하세요.");
        }

        return session.AccountId;
    }

    /// <summary>
    /// 자동 로그인: 저장해 둔 토큰으로 게임을 켰을 때 만료를 지금부터 다시 센다. 자주 하는 사람이 놀던 중에 만료로 끊기지 않게 한다.
    /// 토큰이 살아 있는지는 부르기 전에 AuthenticateAsync가 확인한다.
    /// </summary>
    public async Task<AccountProfile> ExtendSessionAsync(long accountId, string token, CancellationToken ct)
    {
        await using (var connection = await db.OpenAsync(ct))
        {
            await connection.ExecuteAsync(
                "UPDATE auth_session SET expires_at = @ExpiresAt WHERE token_hash = @TokenHash AND revoked_at IS NULL",
                new { ExpiresAt = UtcNow.AddHours(Options.SessionLifetimeHours), TokenHash = SecretTokens.HashSessionToken(token) });
        }

        return await GetProfileAsync(accountId, ct);
    }

    public async Task LogoutAsync(string token, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await connection.ExecuteAsync(
            """
            UPDATE auth_session SET revoked_at = @Now, revoke_reason = @Reason
            WHERE token_hash = @TokenHash AND revoked_at IS NULL
            """,
            new { Now = UtcNow, Reason = RevokeLogout, TokenHash = SecretTokens.HashSessionToken(token) });
    }

    public async Task<AccountProfile> GetProfileAsync(long accountId, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var account = await FindActiveByIdAsync(connection, accountId)
            ?? throw new ApiException(401, ErrorCodes.Unauthorized, "로그인이 필요합니다.");
        return ToProfile(account);
    }

    public async Task<AccountProfile> SetNicknameAsync(long accountId, SetNicknameRequest request, CancellationToken ct)
    {
        var nickname = AccountRules.NormalizeNickname(request.Nickname);
        if (!AccountRules.IsValidNickname(nickname, Options))
        {
            throw new ApiException(400, ErrorCodes.NicknameInvalid,
                $"닉네임은 {Options.NicknameMinChars}글자 이상, 너비 {Options.NicknameMaxWidth} 이하(한글 2, 영문·숫자 1)여야 합니다.");
        }

        if (profanity.Contains(nickname))
        {
            throw new ApiException(400, ErrorCodes.NicknameProfanity, "사용할 수 없는 단어가 들어 있습니다.");
        }

        await using var connection = await db.OpenAsync(ct);
        try
        {
            // 닉네임 변경 횟수 제한은 없다. (기획 답변 12/02)
            await connection.ExecuteAsync(
                "UPDATE account SET nickname = @Nickname, nickname_changed_at = @Now WHERE account_id = @AccountId AND status = @Active",
                new { Nickname = nickname, Now = UtcNow, AccountId = accountId, Active = StatusActive });
        }
        catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
        {
            throw new ApiException(409, ErrorCodes.NicknameTaken, "이미 사용 중인 닉네임입니다.");
        }

        return await GetProfileAsync(accountId, ct);
    }

    /// <summary>
    /// 닉네임 설정 화면의 "확인" 버튼용. 쓸 수 없어도 오류가 아니라 available=false와 이유를 돌려준다.
    /// 확인 뒤 저장 전에 다른 사람이 가져갈 수 있으므로, 최종 판단은 SetNicknameAsync의 UNIQUE 검사가 한다.
    /// </summary>
    public async Task<NicknameCheckResponse> CheckNicknameAsync(long accountId, string? nickname, CancellationToken ct)
    {
        var normalized = AccountRules.NormalizeNickname(nickname);
        if (!AccountRules.IsValidNickname(normalized, Options))
        {
            return new NicknameCheckResponse(normalized, false, ErrorCodes.NicknameInvalid);
        }

        if (profanity.Contains(normalized))
        {
            return new NicknameCheckResponse(normalized, false, ErrorCodes.NicknameProfanity);
        }

        // 내가 지금 쓰는 닉네임은 "사용 가능"으로 본다. 그래서 내 계정은 빼고 찾는다.
        // 비교는 테이블 COLLATE(utf8mb4_unicode_ci)를 따르므로 Nick과 nick은 같은 닉네임이다.
        await using var connection = await db.OpenAsync(ct);
        // EXISTS는 하나만 찾으면 바로 멈춘다 (COUNT(*)처럼 끝까지 세지 않음). 결과는 1 또는 0.
        var takenByOther = await connection.ExecuteScalarAsync<int>(
            "SELECT EXISTS(SELECT 1 FROM account WHERE nickname = @Nickname AND account_id <> @AccountId)",
            new { Nickname = normalized, AccountId = accountId }) == 1;

        return takenByOther
            ? new NicknameCheckResponse(normalized, false, ErrorCodes.NicknameTaken)
            : new NicknameCheckResponse(normalized, true, null);
    }

    public async Task<AccountProfile> SetAppearanceAsync(long accountId, SetAppearanceRequest request, CancellationToken ct)
    {
        if (request.Appearance is not { ValueKind: JsonValueKind.Object } appearance)
        {
            throw new ApiException(400, ErrorCodes.AppearanceInvalid, "외형은 JSON 객체여야 합니다.");
        }

        var raw = appearance.GetRawText();
        if (raw.Length > Options.AppearanceMaxLength)
        {
            throw new ApiException(400, ErrorCodes.AppearanceInvalid, $"외형 데이터는 {Options.AppearanceMaxLength}자를 넘을 수 없습니다.");
        }

        await using var connection = await db.OpenAsync(ct);
        await connection.ExecuteAsync(
            "UPDATE account SET appearance = @Raw WHERE account_id = @AccountId AND status = @Active",
            new { Raw = raw, AccountId = accountId, Active = StatusActive });
        return await GetProfileAsync(accountId, ct);
    }

    public async Task<ResetPasswordResponse> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct)
    {
        if (!AccountRules.IsValidPassword(request.NewPassword))
        {
            throw new ApiException(400, ErrorCodes.PasswordInvalid, AccountRules.PasswordRuleMessage);
        }

        var loginId = AccountRules.NormalizeLoginId(request.LoginId);
        var code = SecretTokens.NormalizeRecoveryCode(request.RecoveryCode);

        await using var connection = await db.OpenAsync(ct);
        var account = await FindActiveByLoginIdAsync(connection, loginId);
        var hash = account?.RecoveryCodeHash ?? DummyHash;

        // 아이디가 틀렸는지 코드가 틀렸는지 구분하지 않고 같은 코드로 답한다.
        if (Hasher.VerifyHashedPassword(HashUser, hash, code) == PasswordVerificationResult.Failed || account is null)
        {
            throw new ApiException(401, ErrorCodes.RecoveryFailed, "아이디 또는 복구 코드가 올바르지 않습니다.");
        }

        var now = UtcNow;
        var newCode = SecretTokens.CreateRecoveryCode();

        await using var tx = await connection.BeginTransactionAsync(ct);
        await connection.ExecuteAsync(
            "UPDATE account SET password_hash = @PasswordHash, recovery_code_hash = @RecoveryHash WHERE account_id = @AccountId",
            new
            {
                PasswordHash = Hasher.HashPassword(HashUser, request.NewPassword!),
                RecoveryHash = Hasher.HashPassword(HashUser, SecretTokens.NormalizeRecoveryCode(newCode)),
                account.AccountId,
            },
            tx);

        // 비밀번호가 바뀌었으니 다른 곳에 남아 있는 로그인도 모두 끊는다.
        await RevokeAllSessionsAsync(connection, tx, account.AccountId, RevokePasswordReset, now);
        await tx.CommitAsync(ct);

        return new ResetPasswordResponse(newCode);
    }

    public async Task DeleteAccountAsync(long accountId, DeleteAccountRequest request, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var account = await FindActiveByIdAsync(connection, accountId)
            ?? throw new ApiException(401, ErrorCodes.Unauthorized, "로그인이 필요합니다.");

        // 실수로 지우지 않게 비밀번호를 한 번 더 받는다. (기획 답변 12/02)
        if (string.IsNullOrEmpty(request.Password)
            || Hasher.VerifyHashedPassword(HashUser, account.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
        {
            throw new ApiException(403, ErrorCodes.PasswordMismatch, "비밀번호가 올바르지 않습니다.");
        }

        var now = UtcNow;
        await using var tx = await connection.BeginTransactionAsync(ct);

        // 행은 남기고(방 기록이 계정 번호를 참조하므로) 아이디·닉네임을 비워 바로 다른 사람이 쓸 수 있게 한다.
        // 내 월드와 클라우드 저장본, 다른 월드의 참여 기록도 함께 지운다.
        // (다른 사람 월드 저장 파일 속 내 캐릭터는 그 방장 PC의 파일이라 서버가 지울 수 없다)
        var ownedWorlds = await WorldService.DeleteAllOwnedAsync(connection, tx, accountId);
        await connection.ExecuteAsync(
            """
            UPDATE account
            SET status = @Deleted, login_id = NULL, nickname = NULL, appearance = NULL, deleted_at = @Now
            WHERE account_id = @AccountId
            """,
            new { Deleted = StatusDeleted, Now = now, AccountId = accountId },
            tx);
        await RevokeAllSessionsAsync(connection, tx, accountId, RevokeDeleted, now);
        await tx.CommitAsync(ct);
        worlds.DeleteSaveFiles(ownedWorlds);
    }

    /// <summary>만료되거나 끊긴 지 오래된 로그인 기록을 지우고 지운 개수를 돌려준다. 지금 쓰는 로그인은 건드리지 않는다.</summary>
    public async Task<int> DeleteOldSessionsAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        return await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM auth_session WHERE expires_at < @Before OR revoked_at < @Before",
            new { Before = UtcNow.AddDays(-Math.Max(1, Options.SessionKeepDays)) },
            cancellationToken: ct));
    }

    private static Task<AccountRow?> FindActiveByLoginIdAsync(MySqlConnection connection, string loginId) =>
        connection.QuerySingleOrDefaultAsync<AccountRow>(
            AccountSelect + " WHERE login_id = @LoginId AND status = @Active",
            new { LoginId = loginId, Active = StatusActive });

    private static Task<AccountRow?> FindActiveByIdAsync(MySqlConnection connection, long accountId) =>
        connection.QuerySingleOrDefaultAsync<AccountRow>(
            AccountSelect + " WHERE account_id = @AccountId AND status = @Active",
            new { AccountId = accountId, Active = StatusActive });

    /// <summary>
    /// "내 예전 기록 닫기 → 새 기록 넣기"(로그인, 방 만들기)용 트랜잭션. 내 계정 행만 잠가 같은 계정끼리만 차례를 기다린다.
    /// 기본 격리 수준(REPEATABLE READ)은 닫을 기록이 없을 때 옆 계정 자리까지 잠가서, 여러 명이 동시에 로그인하면 교착으로 일부가 실패했다. (12/29 측정)
    /// </summary>
    internal static async Task<MySqlTransaction> BeginLockedAsync(MySqlConnection connection, long accountId, CancellationToken ct)
    {
        var tx = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await connection.ExecuteAsync("SELECT account_id FROM account WHERE account_id = @AccountId FOR UPDATE", new { AccountId = accountId }, tx);
        return tx;
    }

    private static Task RevokeAllSessionsAsync(MySqlConnection connection, MySqlTransaction tx, long accountId, string reason, DateTime now) =>
        connection.ExecuteAsync(
            """
            UPDATE auth_session SET revoked_at = @Now, revoke_reason = @Reason
            WHERE account_id = @AccountId AND revoked_at IS NULL
            """,
            new { Now = now, Reason = reason, AccountId = accountId },
            tx);

    private static AccountProfile ToProfile(AccountRow account) => new(
        account.AccountId,
        account.LoginId,
        account.Nickname,
        account.Appearance is null ? null : JsonDocument.Parse(account.Appearance).RootElement.Clone());

    private static ApiException LoginFailed() =>
        new(401, ErrorCodes.LoginFailed, "아이디 또는 비밀번호가 올바르지 않습니다.");

    // DB 컬럼(snake_case)을 C# 이름(PascalCase)으로 바꿔 읽는다.
    private const string AccountSelect =
        """
        SELECT account_id AS AccountId, login_id AS LoginId, password_hash AS PasswordHash,
               recovery_code_hash AS RecoveryCodeHash, nickname AS Nickname, appearance AS Appearance
        FROM account
        """;

    private sealed class AccountRow
    {
        public long AccountId { get; init; }
        public string LoginId { get; init; } = string.Empty;
        public string PasswordHash { get; init; } = string.Empty;
        public string RecoveryCodeHash { get; init; } = string.Empty;
        public string? Nickname { get; init; }
        public string? Appearance { get; init; }
    }

    private sealed class SessionRow
    {
        public long AccountId { get; init; }
        public DateTime ExpiresAt { get; init; }
        public DateTime? RevokedAt { get; init; }
        public string? RevokeReason { get; init; }
    }
}
