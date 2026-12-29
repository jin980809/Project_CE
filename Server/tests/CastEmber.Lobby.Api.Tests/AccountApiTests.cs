using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CastEmber.Lobby.Api.Accounts;
using CastEmber.Lobby.Api.Infrastructure.Errors;
using Microsoft.Extensions.DependencyInjection;

namespace CastEmber.Lobby.Api.Tests;

/// <summary>
/// 실제 MariaDB(테스트 DB)에 붙여서 계정 API를 처음부터 끝까지 호출해 본다.
/// 테스트끼리 겹치지 않게 아이디·닉네임은 매번 새로 만든다.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class AccountApiTests(LobbyApiFactory factory)
{
    private const string Password = "password-1234";
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task 가입하면_복구코드를_받고_같은_아이디는_다시_가입할_수_없다()
    {
        var loginId = NewLoginId();
        var first = await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(loginId, Password));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var body = await first.Content.ReadFromJsonAsync<RegisterResponse>();
        Assert.False(string.IsNullOrEmpty(body!.RecoveryCode));

        // 대문자로 바꿔도 같은 아이디로 본다.
        var again = await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(loginId.ToUpperInvariant(), Password));
        await AssertError(again, HttpStatusCode.Conflict, ErrorCodes.LoginIdTaken);
    }

    [Fact]
    public async Task 형식이_틀린_가입은_거절된다()
    {
        await AssertError(
            await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest("ab", Password)),
            HttpStatusCode.BadRequest, ErrorCodes.LoginIdInvalid);
        await AssertError(
            await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(NewLoginId(), "short")),
            HttpStatusCode.BadRequest, ErrorCodes.PasswordInvalid);
        await AssertError(
            await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(NewLoginId(), "ㅅㄷㄴ셈ㄴㄴ1234")),
            HttpStatusCode.BadRequest, ErrorCodes.PasswordInvalid);
    }

    [Fact]
    public async Task 본문이_JSON이_아니면_INVALID_REQUEST()
    {
        var response = await _client.PostAsync("/api/v1/auth/login", new StringContent("not json", System.Text.Encoding.UTF8, "application/json"));
        await AssertError(response, HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task 비밀번호가_틀리거나_없는_아이디면_같은_LOGIN_FAILED()
    {
        var loginId = NewLoginId();
        await Register(loginId);
        await AssertError(
            await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(loginId, "wrong-password")),
            HttpStatusCode.Unauthorized, ErrorCodes.LoginFailed);
        await AssertError(
            await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(NewLoginId(), Password)),
            HttpStatusCode.Unauthorized, ErrorCodes.LoginFailed);
    }

    [Fact]
    public async Task 로그인하면_내정보를_볼_수_있고_닉네임은_처음엔_null()
    {
        var loginId = NewLoginId();
        await Register(loginId);
        var token = await Login(loginId);

        var me = await Get("/api/v1/me", token);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var profile = await me.Content.ReadFromJsonAsync<AccountProfile>();
        Assert.Equal(loginId, profile!.LoginId);
        Assert.Null(profile.Nickname);
    }

    [Fact]
    public async Task 토큰이_없거나_틀리면_401()
    {
        await AssertError(await _client.GetAsync("/api/v1/me"), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        await AssertError(await Get("/api/v1/me", "not-a-real-token"), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task 다시_로그인하면_이전_토큰은_SESSION_REPLACED()
    {
        var loginId = NewLoginId();
        await Register(loginId);
        var oldToken = await Login(loginId);
        var newToken = await Login(loginId);

        await AssertError(await Get("/api/v1/me", oldToken), HttpStatusCode.Unauthorized, ErrorCodes.SessionReplaced);
        Assert.Equal(HttpStatusCode.OK, (await Get("/api/v1/me", newToken)).StatusCode);
    }

    [Fact]
    public async Task 로그아웃하면_토큰을_쓸_수_없다()
    {
        var loginId = NewLoginId();
        await Register(loginId);
        var token = await Login(loginId);

        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, "/api/v1/me/logout", token)).StatusCode);
        await AssertError(await Get("/api/v1/me", token), HttpStatusCode.Unauthorized, ErrorCodes.SessionExpired);
    }

    [Fact]
    public async Task 닉네임은_규칙을_지키고_다른_사람과_겹칠_수_없다()
    {
        var a = await Login(await Register(NewLoginId()));
        var b = await Login(await Register(NewLoginId()));
        var nickname = "Nick" + Random.Shared.Next(100000, 999999);

        await AssertError(await SetNickname(a, "가"), HttpStatusCode.BadRequest, ErrorCodes.NicknameInvalid);
        await AssertError(await SetNickname(a, "가나다라마바사아자"), HttpStatusCode.BadRequest, ErrorCodes.NicknameInvalid);

        var ok = await SetNickname(a, nickname);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(nickname, (await ok.Content.ReadFromJsonAsync<AccountProfile>())!.Nickname);

        // 대소문자만 달라도 같은 닉네임으로 본다.
        await AssertError(await SetNickname(b, nickname.ToLowerInvariant()), HttpStatusCode.Conflict, ErrorCodes.NicknameTaken);

        // 다시 바꾸는 것은 횟수 제한이 없고, 내가 쓰던 닉네임은 풀린다.
        Assert.Equal(HttpStatusCode.OK, (await SetNickname(a, nickname + "x")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SetNickname(b, nickname)).StatusCode);
    }

    [Fact]
    public async Task 닉네임_확인은_오류_대신_available과_이유를_돌려준다()
    {
        var a = await Login(await Register(NewLoginId()));
        var b = await Login(await Register(NewLoginId()));
        var nickname = "Chk" + Random.Shared.Next(100000, 999999);
        Assert.Equal(HttpStatusCode.OK, (await SetNickname(a, nickname)).StatusCode);

        // 형식이 틀려도 400이 아니라 200 + available=false
        await AssertCheck(b, "", false, ErrorCodes.NicknameInvalid);
        await AssertCheck(b, "가", false, ErrorCodes.NicknameInvalid);

        // 다른 사람이 쓰는 닉네임 (대소문자만 달라도 같은 닉네임)
        await AssertCheck(b, nickname, false, ErrorCodes.NicknameTaken);
        await AssertCheck(b, nickname.ToLowerInvariant(), false, ErrorCodes.NicknameTaken);

        // 내가 지금 쓰는 닉네임과 아무도 안 쓰는 닉네임은 사용 가능
        await AssertCheck(a, nickname, true, null);
        await AssertCheck(b, nickname + "x", true, null);

        // 앞뒤 공백은 정리된 값으로 돌려준다
        var trimmed = await CheckNickname(b, "  " + nickname + "y  ");
        Assert.Equal(nickname + "y", trimmed.Nickname);

        // 로그인 없이는 부를 수 없다
        var anonymous = await _client.GetAsync("/api/v1/me/nickname/check?nickname=" + nickname);
        await AssertError(anonymous, HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task 외형은_JSON_객체를_그대로_저장한다()
    {
        var token = await Login(await Register(NewLoginId()));
        var appearance = JsonSerializer.SerializeToElement(new { hair = 3, color = "#ff8800" });

        var response = await Send(HttpMethod.Put, "/api/v1/me/appearance", token, new SetAppearanceRequest(appearance));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var profile = await (await Get("/api/v1/me", token)).Content.ReadFromJsonAsync<AccountProfile>();
        Assert.Equal(3, profile!.Appearance!.Value.GetProperty("hair").GetInt32());

        var notObject = JsonSerializer.SerializeToElement(42);
        await AssertError(
            await Send(HttpMethod.Put, "/api/v1/me/appearance", token, new SetAppearanceRequest(notObject)),
            HttpStatusCode.BadRequest, ErrorCodes.AppearanceInvalid);
    }

    [Fact]
    public async Task 복구코드로_비밀번호를_바꾸면_새_코드를_받고_기존_로그인은_끊긴다()
    {
        var loginId = NewLoginId();
        var register = await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(loginId, Password));
        var code = (await register.Content.ReadFromJsonAsync<RegisterResponse>())!.RecoveryCode;
        var oldToken = await Login(loginId);

        await AssertError(
            await _client.PostAsJsonAsync("/api/v1/auth/reset-password", new ResetPasswordRequest(loginId, "AAAA-AAAA-AAAA-AAAA", "new-password-1")),
            HttpStatusCode.Unauthorized, ErrorCodes.RecoveryFailed);

        // 소문자·하이픈 없이 입력해도 된다.
        var reset = await _client.PostAsJsonAsync("/api/v1/auth/reset-password",
            new ResetPasswordRequest(loginId, code.Replace("-", "").ToLowerInvariant(), "new-password-1"));
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        var newCode = (await reset.Content.ReadFromJsonAsync<ResetPasswordResponse>())!.RecoveryCode;
        Assert.NotEqual(code, newCode);

        await AssertError(await Get("/api/v1/me", oldToken), HttpStatusCode.Unauthorized, ErrorCodes.SessionExpired);
        await AssertError(
            await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(loginId, Password)),
            HttpStatusCode.Unauthorized, ErrorCodes.LoginFailed);
        await Login(loginId, "new-password-1");

        // 쓴 코드는 다시 쓸 수 없다.
        await AssertError(
            await _client.PostAsJsonAsync("/api/v1/auth/reset-password", new ResetPasswordRequest(loginId, code, "another-password")),
            HttpStatusCode.Unauthorized, ErrorCodes.RecoveryFailed);
    }

    [Fact]
    public async Task 계정을_지우면_로그인이_안되고_아이디와_닉네임이_풀린다()
    {
        var loginId = NewLoginId();
        var token = await Login(await Register(loginId));
        var nickname = "Del" + Random.Shared.Next(100000, 999999);
        await SetNickname(token, nickname);

        await AssertError(
            await Send(HttpMethod.Post, "/api/v1/me/delete", token, new DeleteAccountRequest("wrong-password")),
            HttpStatusCode.Forbidden, ErrorCodes.PasswordMismatch);

        Assert.Equal(HttpStatusCode.NoContent,
            (await Send(HttpMethod.Post, "/api/v1/me/delete", token, new DeleteAccountRequest(Password))).StatusCode);

        await AssertError(await Get("/api/v1/me", token), HttpStatusCode.Unauthorized, ErrorCodes.SessionExpired);
        await AssertError(
            await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(loginId, Password)),
            HttpStatusCode.Unauthorized, ErrorCodes.LoginFailed);

        // 같은 아이디로 다시 가입하고, 같은 닉네임을 바로 쓸 수 있다.
        var newToken = await Login(await Register(loginId));
        Assert.Equal(HttpStatusCode.OK, (await SetNickname(newToken, nickname)).StatusCode);
    }

    // ---- 도우미 ----

    [Fact]
    public async Task 끝난_지_일주일_지난_로그인_기록만_지운다()
    {
        var expiredOld = await SessionOf(expiredDays: 8, revokedDays: null);
        var expiredRecently = await SessionOf(expiredDays: 6, revokedDays: null);
        var revokedOld = await SessionOf(expiredDays: -1, revokedDays: 8);
        var revokedRecently = await SessionOf(expiredDays: -1, revokedDays: 6);
        var loginId = NewLoginId();
        await Register(loginId);
        var token = await Login(loginId);

        var deleted = await factory.Services.GetRequiredService<AccountService>().DeleteOldSessionsAsync(CancellationToken.None);

        Assert.Equal(2, deleted);
        Assert.Equal(0, await CountSessions(expiredOld));
        Assert.Equal(0, await CountSessions(revokedOld));
        Assert.Equal(1, await CountSessions(expiredRecently));
        Assert.Equal(1, await CountSessions(revokedRecently));
        Assert.Equal(HttpStatusCode.OK, (await Get("/api/v1/me", token)).StatusCode);
    }

    // 로그인 하나를 만들어 만료·끊긴 때를 옮기고 아이디를 돌려준다. expiredDays가 음수면 아직 만료 전.
    private async Task<string> SessionOf(int expiredDays, int? revokedDays)
    {
        var loginId = NewLoginId();
        await Register(loginId);
        await Login(loginId);
        await factory.ExecuteSqlAsync(
            """
            UPDATE auth_session s JOIN account a ON a.account_id = s.account_id
            SET s.expires_at = UTC_TIMESTAMP(6) - INTERVAL @Expired DAY, s.revoked_at = UTC_TIMESTAMP(6) - INTERVAL @Revoked DAY
            WHERE a.login_id = @LoginId
            """,
            new { LoginId = loginId, Expired = expiredDays, Revoked = revokedDays });
        return loginId;
    }

    private Task<long> CountSessions(string loginId) => factory.QueryScalarAsync(
        "SELECT COUNT(*) FROM auth_session s JOIN account a ON a.account_id = s.account_id WHERE a.login_id = @LoginId",
        new { LoginId = loginId });

    private static string NewLoginId() => "t" + Guid.NewGuid().ToString("N")[..12];

    private async Task<string> Register(string loginId)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(loginId, Password));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return loginId;
    }

    private async Task<string> Login(string loginId, string password = Password)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(loginId, password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!.Token;
    }

    [Fact]
    public async Task 여러_명이_동시에_처음_로그인해도_모두_성공한다()
    {
        var ids = Enumerable.Range(0, 40).Select(_ => NewLoginId()).ToArray();
        foreach (var id in ids)
        {
            await Register(id);
        }

        var responses = await Task.WhenAll(ids.Select(id => _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(id, Password))));
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
    }

    [Fact]
    public async Task 같은_계정으로_동시에_로그인하면_한_곳만_남는다()
    {
        var loginId = NewLoginId();
        await Register(loginId);
        var tokens = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Login(loginId)));

        var alive = 0;
        foreach (var token in tokens)
        {
            alive += (await Get("/api/v1/me", token)).StatusCode == HttpStatusCode.OK ? 1 : 0;
        }

        Assert.Equal(1, alive);
    }

    [Fact]
    public async Task 자동_로그인하면_만료가_다시_늘어난다()
    {
        var loginId = NewLoginId();
        await Register(loginId);
        var token = await Login(loginId);
        const string mine = "FROM auth_session s JOIN account a ON a.account_id = s.account_id WHERE a.login_id = @loginId";
        await factory.ExecuteSqlAsync(
            "UPDATE auth_session s JOIN account a ON a.account_id = s.account_id SET s.expires_at = UTC_TIMESTAMP(6) + INTERVAL 1 HOUR WHERE a.login_id = @loginId",
            new { loginId });

        var response = await Send(HttpMethod.Post, "/api/v1/me/extend", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(loginId, (await response.Content.ReadFromJsonAsync<AccountProfile>())!.LoginId);
        Assert.InRange(await factory.QueryScalarAsync("SELECT TIMESTAMPDIFF(HOUR, UTC_TIMESTAMP(6), s.expires_at) " + mine, new { loginId }), 166, 168);
    }

    [Fact]
    public async Task 로그아웃한_토큰으로는_자동_로그인할_수_없다()
    {
        var loginId = NewLoginId();
        await Register(loginId);
        var token = await Login(loginId);
        await Send(HttpMethod.Post, "/api/v1/me/logout", token);
        await AssertError(await Send(HttpMethod.Post, "/api/v1/me/extend", token), HttpStatusCode.Unauthorized, ErrorCodes.SessionExpired);
    }

    private Task<HttpResponseMessage> SetNickname(string token, string nickname) =>
        Send(HttpMethod.Put, "/api/v1/me/nickname", token, new SetNicknameRequest(nickname));

    private async Task<NicknameCheckResponse> CheckNickname(string token, string nickname)
    {
        // 한글·공백이 주소에 들어가므로 인코딩한다. (가 → %EA%B0%80)
        var response = await Get("/api/v1/me/nickname/check?nickname=" + Uri.EscapeDataString(nickname), token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<NicknameCheckResponse>())!;
    }

    private async Task AssertCheck(string token, string nickname, bool available, string? reason)
    {
        var result = await CheckNickname(token, nickname);
        Assert.Equal(available, result.Available);
        Assert.Equal(reason, result.Reason);
    }

    private Task<HttpResponseMessage> Get(string path, string token) => Send(HttpMethod.Get, path, token);

    private Task<HttpResponseMessage> Send(HttpMethod method, string path, string token, object? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return _client.SendAsync(request);
    }

    private static async Task AssertError(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiError>();
        Assert.Equal(code, error!.Code);
    }
}
