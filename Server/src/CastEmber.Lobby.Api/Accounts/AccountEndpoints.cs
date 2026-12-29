using CastEmber.Lobby.Api.Infrastructure.Errors;

namespace CastEmber.Lobby.Api.Accounts;

/// <summary>
/// 계정 API 주소 목록. 각 주소는 요청을 AccountService로 넘기기만 한다.
/// </summary>
public static class AccountEndpoints
{
    public const string AuthRateLimitPolicy = "auth";

    private const string AccountIdItem = "ce.accountId";
    private const string TokenItem = "ce.token";

    public static void MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        // 로그인 없이 부르는 주소. 비밀번호 대입을 늦추려고 IP당 요청 수를 제한한다.
        var auth = app.MapGroup("/api/v1/auth")
            .WithTags("Auth")
            .RequireRateLimiting(AuthRateLimitPolicy);

        auth.MapPost("/register", async (RegisterRequest request, AccountService accounts, CancellationToken ct) =>
                Results.Created("/api/v1/me", await accounts.RegisterAsync(request, ct)))
            .WithSummary("회원가입. 응답의 recoveryCode는 이때 한 번만 받을 수 있다.")
            .Produces<RegisterResponse>(StatusCodes.Status201Created)
            .Produces<ApiError>(StatusCodes.Status400BadRequest)
            .Produces<ApiError>(StatusCodes.Status409Conflict);

        auth.MapPost("/login", async (LoginRequest request, AccountService accounts, CancellationToken ct) =>
                Results.Ok(await accounts.LoginAsync(request, ct)))
            .WithSummary("로그인. 같은 계정의 이전 로그인은 끊긴다.")
            .Produces<LoginResponse>()
            .Produces<ApiError>(StatusCodes.Status401Unauthorized);

        auth.MapPost("/reset-password", async (ResetPasswordRequest request, AccountService accounts, CancellationToken ct) =>
                Results.Ok(await accounts.ResetPasswordAsync(request, ct)))
            .WithSummary("복구 코드로 비밀번호 재설정. 새 복구 코드를 돌려준다.")
            .Produces<ResetPasswordResponse>()
            .Produces<ApiError>(StatusCodes.Status400BadRequest)
            .Produces<ApiError>(StatusCodes.Status401Unauthorized);

        // 로그인한 사용자만 부르는 주소. Authorization: Bearer <토큰> 헤더가 필요하다.
        var me = app.MapGroup("/api/v1/me")
            .WithTags("Me")
            .AddEndpointFilter(RequireSessionAsync)
            // 문서에 "모든 주소가 401을 줄 수 있음"을 표시한다. (그룹에는 Produces<T>를 바로 붙일 수 없다)
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status401Unauthorized, typeof(ApiError), ["application/json"]));

        me.MapGet("/", async (HttpContext http, AccountService accounts, CancellationToken ct) =>
                Results.Ok(await accounts.GetProfileAsync(AccountId(http), ct)))
            .WithSummary("내 계정 정보. nickname이 null이면 닉네임 설정 화면으로 보낸다.")
            .Produces<AccountProfile>();

        me.MapPut("/nickname", async (SetNicknameRequest request, HttpContext http, AccountService accounts, CancellationToken ct) =>
                Results.Ok(await accounts.SetNicknameAsync(AccountId(http), request, ct)))
            .WithSummary("닉네임 설정·변경. 횟수 제한 없음.")
            .Produces<AccountProfile>()
            .Produces<ApiError>(StatusCodes.Status400BadRequest)
            .Produces<ApiError>(StatusCodes.Status409Conflict);

        me.MapPut("/appearance", async (SetAppearanceRequest request, HttpContext http, AccountService accounts, CancellationToken ct) =>
                Results.Ok(await accounts.SetAppearanceAsync(AccountId(http), request, ct)))
            .WithSummary("외형 저장. 내용(JSON 객체)은 클라이언트가 정하고 서버는 그대로 보관한다.")
            .Produces<AccountProfile>()
            .Produces<ApiError>(StatusCodes.Status400BadRequest);

        me.MapPost("/extend", async (HttpContext http, AccountService accounts, CancellationToken ct) =>
                Results.Ok(await accounts.ExtendSessionAsync(AccountId(http), Token(http), ct)))
            .WithSummary("자동 로그인. 저장해 둔 토큰이 살아 있으면 만료를 지금부터 다시 세고 내 계정 정보를 돌려준다.")
            .Produces<AccountProfile>();

        me.MapPost("/logout", async (HttpContext http, AccountService accounts, CancellationToken ct) =>
            {
                await accounts.LogoutAsync(Token(http), ct);
                return Results.NoContent();
            })
            .WithSummary("로그아웃.")
            .Produces(StatusCodes.Status204NoContent);

        // DELETE는 본문을 못 받는 클라이언트·프록시가 있어서 POST로 받는다.
        me.MapPost("/delete", async (DeleteAccountRequest request, HttpContext http, AccountService accounts, CancellationToken ct) =>
            {
                await accounts.DeleteAccountAsync(AccountId(http), request, ct);
                return Results.NoContent();
            })
            .WithSummary("계정 삭제. 비밀번호를 다시 받는다. 아이디와 닉네임은 바로 풀린다.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ApiError>(StatusCodes.Status403Forbidden);

        // 쿼리스트링 ?nickname=... 은 같은 이름의 파라미터로 자동으로 들어온다.
        me.MapGet("/nickname/check", async (string? nickname, HttpContext http, AccountService accounts, CancellationToken ct) =>
                Results.Ok(await accounts.CheckNicknameAsync(AccountId(http), nickname, ct)))
            .WithSummary("닉네임 사용 가능 여부 확인. 쓸 수 없으면 available=false와 reason(NICKNAME_INVALID / NICKNAME_PROFANITY / NICKNAME_TAKEN). 내 현재 닉네임은 available=true.")
            .Produces<NicknameCheckResponse>();
    }

    /// <summary>Bearer 토큰을 확인해 계정 번호를 HttpContext에 넣는다. 실패하면 401 JSON.</summary>
    internal static async ValueTask<object?> RequireSessionAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var header = http.Request.Headers.Authorization.ToString();
        const string prefix = "Bearer ";
        if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || header.Length == prefix.Length)
        {
            throw new ApiException(401, ErrorCodes.Unauthorized, "로그인이 필요합니다.");
        }

        var token = header[prefix.Length..].Trim();
        var accounts = http.RequestServices.GetRequiredService<AccountService>();
        http.Items[AccountIdItem] = await accounts.AuthenticateAsync(token, http.RequestAborted);
        http.Items[TokenItem] = token;
        return await next(context);
    }

    internal static long AccountId(HttpContext http) => (long)http.Items[AccountIdItem]!;

    private static string Token(HttpContext http) => (string)http.Items[TokenItem]!;
}
