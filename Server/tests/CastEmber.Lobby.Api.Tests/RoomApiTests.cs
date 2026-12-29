using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CastEmber.Lobby.Api.Accounts;
using CastEmber.Lobby.Api.Infrastructure.Errors;
using CastEmber.Lobby.Api.Rooms;
using CastEmber.Lobby.Api.Worlds;
using Microsoft.Extensions.DependencyInjection;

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
        Assert.Equal(ProjectCE.Core.RoomLimits.MaxPlayers, summary.MaxPlayers); // 게임 쪽 값과 어긋나면 방장의 하트비트가 거절된다
        Assert.False(summary.Locked);

        var join = await Send(HttpMethod.Post, $"/api/v1/rooms/{created.RoomId}/join", guest.Token, new JoinRoomRequest(null));
        Assert.Equal(HttpStatusCode.OK, join.StatusCode);
        var joined = (await join.Content.ReadFromJsonAsync<JoinRoomResponse>())!;
        Assert.Equal(HostAddress, joined.Address);
        Assert.Equal(7777, joined.Port);
        Assert.Equal(0, joined.Seed); // 월드 없이 만든 방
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

        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, heartbeat, host.Token, new RoomHeartbeatRequest(5, 12))).StatusCode);
        var summary = (await FindInList(guest.Token, created.RoomId))!;
        Assert.Equal(5, summary.CurrentPlayers);
        Assert.Equal(12, summary.DaysSurvived);

        // 다 차면 목록에서 빠진다. 목록을 늦게 받은 사람이 참가를 눌러도 막힌다.
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, heartbeat, host.Token, new RoomHeartbeatRequest(6, 12))).StatusCode);
        Assert.Null(await FindInList(guest.Token, created.RoomId));
        await AssertError(
            await Send(HttpMethod.Post, $"/api/v1/rooms/{created.RoomId}/join", guest.Token, new JoinRoomRequest(null)),
            HttpStatusCode.Conflict, ErrorCodes.RoomFull);

        // 최대 인원을 넘는 값은 받지 않는다.
        await AssertError(await Send(HttpMethod.Post, heartbeat, host.Token, new RoomHeartbeatRequest(7, 12)), HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);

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
    public async Task 섬에서_끊긴_참가자는_방장이_돌아오면_비밀번호_없이_돌아간다()
    {
        var host = await NewPlayer();
        var guest = await NewPlayer();
        var stranger = await NewPlayer();
        var worldId = await CreateWorld(host.Token);
        var first = await CreateRoom(host.Token, "튕기는 방", "1234", worldId);
        await Enter(host, guest, first.RoomId, "1234");

        // 방장 소식이 있는 동안(참가자 인터넷만 끊김): 같은 방 참가표를 새로 받는다.
        var ready = await Return(guest.Token, first.RoomId);
        Assert.Equal("ready", ready.State);
        Assert.Equal(HostAddress, ready.Address);
        Assert.Equal(7777, ready.Port);
        Assert.Equal(HttpStatusCode.OK,
            (await Send(HttpMethod.Post, $"/api/v1/rooms/{first.RoomId}/tickets/verify", host.Token, new VerifyTicketRequest(ready.Ticket))).StatusCode);

        // 이 방에서 논 적 없는 사람은 비밀번호를 피해 갈 수 없다.
        await AssertError(await Send(HttpMethod.Post, $"/api/v1/rooms/{first.RoomId}/return", stranger.Token),
            HttpStatusCode.NotFound, ErrorCodes.RoomNotFound);

        // 방장 게임이 꺼짐 → 기다린다. 주소와 참가표는 주지 않는다.
        await LoseHost(first.RoomId);
        var lost = await Return(guest.Token, first.RoomId);
        Assert.Equal("host_lost", lost.State);
        Assert.Null(lost.Address);
        Assert.Null(lost.Ticket);

        // 방장이 다시 켜서 같은 월드로 새 방을 엶 → 출발할 때까지 기다린다. 비밀번호가 바뀌어도 된다.
        var second = await CreateRoom(host.Token, "다시 연 방", "5678", worldId);
        var waiting = await Return(guest.Token, first.RoomId);
        Assert.Equal("waiting", waiting.State);
        Assert.Equal(second.RoomId, waiting.RoomId);

        await Start(host.Token, second.RoomId);
        var back = await Return(guest.Token, first.RoomId);
        Assert.Equal("ready", back.State);
        Assert.Equal(second.RoomId, back.RoomId);
        Assert.Equal(HttpStatusCode.OK,
            (await Send(HttpMethod.Post, $"/api/v1/rooms/{second.RoomId}/tickets/verify", host.Token, new VerifyTicketRequest(back.Ticket))).StatusCode);

        // 또 튕겨서 세 번째 방을 열어도 첫 방 번호로 따라간다.
        await LoseHost(second.RoomId);
        var third = await CreateRoom(host.Token, "또 연 방", null, worldId);
        Assert.Equal(third.RoomId, (await Return(guest.Token, first.RoomId)).RoomId);
    }

    [Fact]
    public async Task 방장이_직접_닫은_방은_다시_열어도_돌아갈_수_없다()
    {
        var host = await NewPlayer();
        var guest = await NewPlayer();
        var worldId = await CreateWorld(host.Token);
        var room = await CreateRoom(host.Token, "닫는 방", null, worldId);
        await Enter(host, guest, room.RoomId, null);

        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, $"/api/v1/rooms/{room.RoomId}/close", host.Token)).StatusCode);
        Assert.Equal("closed", (await Return(guest.Token, room.RoomId)).State);

        var again = await CreateRoom(host.Token, "새로 연 방", null, worldId);
        await Start(host.Token, again.RoomId);
        Assert.Equal("closed", (await Return(guest.Token, room.RoomId)).State);
    }

    [Fact]
    public async Task 방장이_다른_월드를_열면_기다리던_방은_닫힌_것으로_본다()
    {
        var host = await NewPlayer();
        var guest = await NewPlayer();
        var room = await CreateRoom(host.Token, "원래 섬", null, await CreateWorld(host.Token));
        await Enter(host, guest, room.RoomId, null);

        await LoseHost(room.RoomId);
        await CreateRoom(host.Token, "다른 섬", null, await CreateWorld(host.Token));
        Assert.Equal("closed", (await Return(guest.Token, room.RoomId)).State);
    }

    // 참가자가 참가하고, 방장이 참가표를 확인하고, 출발한다.
    [Fact]
    public async Task 여러_명이_동시에_방을_만들어도_모두_성공한다()
    {
        var hosts = new List<Player>();
        for (var i = 0; i < 40; i++)
        {
            hosts.Add(await NewPlayer());
        }

        var responses = await Task.WhenAll(hosts.Select(h => Send(HttpMethod.Post, "/api/v1/rooms", h.Token,
            new CreateRoomRequest("동시에", null, HostAddress, 7777))));
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
    }

    private async Task Enter(Player host, Player guest, long roomId, string? password)
    {
        var join = await Send(HttpMethod.Post, $"/api/v1/rooms/{roomId}/join", guest.Token, new JoinRoomRequest(password));
        var ticket = (await join.Content.ReadFromJsonAsync<JoinRoomResponse>())!.Ticket;
        Assert.Equal(HttpStatusCode.OK,
            (await Send(HttpMethod.Post, $"/api/v1/rooms/{roomId}/tickets/verify", host.Token, new VerifyTicketRequest(ticket))).StatusCode);
        await Start(host.Token, roomId);
    }

    private async Task Start(string token, long roomId) =>
        Assert.Equal(HttpStatusCode.NoContent,
            (await Send(HttpMethod.Post, $"/api/v1/rooms/{roomId}/heartbeat", token, new RoomHeartbeatRequest(1, 0, Started: true))).StatusCode);

    private Task LoseHost(long roomId) => factory.ExecuteSqlAsync(
        "UPDATE room SET last_heartbeat_at = last_heartbeat_at - INTERVAL 1 MINUTE WHERE room_id = @RoomId", new { RoomId = roomId });

    private async Task<ReturnRoomResponse> Return(string token, long roomId)
    {
        var response = await Send(HttpMethod.Post, $"/api/v1/rooms/{roomId}/return", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ReturnRoomResponse>())!;
    }

    private async Task<long> CreateWorld(string token)
    {
        var response = await Send(HttpMethod.Post, "/api/v1/worlds", token, new CreateWorldRequest("섬"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<WorldSummary>())!.WorldId;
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
    public async Task 일주일_지난_방_기록만_지우고_월드는_남긴다()
    {
        var host = await NewPlayer();
        var worldId = await CreateWorld(host.Token);

        // 방장 한 명은 방 하나만 열 수 있어서 방마다 방장을 따로 둔다.
        var closedOld = (await CreateRoom(host.Token, "오래전에 닫힌 방", null, worldId)).RoomId;
        var closedRecently = (await CreateRoom((await NewPlayer()).Token, "며칠 전에 닫힌 방")).RoomId;
        var lostOld = (await CreateRoom((await NewPlayer()).Token, "오래전에 튕긴 방")).RoomId;
        var closedLate = (await CreateRoom((await NewPlayer()).Token, "오래전에 튕기고 방금 닫힌 방")).RoomId;
        var open = (await CreateRoom((await NewPlayer()).Token, "열린 지 오래된 방")).RoomId;
        await Age(closedOld, heartbeatDays: 8, closedDays: 8);
        await Age(closedRecently, heartbeatDays: 6, closedDays: 6);
        await Age(lostOld, heartbeatDays: 8, closedDays: null);
        await Age(closedLate, heartbeatDays: 8, closedDays: 0);
        await Age(open, heartbeatDays: 0, closedDays: null);

        var deleted = await factory.Services.GetRequiredService<RoomService>().DeleteOldAsync(CancellationToken.None);

        Assert.Equal(2, deleted);
        Assert.False(await Exists(closedOld));
        Assert.False(await Exists(lostOld));
        Assert.True(await Exists(closedRecently));
        Assert.True(await Exists(closedLate));
        Assert.True(await Exists(open));
        Assert.Equal(1, await factory.QueryScalarAsync("SELECT COUNT(*) FROM world WHERE world_id = @WorldId", new { WorldId = worldId }));
        Assert.Equal(1, await factory.QueryScalarAsync("SELECT COUNT(*) FROM world_participant WHERE world_id = @WorldId", new { WorldId = worldId }));
    }

    // 만든 지 30일 된 방으로 바꾼다. closedDays가 null이면 닫히지 않은 방.
    private Task Age(long roomId, int heartbeatDays, int? closedDays) => factory.ExecuteSqlAsync(
        """
        UPDATE room SET created_at = created_at - INTERVAL 30 DAY, last_heartbeat_at = last_heartbeat_at - INTERVAL @Heartbeat DAY,
                        closed_at = UTC_TIMESTAMP(6) - INTERVAL @Closed DAY
        WHERE room_id = @RoomId
        """,
        new { RoomId = roomId, Heartbeat = heartbeatDays, Closed = closedDays });

    private async Task<bool> Exists(long roomId) =>
        await factory.QueryScalarAsync("SELECT COUNT(*) FROM room WHERE room_id = @RoomId", new { RoomId = roomId }) == 1;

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

    private async Task<CreateRoomResponse> CreateRoom(string token, string name, string? password = null, long? worldId = null)
    {
        var response = await Send(HttpMethod.Post, "/api/v1/rooms", token, new CreateRoomRequest(name, password, HostAddress, 7777, worldId));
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
