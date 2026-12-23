using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using CastEmber.Lobby.Api.Accounts;
using CastEmber.Lobby.Api.Infrastructure.Errors;
using CastEmber.Lobby.Api.Rooms;
using CastEmber.Lobby.Api.Worlds;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CastEmber.Lobby.Api.Tests;

/// <summary>
/// 월드 API: 월드 만들기·삭제, 클라우드 저장본 올리기·받기(번호 규칙), 방과 참여 기록.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class WorldApiTests(LobbyApiFactory factory)
{
    private const string Password = "password-1234";
    private const int GenVersion = 11;
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task 월드는_3개까지_만들고_지우면_다시_만들_수_있다()
    {
        var owner = await NewPlayer();
        var ids = new List<long>();
        for (var i = 1; i <= 3; i++)
        {
            ids.Add((await CreateWorld(owner.Token, $"섬 {i}")).WorldId);
        }

        await AssertError(await Send(HttpMethod.Post, "/api/v1/worlds", owner.Token, new CreateWorldRequest("섬 4")),
            HttpStatusCode.Conflict, ErrorCodes.WorldLimitReached);

        var list = await ListWorlds(owner.Token);
        Assert.Equal(ids, list.Select(w => w.WorldId));
        Assert.All(list, w => Assert.Null(w.Latest));

        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Delete, $"/api/v1/worlds/{ids[0]}", owner.Token)).StatusCode);
        Assert.Equal(2, (await ListWorlds(owner.Token)).Count);
        await CreateWorld(owner.Token, "새 섬");

        await AssertError(await Send(HttpMethod.Post, "/api/v1/worlds", owner.Token, new CreateWorldRequest("  ")),
            HttpStatusCode.BadRequest, ErrorCodes.WorldNameInvalid);
    }

    [Fact]
    public async Task 저장본을_올리고_받으면_같은_파일과_정보가_온다()
    {
        var owner = await NewPlayer();
        var world = await CreateWorld(owner.Token, "저장 섬");
        var file = Gzip("{\"day\":3,\"players\":[]}");

        var uploaded = await Upload(owner.Token, world.WorldId, "latest", file, saveIndex: 5, days: 3);
        Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
        var info = (await uploaded.Content.ReadFromJsonAsync<SaveInfo>())!;
        Assert.Equal(5, info.SaveIndex);
        Assert.Equal(file.Length, info.SizeBytes);
        Assert.Equal(Sha256(file), info.Sha256);

        var download = await Send(HttpMethod.Get, $"/api/v1/worlds/{world.WorldId}/saves/latest", owner.Token);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(file, await download.Content.ReadAsByteArrayAsync());
        Assert.Equal("5", download.Headers.GetValues(WorldEndpoints.SaveIndexHeader).Single());
        Assert.Equal("3", download.Headers.GetValues(WorldEndpoints.DaysSurvivedHeader).Single());
        Assert.Equal(Sha256(file), download.Headers.GetValues(WorldEndpoints.Sha256Header).Single());

        var summary = (await ListWorlds(owner.Token)).Single();
        Assert.Equal(3, summary.DaysSurvived);
        Assert.Equal(5, summary.Latest!.SaveIndex);
        Assert.Null(summary.Morning);

        // 아침 저장본은 아직 없다
        await AssertError(await Send(HttpMethod.Get, $"/api/v1/worlds/{world.WorldId}/saves/morning", owner.Token),
            HttpStatusCode.NotFound, ErrorCodes.SaveNotFound);
    }

    [Fact]
    public async Task 월드를_만들면_서버가_시드를_정하고_저장본을_올리면_생성기_버전이_남는다()
    {
        var owner = await NewPlayer();
        var created = await CreateWorld(owner.Token, "시드 섬");
        Assert.Equal(12345, created.Seed); // 당분간 고정 시드 (WorldOptions.FixedSeed)
        Assert.Equal(0, created.GenVersion);

        var listed = (await ListWorlds(owner.Token)).Single();
        Assert.Equal(created.Seed, listed.Seed);
        Assert.Equal(0, listed.GenVersion);

        Assert.Equal(HttpStatusCode.OK, (await Upload(owner.Token, created.WorldId, "latest", Gzip("{}"), 1, 0, genVersion: 12)).StatusCode);
        var saved = (await ListWorlds(owner.Token)).Single();
        Assert.Equal(created.Seed, saved.Seed);
        Assert.Equal(12, saved.GenVersion);
    }

    [Fact]
    public async Task 탈출했다고_올린_월드는_그_뒤로도_탈출한_섬으로_남는다()
    {
        var owner = await NewPlayer();
        var world = await CreateWorld(owner.Token, "탈출 섬");
        var other = await CreateWorld(owner.Token, "남은 섬");
        Assert.False(world.Escaped);

        // 헤더를 모르는 예전 빌드
        Assert.Equal(HttpStatusCode.OK, (await Upload(owner.Token, world.WorldId, "latest", Gzip("{}"), 1, 0)).StatusCode);
        Assert.All(await ListWorlds(owner.Token), w => Assert.False(w.Escaped));

        Assert.Equal(HttpStatusCode.OK, (await Upload(owner.Token, world.WorldId, "latest", Gzip("{}"), 2, 3, escaped: true)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Upload(owner.Token, world.WorldId, "morning", Gzip("{}"), 3, 4, escaped: false)).StatusCode);

        var worlds = await ListWorlds(owner.Token);
        Assert.True(worlds.Single(w => w.WorldId == world.WorldId).Escaped);
        Assert.False(worlds.Single(w => w.WorldId == other.WorldId).Escaped);
    }

    [Fact]
    public async Task 고정_시드를_0으로_두면_월드마다_무작위_시드를_준다()
    {
        using var random = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(config =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["World:FixedSeed"] = "0" })));
        var client = random.CreateClient();
        var owner = await NewPlayer();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/worlds") { Content = JsonContent.Create(new CreateWorldRequest("무작위 섬")) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.InRange((await response.Content.ReadFromJsonAsync<WorldSummary>())!.Seed, 1, 999_999_999);
    }

    [Fact]
    public async Task 저장_번호가_서버보다_크지_않으면_거절하고_아침_저장은_두_칸을_갱신한다()
    {
        var owner = await NewPlayer();
        var world = await CreateWorld(owner.Token, "번호 섬");
        var id = world.WorldId;

        // 2일차 아침: morning과 latest가 같은 파일, 같은 번호가 된다.
        var morning = Gzip("{\"day\":2,\"time\":\"morning\"}");
        Assert.Equal(HttpStatusCode.OK, (await Upload(owner.Token, id, "morning", morning, 10, 2)).StatusCode);
        var afterMorning = (await ListWorlds(owner.Token)).Single();
        Assert.Equal(10, afterMorning.Latest!.SaveIndex);
        Assert.Equal(10, afterMorning.Morning!.SaveIndex);

        // 같은 날 수동 저장: latest만 바뀐다.
        Assert.Equal(HttpStatusCode.OK, (await Upload(owner.Token, id, "latest", Gzip("{\"day\":2,\"time\":\"noon\"}"), 11, 2)).StatusCode);

        // 다른 PC의 오래된 저장본(번호가 같거나 작음)은 받지 않는다.
        await AssertError(await Upload(owner.Token, id, "latest", Gzip("{\"old\":true}"), 11, 2), HttpStatusCode.Conflict, ErrorCodes.SaveIndexStale);
        await AssertError(await Upload(owner.Token, id, "morning", Gzip("{\"old\":true}"), 9, 2), HttpStatusCode.Conflict, ErrorCodes.SaveIndexStale);

        // 전원 기절 → 아침으로 롤백: 아침 내용을 새 번호(12)로 latest에 올린다. morning 칸은 그대로다.
        Assert.Equal(HttpStatusCode.OK, (await Upload(owner.Token, id, "latest", morning, 12, 2)).StatusCode);
        var afterRollback = (await ListWorlds(owner.Token)).Single();
        Assert.Equal(12, afterRollback.Latest!.SaveIndex);
        Assert.Equal(10, afterRollback.Morning!.SaveIndex);
        Assert.Equal(morning, await (await Send(HttpMethod.Get, $"/api/v1/worlds/{id}/saves/morning", owner.Token)).Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task 잘못된_저장본_요청을_거절한다()
    {
        var owner = await NewPlayer();
        var id = (await CreateWorld(owner.Token, "검사 섬")).WorldId;

        // gzip이 아닌 파일, 빈 파일, 없는 칸, 헤더 없음
        await AssertError(await Upload(owner.Token, id, "latest", Encoding.UTF8.GetBytes("{\"plain\":true}"), 1, 0), HttpStatusCode.BadRequest, ErrorCodes.SaveInvalid);
        await AssertError(await Upload(owner.Token, id, "latest", [], 1, 0), HttpStatusCode.BadRequest, ErrorCodes.SaveInvalid);
        await AssertError(await Upload(owner.Token, id, "noon", Gzip("{}"), 1, 0), HttpStatusCode.BadRequest, ErrorCodes.SaveInvalid);
        await AssertError(await Upload(owner.Token, id, "latest", Gzip("{}"), null, 0), HttpStatusCode.BadRequest, ErrorCodes.SaveInvalid);
        await AssertError(await Upload(owner.Token, id, "latest", Gzip("{}"), 1, 0, genVersion: null), HttpStatusCode.BadRequest, ErrorCodes.SaveInvalid);
        await AssertError(await Upload(owner.Token, id, "latest", Gzip("{}"), 1, 0, genVersion: 0), HttpStatusCode.BadRequest, ErrorCodes.SaveInvalid);

        // 거절된 업로드는 저장본을 남기지 않는다.
        Assert.Null((await ListWorlds(owner.Token)).Single().Latest);
        Assert.Empty(Directory.GetFiles(Path.Combine(factory.SaveRoot, id.ToString())));
    }

    [Fact]
    public async Task 설정한_크기보다_큰_저장본은_거절한다()
    {
        using var small = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(config =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["World:MaxSaveBytes"] = "1024" })));
        var client = small.CreateClient();
        var owner = await NewPlayer();
        var id = (await CreateWorld(owner.Token, "큰 섬")).WorldId;

        var big = Gzip(Convert.ToBase64String(RandomNumberGenerator.GetBytes(4096)));
        await AssertError(await Upload(owner.Token, id, "latest", big, 1, 0, client), HttpStatusCode.RequestEntityTooLarge, ErrorCodes.SaveTooLarge);
    }

    [Fact]
    public async Task 남의_월드는_보이지_않고_저장본도_다룰_수_없다()
    {
        var owner = await NewPlayer();
        var other = await NewPlayer();
        var id = (await CreateWorld(owner.Token, "내 섬")).WorldId;
        Assert.Equal(HttpStatusCode.OK, (await Upload(owner.Token, id, "latest", Gzip("{}"), 1, 0)).StatusCode);

        Assert.Empty(await ListWorlds(other.Token));
        await AssertError(await Upload(other.Token, id, "latest", Gzip("{}"), 2, 0), HttpStatusCode.NotFound, ErrorCodes.WorldNotFound);
        await AssertError(await Send(HttpMethod.Get, $"/api/v1/worlds/{id}/saves/latest", other.Token), HttpStatusCode.NotFound, ErrorCodes.WorldNotFound);
        await AssertError(await Send(HttpMethod.Delete, $"/api/v1/worlds/{id}", other.Token), HttpStatusCode.NotFound, ErrorCodes.WorldNotFound);
        await AssertError(
            await Send(HttpMethod.Post, "/api/v1/rooms", other.Token, new CreateRoomRequest("남의 섬 방", null, "192.168.0.12", 7777, id)),
            HttpStatusCode.NotFound, ErrorCodes.WorldNotFound);

        await AssertError(await _client.GetAsync("/api/v1/worlds"), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task 월드로_연_방에_접속하면_참여_기록이_남고_월드를_지우면_방과_파일이_사라진다()
    {
        var host = await NewPlayer();
        var guest = await NewPlayer();
        var stranger = await NewPlayer();
        var world = await CreateWorld(host.Token, "참여 섬");
        var id = world.WorldId;
        Assert.Equal(HttpStatusCode.OK, (await Upload(host.Token, id, "latest", Gzip("{}"), 1, 7)).StatusCode);

        var created = await Send(HttpMethod.Post, "/api/v1/rooms", host.Token, new CreateRoomRequest("참여 방", null, "192.168.0.12", 7777, id));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var roomId = (await created.Content.ReadFromJsonAsync<CreateRoomResponse>())!.RoomId;

        // 방을 처음 보면 참여 기록이 없고, 버틴 일수는 월드에서 가져온다.
        var before = (await FindRoom(guest.Token, roomId))!;
        Assert.False(before.Joined);
        Assert.Null(before.LastPlayedAt);
        Assert.Equal(7, before.DaysSurvived);

        var join = await Send(HttpMethod.Post, $"/api/v1/rooms/{roomId}/join", guest.Token, new JoinRoomRequest(null));
        Assert.Equal(HttpStatusCode.OK, join.StatusCode);
        // 방을 고르기만 해서는 참여 기록이 남지 않는다. 방장이 참가표를 확인해야(실제로 섬에 접속해야) 남는다.
        Assert.False((await FindRoom(guest.Token, roomId))!.Joined);
        var joined = (await join.Content.ReadFromJsonAsync<JoinRoomResponse>())!;
        // 출발한 방에 온 사람은 이 시드로 섬을 미리 계산한다.
        Assert.NotEqual(0, joined.Seed);
        Assert.Equal(world.Seed, joined.Seed);
        var ticket = joined.Ticket;
        Assert.Equal(HttpStatusCode.OK,
            (await Send(HttpMethod.Post, $"/api/v1/rooms/{roomId}/tickets/verify", host.Token, new VerifyTicketRequest(ticket))).StatusCode);
        var after = (await FindRoom(guest.Token, roomId))!;
        Assert.True(after.Joined);
        Assert.NotNull(after.LastPlayedAt);
        Assert.True((await FindRoom(host.Token, roomId))!.Joined);
        Assert.False((await FindRoom(stranger.Token, roomId))!.Joined);

        Assert.True(Directory.Exists(Path.Combine(factory.SaveRoot, id.ToString())));
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Delete, $"/api/v1/worlds/{id}", host.Token)).StatusCode);
        Assert.Null(await FindRoom(guest.Token, roomId));
        Assert.False(Directory.Exists(Path.Combine(factory.SaveRoot, id.ToString())));
    }

    [Fact]
    public async Task 계정을_지우면_내_월드와_저장_파일도_지워진다()
    {
        var owner = await NewPlayer();
        var id = (await CreateWorld(owner.Token, "사라질 섬")).WorldId;
        Assert.Equal(HttpStatusCode.OK, (await Upload(owner.Token, id, "morning", Gzip("{}"), 1, 0)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent,
            (await Send(HttpMethod.Post, "/api/v1/me/delete", owner.Token, new DeleteAccountRequest(Password))).StatusCode);
        Assert.False(Directory.Exists(Path.Combine(factory.SaveRoot, id.ToString())));
        Assert.Equal(0L, await factory.QueryScalarAsync("SELECT COUNT(*) FROM world WHERE world_id = @Id", new { Id = id }));
    }

    private sealed record Player(string Token, string Nickname);

    [Fact]
    public async Task 오래된_임시_파일만_지우고_저장본은_남긴다()
    {
        var owner = await NewPlayer();
        var world = await CreateWorld(owner.Token, "정리할 섬");
        (await Upload(owner.Token, world.WorldId, "morning", Gzip("{}"), 1, 1)).EnsureSuccessStatusCode();
        var dir = Path.Combine(factory.SaveRoot, world.WorldId.ToString());
        var saved = Directory.GetFiles(dir);
        Assert.Equal(2, saved.Length);
        var old = Path.Combine(dir, "upload-old.tmp");
        var oldCopy = Path.Combine(dir, "upload-old.tmp.morning");
        var uploading = Path.Combine(dir, "upload-now.tmp");
        foreach (var file in new[] { old, oldCopy, uploading })
        {
            await File.WriteAllTextAsync(file, "x");
        }

        // 저장본은 아무리 오래돼도 지우면 안 된다.
        foreach (var file in saved.Append(old).Append(oldCopy))
        {
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-30));
        }

        var deleted = factory.Services.GetRequiredService<ISaveStorage>().DeleteAbandoned(DateTime.UtcNow.AddHours(-24));

        Assert.Equal(2, deleted);
        Assert.Equal(saved.Append(uploading).Order(), Directory.GetFiles(dir).Order());
        File.Delete(uploading);
    }

    private async Task<Player> NewPlayer()
    {
        var loginId = "w" + Guid.NewGuid().ToString("N")[..12];
        Assert.Equal(HttpStatusCode.Created, (await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(loginId, Password))).StatusCode);
        var login = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(loginId, Password));
        var token = (await login.Content.ReadFromJsonAsync<LoginResponse>())!.Token;
        var nickname = "World" + Random.Shared.Next(100000, 999999);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Put, "/api/v1/me/nickname", token, new SetNicknameRequest(nickname))).StatusCode);
        return new Player(token, nickname);
    }

    private async Task<WorldSummary> CreateWorld(string token, string name)
    {
        var response = await Send(HttpMethod.Post, "/api/v1/worlds", token, new CreateWorldRequest(name));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<WorldSummary>())!;
    }

    private async Task<List<WorldSummary>> ListWorlds(string token)
    {
        var response = await Send(HttpMethod.Get, "/api/v1/worlds", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<WorldSummary>>())!;
    }

    private async Task<RoomSummary?> FindRoom(string token, long roomId)
    {
        var rooms = await (await Send(HttpMethod.Get, "/api/v1/rooms", token)).Content.ReadFromJsonAsync<List<RoomSummary>>();
        return rooms!.SingleOrDefault(r => r.RoomId == roomId);
    }

    private Task<HttpResponseMessage> Upload(string token, long worldId, string slot, byte[] file, long? saveIndex, int days, HttpClient? client = null, int? genVersion = GenVersion, bool? escaped = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/worlds/{worldId}/saves/{slot}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (saveIndex is { } index)
        {
            request.Headers.Add(WorldEndpoints.SaveIndexHeader, index.ToString());
        }

        request.Headers.Add(WorldEndpoints.DaysSurvivedHeader, days.ToString());
        if (genVersion is { } gen)
        {
            request.Headers.Add(WorldEndpoints.GenVersionHeader, gen.ToString());
        }

        if (escaped is { } flag)
        {
            request.Headers.Add(WorldEndpoints.EscapedHeader, flag ? "true" : "false");
        }

        request.Content = new ByteArrayContent(file);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/gzip");
        return (client ?? _client).SendAsync(request);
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

    private static byte[] Gzip(string json)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest))
        {
            gzip.Write(Encoding.UTF8.GetBytes(json));
        }

        return output.ToArray();
    }

    private static string Sha256(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    private static async Task AssertError(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiError>();
        Assert.Equal(code, error!.Code);
    }
}
