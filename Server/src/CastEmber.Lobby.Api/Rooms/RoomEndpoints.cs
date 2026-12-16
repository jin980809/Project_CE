using CastEmber.Lobby.Api.Accounts;
using CastEmber.Lobby.Api.Infrastructure.Errors;

namespace CastEmber.Lobby.Api.Rooms;

/// <summary>
/// 방 API 주소 목록. 모두 로그인이 필요하다. 각 주소는 요청을 RoomService로 넘기기만 한다.
/// </summary>
public static class RoomEndpoints
{
    public static void MapRoomEndpoints(this IEndpointRouteBuilder app)
    {
        var rooms = app.MapGroup("/api/v1/rooms")
            .WithTags("Rooms")
            .AddEndpointFilter(AccountEndpoints.RequireSessionAsync)
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status401Unauthorized, typeof(ApiError), ["application/json"]));

        rooms.MapGet("/", async (HttpContext http, RoomService service, CancellationToken ct) =>
                Results.Ok(await service.ListAsync(AccountEndpoints.AccountId(http), ct)))
            .WithSummary("열려 있는 방 목록 (최근에 만든 순). 방장 하트비트가 끊긴 방과 인원이 다 찬 방은 빠진다. inProgress는 출발 여부, joined/lastPlayedAt은 내 참여 기록.")
            .Produces<IReadOnlyList<RoomSummary>>();

        rooms.MapPost("/", async (CreateRoomRequest request, HttpContext http, RoomService service, CancellationToken ct) =>
                Results.Created("/api/v1/rooms", await service.CreateAsync(AccountEndpoints.AccountId(http), request, ct)))
            .WithSummary("방 만들기 (방장). Mirror StartHost 뒤에 부른다. 내가 열어 둔 이전 방은 닫힌다. worldId는 내 월드여야 한다.")
            .Produces<CreateRoomResponse>(StatusCodes.Status201Created)
            .Produces<ApiError>(StatusCodes.Status400BadRequest);

        // 비공개방 비밀번호를 대입해 보지 못하게 가입·로그인과 같은 요청 수 제한을 건다.
        rooms.MapPost("/{roomId:long}/join", async (long roomId, JoinRoomRequest request, HttpContext http, RoomService service, CancellationToken ct) =>
                Results.Ok(await service.JoinAsync(AccountEndpoints.AccountId(http), roomId, request, ct)))
            .RequireRateLimiting(AccountEndpoints.AuthRateLimitPolicy)
            .WithSummary("방 참가. 비밀번호가 맞으면 방장 주소와 참가표를 돌려준다. 그 주소로 Mirror StartClient, 접속할 때 참가표를 방장에게 내민다.")
            .Produces<JoinRoomResponse>()
            .Produces<ApiError>(StatusCodes.Status403Forbidden)
            .Produces<ApiError>(StatusCodes.Status404NotFound)
            .Produces<ApiError>(StatusCodes.Status409Conflict);

        rooms.MapPost("/{roomId:long}/return", async (long roomId, HttpContext http, RoomService service, CancellationToken ct) =>
                Results.Ok(await service.ReturnAsync(AccountEndpoints.AccountId(http), roomId, ct)))
            .WithSummary("섬에서 끊긴 참가자가 돌아가기. 방 상태(closed/host_lost/waiting/ready)를 돌려주고, ready면 비밀번호 없이 방장 주소와 참가표를 준다. 이 방에서 놀던 사람만.")
            .Produces<ReturnRoomResponse>()
            .Produces<ApiError>(StatusCodes.Status404NotFound);

        rooms.MapPost("/{roomId:long}/tickets/verify", async (long roomId, VerifyTicketRequest request, HttpContext http, RoomService service, CancellationToken ct) =>
                Results.Ok(await service.VerifyTicketAsync(AccountEndpoints.AccountId(http), roomId, request, ct)))
            .WithSummary("참가표 확인 (방장). 접속해 온 사람이 내민 참가표의 주인(계정 번호, 닉네임)을 돌려주고 월드 참여 기록을 남긴다.")
            .Produces<VerifyTicketResponse>()
            .Produces<ApiError>(StatusCodes.Status400BadRequest)
            .Produces<ApiError>(StatusCodes.Status403Forbidden)
            .Produces<ApiError>(StatusCodes.Status404NotFound);

        rooms.MapPost("/{roomId:long}/heartbeat", async (long roomId, RoomHeartbeatRequest request, HttpContext http, RoomService service, CancellationToken ct) =>
            {
                await service.HeartbeatAsync(AccountEndpoints.AccountId(http), roomId, request, ct);
                return Results.NoContent();
            })
            .WithSummary("방장 하트비트. 인원과 버틴 일수를 갱신하고, started가 true면 출발(진행 중)로 기록한다. 방을 만들 때 받은 주기로 보낸다.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ApiError>(StatusCodes.Status403Forbidden)
            .Produces<ApiError>(StatusCodes.Status404NotFound);

        rooms.MapPost("/{roomId:long}/close", async (long roomId, HttpContext http, RoomService service, CancellationToken ct) =>
            {
                await service.CloseAsync(AccountEndpoints.AccountId(http), roomId, ct);
                return Results.NoContent();
            })
            .WithSummary("방 닫기 (방장). 게임을 끝낼 때 부른다. 못 부르고 꺼져도 하트비트가 끊기면 목록에서 빠진다.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ApiError>(StatusCodes.Status403Forbidden)
            .Produces<ApiError>(StatusCodes.Status404NotFound);
    }
}
