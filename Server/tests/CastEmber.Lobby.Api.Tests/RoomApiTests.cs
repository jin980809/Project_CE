using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CastEmber.Lobby.Api.Accounts;
using CastEmber.Lobby.Api.Infrastructure.Errors;
using CastEmber.Lobby.Api.Rooms;

namespace CastEmber.Lobby.Api.Tests;

/// <summary>
/// 방 API: 방장이 방을 만들고 하트비트를 보내면, 다른 사람이 목록에서 보고 참가해 방장 주소를 받는다.
/// 다른 테스트의 방도 목록에 섞이므로 내가 만든 roomId로만 확인한다.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class RoomApiTests(LobbyApiFactory factory)
{
    private const string Password = "password-1234";
    private const string HostAddress = "192.168.0.12";
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task 방을_만들면_목록에_보이고_참가하면_주소를_받고_닫으면_사라진다()
    {
        var host = await NewPlayer();
        var guest = await NewPlayer();

        var created = await CreateRoom(host.Token, "불꽃 방");
        Assert.True(created.HeartbeatIntervalSeconds > 0);

        var summary = await FindInList(guest.Token, created.RoomId);
        Assert.NotNull(summary);
        Assert.Equal("불꽃 방", summary.Name);
        Assert.Equal(host.Nickname, summary.HostNickname);
        Assert.Equal(1, summary.CurrentPlayers);
        Assert.Equal(4, summary.MaxPlayers);
        Assert.False(summary.Locked);

        var join = await Send(HttpMethod.Post, $"/api/v1/rooms/{created.RoomId}/join", guest.Token, new JoinRoomRequest(null));
        Assert.Equal(HttpStatusCode.OK, join.StatusCode);
        var joined = (await join.Content.ReadFromJsonAsync<JoinRoomResponse>())!;
        Assert.Equal(HostAddress, joined.Address);
        Assert.Equal(7777, joined.Port);
        Assert.False(string.IsNullOrEmpty(joined.Ticket));

        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, $"/api/v1/rooms/{created.RoomId}/close", host.Token)).StatusCode);
        Assert.Null(await FindInList(guest.Token, created.RoomId));
        await AssertError(
            await Send(HttpMethod.Post, $"/api/v1/rooms/{created.RoomId}/join", guest.Token, new JoinRoomRequest(null)),
            HttpStatusCode.NotFound, ErrorCodes.RoomNotFound);
    }

    [Fact]
    public async Task EOS_주소로_만든_방은_참가자가_같은_EOS_주소를_받는다()
    {
        var host = await NewPlayer();
        var guest = await NewPlayer();
        const string eosAddress = "eos:0002a1b2c3d4e5f60718293a4b5c6d7e";

        var create = await Send(HttpMethod.Post, "/api/v1/rooms", host.Token, new CreateRoomRequest("인터넷 방", null, eosAddress, 7777));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = (await create.Content.ReadFromJsonAsync<CreateRoomResponse>())!;

        var join = await Send(HttpMethod.Post, $"/api/v1/rooms/{created.RoomId}/join", guest.Token, new JoinRoomRequest(null));
        Assert.Equal(HttpStatusCode.OK, join.StatusCode);
        var joined = (await join.Content.ReadFromJsonAsync<JoinRoomResponse>())!;
        Assert.Equal(eosAddress, joined.Address);
    }

    [Fact]
    public async Task IP와_EOS_주소를_같이_올리면_참가자가_둘_다_받는다()
    {
        var host = await NewPlayer();
        var guest = await NewPlayer();
        const string eosAddress = "eos:0002a1b2c3d4e5f60718293a4b5c6d7e";

        var create = await Send(HttpMethod.Post, "/api/v1/rooms", host.Token,
            new CreateRoomRequest("둘 다 방", null, HostAddress, 7777, null, eosAddress));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = (await create.Content.ReadFromJsonAsync<CreateRoomResponse>())!;

        var join = await Send(HttpMethod.Post, $"/api/v1/rooms/{created.RoomId}/join", guest.Token, new JoinRoomRequest(null));
        var joined = (await join.Content.ReadFromJsonAsync<JoinRoomResponse>())!;
        Assert.Equal(HostAddress, joined.Address);
        Assert.Equal(eosAddress, joined.OnlineAddress);

        // EOS 주소 없이 만든 방은 OnlineAddress가 비어 있다(예전 방식 그대로)
        var plain = await CreateRoom(host.Token, "IP만 방");
        var plainJoin = await Send(HttpMethod.Post, $"/api/v1/rooms/{plain.RoomId}/join", guest.Token, new JoinRoomRequest(null));
        Assert.Null((await plainJoin.Content.ReadFromJsonAsync<JoinRoomResponse>())!.OnlineAddress);
    }

    [Fact]
    public async Task 방장은_참가표로_들어온_사람의_계정을_확인한다()
    {
        var host = await NewPlayer();
        var guest = await NewPlayer();
        var other = await NewPlayer();
        var created = await CreateRoom(host.Token, "참가표 방");
        var otherRoom = await CreateRoom(other.Token, "다른 방");

        var join = await Send(HttpMethod.Post, $"/api/v1/rooms/{created.RoomId}/join", guest.Token, new JoinRoomRequest(null));
        var ticket = (await join.Content.ReadFromJsonAsync<JoinRoomResponse>())!.Ticket;
        var verifyPath = $"/api/v1/rooms/{created.RoomId}/tickets/verify";

        // 방장이 확인하면 참가자의 계정과 닉네임이 나온다. 섬으로 넘어가며 다시 접속해도 같은 참가표로 확인된다.
        for (int i = 0; i < 2; i++)
        {
            var verify = await Send(HttpMethod.Post, verifyPath, host.Token, new VerifyTicketRequest(ticket));
            Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
            var owner = (await verify.Content.ReadFromJsonAsync<VerifyTicketResponse>())!;
            Assert.Equal(guest.Nickname, owner.Nickname);
            Assert.True(owner.AccountId > 0);
        }

        // 방장이 아니면 확인할 수 없고, 틀린 표·다른 방의 표는 거절한다.
        await AssertError(await Send(HttpMethod.Post, verifyPath, guest.Token, new VerifyTicketRequest(ticket)), HttpStatusCode.Forbidden, ErrorCodes.RoomNotHost);
        await AssertError(await Send(HttpMethod.Post, verifyPath, host.Token, new VerifyTicketRequest("wrong")), HttpStatusCode.BadRequest, ErrorCodes.RoomTicketInvalid);
        await AssertError(await Send(HttpMethod.Post, verifyPath, host.Token, new VerifyTicketRequest(null)), HttpStatusCode.BadRequest, ErrorCodes.RoomTicketInvalid);
        await AssertError(
            await Send(HttpMethod.Post, $"/api/v1/rooms/{otherRoom.RoomId}/tickets/verify", other.Token, new VerifyTicketRequest(ticket)),
            HttpStatusCode.BadRequest, ErrorCodes.RoomTicketInvalid);
    }

    [Fact]
    public async Task 비공개방은_비밀번호가_맞아야_주소를_받는다()
    {
        var host = await NewPlayer();
        var guest = await NewPlayer();
        var created = await CreateRoom(host.Token, "비밀 방", password: "1234");

        Assert.True((await FindInList(guest.Token, created.RoomId))!.Locked);

        var path = $"/api/v1/rooms/{created.RoomId}/join";
        await AssertError(await Send(HttpMethod.Post, path, guest.Token, new JoinRoomRequest(null)), HttpStatusCode.Forbidden, ErrorCodes.RoomPasswordWrong);
        await AssertError(await Send(HttpMethod.Post, path, guest.Token, new JoinRoomRequest("9999")), HttpStatusCode.Forbidden, ErrorCodes.RoomPasswordWrong);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, path, guest.Token, new JoinRoomRequest("1234"))).StatusCode);
    }

    [Fact]
    public async Task 하트비트로_인원과_버틴_일수를_갱신하고_가득_차면_목록에서_빠지고_참가할_수_없다()
    {
        var host = await NewPlayer();
        var guest = await NewPlayer();
        var created = await CreateRoom(host.Token, "꽉 찬 방");
        var heartbeat = $"/api/v1/rooms/{created.RoomId}/heartbeat";

        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, heartbeat, host.Token, new RoomHeartbeatRequest(3, 12))).StatusCode);
        var summary = (await FindInList(guest.Token, created.RoomId))!;
        Assert.Equal(3, summary.CurrentPlayers);
        Assert.Equal(12, summary.DaysSurvived);

        // 다 차면 목록에서 빠진다. 목록을 늦게 받은 사람이 참가를 눌러도 막힌다.
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, heartbeat, host.Token, new RoomHeartbeatRequest(4, 12))).StatusCode);
        Assert.Null(await FindInList(guest.Token, created.RoomId));
        await AssertError(
            await Send(HttpMethod.Post, $"/api/v1/rooms/{created.RoomId}/join", guest.Token, new JoinRoomRequest(null)),
            HttpStatusCode.Conflict, ErrorCodes.RoomFull);

        // 최대 인원을 넘는 값은 받지 않는다.
        await AssertError(await Send(HttpMethod.Post, heartbeat, host.Token, new RoomHeartbeatRequest(5, 12)), HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);

        // 자리가 나면 다시 보인다.
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, heartbeat, host.Token, new RoomHeartbeatRequest(2, 12))).StatusCode);
        Assert.NotNull(await FindInList(guest.Token, created.RoomId));
    }

    [Fact]
    public async Task 출발하면_진행_중으로_보이고_중도_참여할_수_있다()
    {
        var host = await NewPlayer();
        var guest = await NewPlayer();
        var created = await CreateRoom(host.Token, "출발한 방", password: "1234");
        var heartbeat = $"/api/v1/rooms/{created.RoomId}/heartbeat";

        Assert.False((await FindInList(guest.Token, created.RoomId))!.InProgress);

        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, heartbeat, host.Token, new RoomHeartbeatRequest(2, 0, Started: true))).StatusCode);
        Assert.True((await FindInList(guest.Token, created.RoomId))!.InProgress);

        // 한 번 출발하면 started를 빼고 보내도 진행 중으로 남는다.
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, heartbeat, host.Token, new RoomHeartbeatRequest(2, 1))).StatusCode);
        Assert.True((await FindInList(guest.Token, created.RoomId))!.InProgress);

        // 진행 중이어도 빈자리가 있으면 비밀번호로 참가할 수 있다.
        Assert.Equal(HttpStatusCode.OK,
            (await Send(HttpMethod.Post, $"/api/v1/rooms/{created.RoomId}/join", guest.Token, new JoinRoomRequest("1234"))).StatusCode);
    }

    [Fact]
    public async Task 방장만_하트비트와_닫기를_할_수_있다()
    {
        var host = await NewPlayer();
        var other = await NewPlayer();
        var created = await CreateRoom(host.Token, "내 방");

        await AssertError(
            await Send(HttpMethod.Post, $"/api/v1/rooms/{created.RoomId}/heartbeat", other.Token, new RoomHeartbeatRequest(2, 0)),
            HttpStatusCode.Forbidden, ErrorCodes.RoomNotHost);
        await AssertError(
            await Send(HttpMethod.Post, $"/api/v1/rooms/{created.RoomId}/close", other.Token),
            HttpStatusCode.Forbidden, ErrorCodes.RoomNotHost);
    }

    [Fact]
    public async Task 하트비트가_끊긴_방은_목록에서_빠지고_새_방을_만들면_이전_방은_닫힌다()
    {
        var host = await NewPlayer();
        var guest = await NewPlayer();
        var first = await CreateRoom(host.Token, "첫 방");

        // 방장 게임이 꺼져서 하트비트가 오래 안 온 상황
        await factory.ExecuteSqlAsync(
            "UPDATE room SET last_heartbeat_at = last_heartbeat_at - INTERVAL 10 MINUTE WHERE room_id = @RoomId",
            new { first.RoomId });
        Assert.Null(await FindInList(guest.Token, first.RoomId));

        // 다시 켜서 새 방을 만들면 이전 방은 닫히고 새 방만 보인다.
        var second = await CreateRoom(host.Token, "둘째 방");
        Assert.NotNull(await FindInList(guest.Token, second.RoomId));
        await AssertError(
            await Send(HttpMethod.Post, $"/api/v1/rooms/{first.RoomId}/heartbeat", host.Token, new RoomHeartbeatRequest(1, 0)),
            HttpStatusCode.NotFound, ErrorCodes.RoomNotFound);
    }

    [Fact]
    public async Task 방_만들기_입력을_검사한다()
    {
        // 닉네임이 없으면 방을 만들 수 없다 (목록에 방장 닉네임이 보이므로)
        var noNickname = await Login(await Register(NewLoginId()));
        await AssertError(
            await Send(HttpMethod.Post, "/api/v1/rooms", noNickname, new CreateRoomRequest("방", null, HostAddress, 7777)),
            HttpStatusCode.BadRequest, ErrorCodes.NicknameRequired);

        var host = await NewPlayer();
        await AssertError(
            await Send(HttpMethod.Post, "/api/v1/rooms", host.Token, new CreateRoomRequest("  ", null, HostAddress, 7777)),
            HttpStatusCode.BadRequest, ErrorCodes.RoomNameInvalid);
        await AssertError(
            await Send(HttpMethod.Post, "/api/v1/rooms", host.Token, new CreateRoomRequest("방", null, "not-an-ip", 7777)),
            HttpStatusCode.BadRequest, ErrorCodes.RoomAddressInvalid);
        await AssertError(
            await Send(HttpMethod.Post, "/api/v1/rooms", host.Token, new CreateRoomRequest("방", null, HostAddress, 0)),
            HttpStatusCode.BadRequest, ErrorCodes.RoomAddressInvalid);
        await AssertError(
            await Send(HttpMethod.Post, "/api/v1/rooms", host.Token, new CreateRoomRequest("방", null, "eos:1234", 7777)),
            HttpStatusCode.BadRequest, ErrorCodes.RoomAddressInvalid);
        await AssertError(
            await Send(HttpMethod.Post, "/api/v1/rooms", host.Token, new CreateRoomRequest("방", null, HostAddress, 7777, null, "10.0.0.1")),
            HttpStatusCode.BadRequest, ErrorCodes.RoomAddressInvalid);
        await AssertError(
            await Send(HttpMethod.Post, "/api/v1/rooms", host.Token, new CreateRoomRequest("방", null, "eos:" + new string('z', 32), 7777)),
            HttpStatusCode.BadRequest, ErrorCodes.RoomAddressInvalid);

        // 로그인 없이는 목록도 볼 수 없다
        await AssertError(await _client.GetAsync("/api/v1/rooms"), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    private sealed record Player(string Token, string Nickname);

    private async Task<Player> NewPlayer()
    {
        var token = await Login(await Register(NewLoginId()));
        var nickname = "Room" + Random.Shared.Next(100000, 999999);
        var response = await Send(HttpMethod.Put, "/api/v1/me/nickname", token, new SetNicknameRequest(nickname));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return new Player(token, nickname);
    }

    private async Task<CreateRoomResponse> CreateRoom(string token, string name, string? password = null)
    {
        var response = await Send(HttpMethod.Post, "/api/v1/rooms", token, new CreateRoomRequest(name, password, HostAddress, 7777));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CreateRoomResponse>())!;
    }

    private async Task<RoomSummary?> FindInList(string token, long roomId)
    {
        var response = await Send(HttpMethod.Get, "/api/v1/rooms", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var rooms = await response.Content.ReadFromJsonAsync<List<RoomSummary>>();
        return rooms!.SingleOrDefault(r => r.RoomId == roomId);
    }

    private static string NewLoginId() => "r" + Guid.NewGuid().ToString("N")[..12];

    private async Task<string> Register(string loginId)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(loginId, Password));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return loginId;
    }

    private async Task<string> Login(string loginId)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(loginId, Password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!.Token;
    }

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
