using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using ProjectCE.Core.Api;

namespace CastEmber.Lobby.Api.Tests;

/// <summary>
/// 방장 PC 저장 시스템(Assets/_Project/Core/Scripts/Save): 저장 파일, 칸 등록, 로컬 저장소, 열기 판단, 업로드·되감기.
/// SaveRegistry가 전역이라 이 클래스 안에서만 쓰고, 테스트마다 비운다. (xUnit은 한 클래스 안 테스트를 차례로 돌린다)
/// </summary>
public sealed class WorldSaveTests : IDisposable
{
    private const int Gen = 11;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ce-local-saves-" + Guid.NewGuid().ToString("N"));

    public WorldSaveTests() => SaveRegistry.Clear();

    public void Dispose()
    {
        SaveRegistry.Clear();
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    // ---- 저장 파일 ----

    [Fact]
    public void 저장_파일은_머리와_칸을_그대로_되돌려_주고_날짜처럼_보이는_글자도_바꾸지_않는다()
    {
        var save = NewSave(7);
        save.Sections["build"] = new SaveSectionData { Version = 2, Data = JObject.Parse("{\"note\":\"2026-12-08T00:00:00Z\",\"n\":3}") };

        var bytes = WorldSaveFile.Write(save);
        Assert.Equal(0x1f, bytes[0]);
        var read = WorldSaveFile.Read(bytes);

        Assert.Equal(7, read.SaveIndex);
        Assert.Equal(42, read.WorldId);
        Assert.Equal(123456789, read.Seed);
        Assert.Equal(Gen, read.GenVersion);
        Assert.Equal(save.SavedAt, read.SavedAt);
        Assert.Equal(2, read.Sections["build"].Version);
        Assert.Equal(JTokenType.String, read.Sections["build"].Data!["note"]!.Type);
        Assert.Equal("2026-12-08T00:00:00Z", (string)read.Sections["build"].Data!["note"]!);
    }

    [Fact]
    public void 깨진_파일과_모르는_형식은_읽지_않는다()
    {
        Assert.Throws<SaveFileException>(() => WorldSaveFile.Read([1, 2, 3]));
        var bytes = WorldSaveFile.Write(NewSave(1));
        Assert.Throws<SaveFileException>(() => WorldSaveFile.Read(bytes[..(bytes.Length / 2)]));

        var future = NewSave(1);
        future.Format = WorldSaveData.CurrentFormat + 1;
        Assert.Throws<SaveFileException>(() => WorldSaveFile.Read(WorldSaveFile.Write(future)));
    }

    // ---- 칸 등록 ----

    [Fact]
    public void 칸은_Order_순서로_되살리고_저장본에_없는_칸은_null로_부른다()
    {
        var log = new List<string>();
        var players = new FakeSection("players", SaveOrder.Players, log) { Value = 1 };
        var clock = new FakeSection("world.clock", SaveOrder.Clock, log) { Value = 2 };
        var escape = new FakeSection("escape", SaveOrder.Escape, log) { Value = 3 };
        SaveRegistry.Register(players);
        SaveRegistry.Register(clock);
        SaveRegistry.Register(escape);

        var save = NewSave(1);
        var problems = new List<string>();
        SaveRegistry.CaptureInto(save, problems);
        save.Sections.Remove("escape");

        players.Value = clock.Value = escape.Value = 99;
        SaveRegistry.RestoreFrom(save, problems);

        Assert.Empty(problems);
        Assert.Equal(["restore world.clock", "restore players", "restore escape(null)"], log.Where(l => l.StartsWith("restore")));
        Assert.Equal(1, players.Value);
        Assert.Equal(2, clock.Value);
        Assert.Equal(0, escape.Value);
    }

    [Fact]
    public void 한_칸이_실패해도_다른_칸은_계속하고_이전_내용과_모르는_칸은_남긴다()
    {
        var good = new FakeSection("good", 1, null) { Value = 5 };
        var bad = new FakeSection("bad", 2, null) { Throw = true };
        SaveRegistry.Register(good);
        SaveRegistry.Register(bad);

        var save = NewSave(1);
        save.Sections["bad"] = new SaveSectionData { Version = 1, Data = new JValue(77) };
        save.Sections["future.feature"] = new SaveSectionData { Version = 1, Data = new JValue("keep") };
        var problems = new List<string>();
        SaveRegistry.CaptureInto(save, problems);

        Assert.Single(problems);
        Assert.Equal(5, (int)save.Sections["good"].Data!);
        Assert.Equal(77, (int)save.Sections["bad"].Data!);
        Assert.Equal("keep", (string)save.Sections["future.feature"].Data!);

        problems.Clear();
        SaveRegistry.RestoreFrom(save, problems);
        Assert.Single(problems);
        Assert.Equal(5, good.Value);
    }

    [Fact]
    public void 더_새_칸_형식은_되살리지_않고_같은_Id_중복_등록은_막는다()
    {
        var section = new FakeSection("build", 1, null) { Value = 3 };
        SaveRegistry.Register(section);
        var save = NewSave(1);
        save.Sections["build"] = new SaveSectionData { Version = 9, Data = new JValue(100) };
        var problems = new List<string>();

        SaveRegistry.RestoreFrom(save, problems);
        Assert.Single(problems);
        Assert.Equal(3, section.Value);

        Assert.Throws<InvalidOperationException>(() => SaveRegistry.Register(new FakeSection("build", 1, null)));
        SaveRegistry.Register(section); // 같은 객체 다시 등록은 괜찮다
    }

    // ---- 로컬 저장소 ----

    [Fact]
    public void 로컬_저장소는_번호를_남기고_깨진_파일이면_직전_파일을_읽는다()
    {
        var dir = Path.Combine(_root, "store");
        var store = new LocalSaveStore(dir);
        store.Write(SaveSlot.Latest, WorldSaveFile.Write(NewSave(3)));
        store.Write(SaveSlot.Latest, WorldSaveFile.Write(NewSave(4)));
        Assert.Equal(4, store.Index.Latest);
        Assert.Equal(Gen, store.Index.GenVersion);
        Assert.Equal(5, store.NextIndex());
        Assert.Equal(6, store.NextIndex());

        // 본 파일이 깨지면 .bak(번호 3)을 읽는다.
        File.WriteAllBytes(Path.Combine(dir, "latest.sav"), [0x1f, 0x8b, 0, 0]);
        Assert.Equal(3, store.Read(SaveSlot.Latest)!.SaveIndex);

        // 깨진 파일은 쓰지 않는다.
        Assert.Throws<SaveFileException>(() => store.Write(SaveSlot.Latest, [1, 2, 3]));
    }

    [Fact]
    public void index_json이_없어지면_저장_파일에서_다시_만든다()
    {
        var dir = Path.Combine(_root, "rebuild");
        var store = new LocalSaveStore(dir);
        store.Write(SaveSlot.Morning, WorldSaveFile.Write(NewSave(8)));
        store.Write(SaveSlot.Latest, WorldSaveFile.Write(NewSave(9)));
        store.MarkUploaded(SaveSlot.Latest, 9);
        File.Delete(Path.Combine(dir, "index.json"));

        var reopened = new LocalSaveStore(dir);
        Assert.Equal(9, reopened.Index.Latest);
        Assert.Equal(8, reopened.Index.Morning);
        Assert.Equal(9, reopened.Index.Highest);
        Assert.Equal(0, reopened.Index.UploadedLatest); // 올린 기록은 모르니 다시 올린다
    }

    // ---- 열기 판단 ----

    [Theory]
    [InlineData(0, 0, 0, 0, SaveSource.NewIsland, false, false, false)]
    [InlineData(10, 8, 5, 5, SaveSource.Cloud, true, false, false)]
    [InlineData(10, 8, 0, 8, SaveSource.Cloud, false, false, false)]
    [InlineData(10, 8, 12, 11, SaveSource.Local, false, true, true)]
    [InlineData(10, 8, 12, 8, SaveSource.Local, false, false, true)]
    [InlineData(10, 8, 10, 8, SaveSource.Local, false, false, false)]
    [InlineData(10, 8, 10, 4, SaveSource.Local, true, false, false)]   // 최신은 같고 아침만 클라우드가 새것 → 아침만 받는다
    public void 번호를_비교해_쓸_저장본과_올릴_칸을_정한다(
        long cloudLatest, long cloudMorning, long localLatest, long localMorning,
        SaveSource source, bool downloadMorning, bool uploadMorning, bool uploadLatest)
    {
        var world = World(cloudLatest, cloudMorning, Gen);
        var plan = SaveOpenPlan.Decide(world, new LocalSaveIndex { Latest = localLatest, Morning = localMorning, GenVersion = Gen }, Gen);

        Assert.False(plan.Blocked);
        Assert.Equal(source, plan.Source);
        Assert.Equal(downloadMorning, plan.DownloadMorning);
        Assert.Equal(uploadMorning, plan.UploadMorning);
        Assert.Equal(uploadLatest, plan.UploadLatest);
    }

    [Fact]
    public void 쓸_저장본의_생성기_버전이_다르면_열지_않는다()
    {
        Assert.True(SaveOpenPlan.Decide(World(5, 5, 10), new LocalSaveIndex(), Gen).Blocked);
        Assert.True(SaveOpenPlan.Decide(World(0, 0, 0), new LocalSaveIndex { Latest = 3, GenVersion = 10 }, Gen).Blocked);
        // 저장본이 없으면 생성기 버전과 상관없이 새 섬
        Assert.False(SaveOpenPlan.Decide(World(0, 0, 0), new LocalSaveIndex(), Gen).Blocked);
    }

    // ---- 전체 흐름 (목업 서버) ----

    [Fact]
    public async Task 아침_저장을_올리면_다른_PC가_받아서_같은_상태로_연다()
    {
        var api = await LoggedInMock();
        var world = await api.CreateWorldAsync("흐름 섬");
        var section = new FakeSection("build", SaveOrder.Build, null) { Value = 1 };
        SaveRegistry.Register(section);

        // PC A: 새 섬 → 아침 저장 → 올림 → 낮에 한 번 더 로컬 저장(아직 안 올림)
        var a = new WorldSaveSession(api, world, new LocalSaveStore(Path.Combine(_root, "pcA")), Gen);
        Assert.Null(await a.OpenAsync());
        Assert.Equal(SaveSource.NewIsland, a.Plan.Source);
        a.SaveLocal(morning: true, daysSurvived: 1);
        await a.UploadPendingAsync();
        section.Value = 2;
        a.SaveLocal(morning: false, daysSurvived: 1);
        await a.UploadPendingAsync();
        Assert.Empty(a.Problems);

        var cloud = (await api.ListWorldsAsync()).Single();
        Assert.Equal(1, cloud.Morning!.SaveIndex);
        Assert.Equal(2, cloud.Latest!.SaveIndex);
        Assert.Equal(Gen, cloud.GenVersion);

        // PC B: 클라우드가 더 새것 → 두 칸 다 받는다
        section.Value = 0;
        var b = new WorldSaveSession(api, cloud, new LocalSaveStore(Path.Combine(_root, "pcB")), Gen);
        var opened = await b.OpenAsync();
        Assert.Equal(SaveSource.Cloud, b.Plan.Source);
        Assert.True(b.Plan.DownloadMorning);
        SaveRegistry.RestoreFrom(opened!, b.Problems);
        Assert.Equal(2, section.Value);
        Assert.Equal(1, b.Store.Read(SaveSlot.Morning)!.SaveIndex);

        // 다음 저장 번호는 클라우드보다 크다
        Assert.Equal(3, b.SaveLocal(false, 1).SaveIndex);

        // 생성기 버전이 바뀐 게임에서는 열지 않는다
        var c = new WorldSaveSession(api, cloud, new LocalSaveStore(Path.Combine(_root, "pcC")), Gen + 1);
        await Assert.ThrowsAsync<SaveFileException>(() => c.OpenAsync());
    }

    [Fact]
    public async Task 탈출_표시는_저장본에_남아_나중에_올려도_서버에_알려지고_되감아도_꺼지지_않는다()
    {
        var api = await LoggedInMock();
        var world = await api.CreateWorldAsync("탈출 섬");
        var dir = Path.Combine(_root, "escaped");
        var session = new WorldSaveSession(api, world, new LocalSaveStore(dir), Gen);
        await session.OpenAsync();
        session.SaveLocal(morning: true, daysSurvived: 1);
        await session.UploadPendingAsync();
        Assert.False((await api.ListWorldsAsync()).Single().Escaped);

        // 탈출하고 저장했지만 올리지 못한 채 게임이 꺼졌다
        session.MarkEscaped();
        session.SaveLocal(morning: false, daysSurvived: 1);

        var again = new WorldSaveSession(api, (await api.ListWorldsAsync()).Single(), new LocalSaveStore(dir), Gen);
        var opened = await again.OpenAsync();
        Assert.True(opened!.Escaped);
        Assert.True(again.RollbackToMorning()!.Escaped);
        await again.UploadPendingAsync();
        Assert.True((await api.ListWorldsAsync()).Single().Escaped);
    }

    [Fact]
    public async Task 전원_기절하면_아침_상태로_되돌리고_번호는_계속_올라간다()
    {
        var api = await LoggedInMock();
        var world = await api.CreateWorldAsync("되감기 섬");
        var section = new FakeSection("players", SaveOrder.Players, null) { Value = 10 };
        SaveRegistry.Register(section);
        var session = new WorldSaveSession(api, world, new LocalSaveStore(Path.Combine(_root, "rollback")), Gen);
        await session.OpenAsync();

        Assert.Null(session.RollbackToMorning()); // 아침 저장 전에는 되돌릴 것이 없다
        session.Problems.Clear();

        session.SaveLocal(morning: true, daysSurvived: 2);   // 번호 1
        section.Value = 55;
        session.SaveLocal(morning: false, daysSurvived: 2);  // 번호 2

        var rolled = session.RollbackToMorning();
        Assert.NotNull(rolled);
        Assert.Equal(10, section.Value);
        Assert.Equal(3, rolled!.SaveIndex);
        Assert.Equal(3, session.Store.Index.Latest);
        Assert.Equal(1, session.Store.Index.Morning);

        // 되감은 최신 칸(3)도 올라간다. 아침 칸(1)은 최신(3)보다 먼저 올린다.
        await session.UploadPendingAsync();
        var cloud = (await api.ListWorldsAsync()).Single();
        Assert.Equal(3, cloud.Latest!.SaveIndex);
        Assert.Equal(1, cloud.Morning!.SaveIndex);
    }

    [Fact]
    public async Task 다른_PC가_더_큰_번호를_올렸으면_거절을_기록만_한다()
    {
        var api = await LoggedInMock();
        var world = await api.CreateWorldAsync("경쟁 섬");
        SaveRegistry.Register(new FakeSection("build", 1, null));
        var session = new WorldSaveSession(api, world, new LocalSaveStore(Path.Combine(_root, "stale")), Gen);
        await session.OpenAsync();

        await api.UploadSaveAsync(world.WorldId, SaveSlot.Latest, WorldSaveFile.Write(NewSave(50, world.WorldId)), 50, 0, Gen);
        session.SaveLocal(false, 0);
        await session.UploadPendingAsync();

        Assert.Contains(session.Problems, p => p.Contains("더 새 저장본"));
        Assert.Equal(50, (await api.ListWorldsAsync()).Single().Latest!.SaveIndex);
    }

    // ---- 검증 보고서(12/08) 회귀 테스트 ----

    [Fact]
    public void 머리_필수_값이_빠진_파일은_깨진_것으로_본다()
    {
        var noWorld = NewSave(1);
        noWorld.WorldId = 0;
        Assert.Throws<SaveFileException>(() => WorldSaveFile.Read(WorldSaveFile.Write(noWorld)));

        var noGen = NewSave(1);
        noGen.GenVersion = 0;
        Assert.Throws<SaveFileException>(() => WorldSaveFile.Read(WorldSaveFile.Write(noGen)));
    }

    [Fact]
    public void 오래된_index_json은_실제_파일_번호에_맞추고_번호는_줄이지_않는다()
    {
        var dir = Path.Combine(_root, "stale-index");
        var store = new LocalSaveStore(dir);
        store.Write(SaveSlot.Latest, WorldSaveFile.Write(NewSave(3)));
        // index.json은 3인데 파일만 5로 바뀐 상황(쓰기 중단 흉내)
        File.WriteAllBytes(Path.Combine(dir, "latest.sav"), WorldSaveFile.Write(NewSave(5)));

        var reopened = new LocalSaveStore(dir);
        Assert.Equal(5, reopened.Index.Latest);
        Assert.Equal(6, reopened.NextIndex());

        // 파일이 모두 깨지면 Latest는 0(→ 클라우드에서 받음), 이미 쓴 번호는 그대로
        File.WriteAllBytes(Path.Combine(dir, "latest.sav"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(dir, "latest.sav.bak"), [1, 2, 3]);
        var broken = new LocalSaveStore(dir);
        Assert.Equal(0, broken.Index.Latest);
        Assert.Equal(6, broken.Index.Highest);
    }

    [Fact]
    public async Task 번호가_같아도_로컬_파일이_깨졌으면_클라우드에서_받는다()
    {
        var api = await LoggedInMock();
        var world = await api.CreateWorldAsync("복구 섬");
        SaveRegistry.Register(new FakeSection("build", 1, null) { Value = 4 });
        var a = new WorldSaveSession(api, world, new LocalSaveStore(Path.Combine(_root, "repairA")), Gen);
        await a.OpenAsync();
        a.SaveLocal(false, 0);
        a.SaveLocal(false, 0);
        await a.UploadPendingAsync();
        var cloud = (await api.ListWorldsAsync()).Single();
        Assert.Equal(2, cloud.Latest!.SaveIndex);

        // 같은 폴더(번호 2)에서 본 파일이 깨지고 .bak(번호 1)만 남음 → 1이 아니라 클라우드 2를 연다
        var dir = Path.Combine(_root, "repairA");
        File.WriteAllBytes(Path.Combine(dir, "latest.sav"), [0x1f, 0x8b, 0, 0]);
        var again = new WorldSaveSession(api, cloud, new LocalSaveStore(dir), Gen);
        var opened = await again.OpenAsync();
        Assert.Equal(SaveSource.Cloud, again.Plan.Source);
        Assert.Equal(2, opened!.SaveIndex);
        Assert.Equal(3, again.SaveLocal(false, 0).SaveIndex);
    }

    [Fact]
    public async Task 받은_파일이_서버_기록과_다르면_로컬을_덮지_않는다()
    {
        var api = await LoggedInMock();
        var world = await api.CreateWorldAsync("검사 섬");
        SaveRegistry.Register(new FakeSection("build", 1, null));
        var dir = Path.Combine(_root, "verify");
        var local = new LocalSaveStore(dir);
        local.Write(SaveSlot.Latest, WorldSaveFile.Write(NewSave(3, world.WorldId)));

        // 서버 번호는 10인데 파일 안 번호는 7
        await api.UploadSaveAsync(world.WorldId, SaveSlot.Latest, WorldSaveFile.Write(NewSave(7, world.WorldId)), 10, 0, Gen);
        var cloud = (await api.ListWorldsAsync()).Single();
        var session = new WorldSaveSession(api, cloud, local, Gen);
        await Assert.ThrowsAsync<SaveFileException>(() => session.OpenAsync());
        Assert.Equal(3, new LocalSaveStore(dir).Read(SaveSlot.Latest)!.SaveIndex);

        // 다른 월드의 파일도 덮기 전에 거부
        await api.UploadSaveAsync(world.WorldId, SaveSlot.Latest, WorldSaveFile.Write(NewSave(11, world.WorldId + 1000)), 11, 0, Gen);
        cloud = (await api.ListWorldsAsync()).Single();
        session = new WorldSaveSession(api, cloud, new LocalSaveStore(dir), Gen);
        await Assert.ThrowsAsync<SaveFileException>(() => session.OpenAsync());
        Assert.Equal(3, new LocalSaveStore(dir).Read(SaveSlot.Latest)!.SaveIndex);
    }

    [Fact]
    public async Task 되감기는_다른_월드의_아침_파일이나_칸_실패면_저장하지_않는다()
    {
        var api = await LoggedInMock();
        var world = await api.CreateWorldAsync("안전 되감기 섬");
        var section = new FakeSection("players", SaveOrder.Players, null) { Value = 1 };
        SaveRegistry.Register(section);
        var session = new WorldSaveSession(api, world, new LocalSaveStore(Path.Combine(_root, "safe-rollback")), Gen);
        await session.OpenAsync();
        session.SaveLocal(false, 0); // 최신 1

        // 아침 칸에 다른 월드 파일
        session.Store.Write(SaveSlot.Morning, WorldSaveFile.Write(NewSave(1, world.WorldId + 1000)));
        Assert.Null(session.RollbackToMorning());
        Assert.Equal(1, session.Store.Index.Latest);

        // 아침은 정상인데 다른 칸이 되살리기 실패
        session.SaveLocal(true, 0); // 최신·아침 2
        SaveRegistry.Register(new FakeSection("broken", SaveOrder.Escape, null) { Throw = true });
        session.Problems.Clear();
        Assert.Null(session.RollbackToMorning());
        Assert.Equal(2, session.Store.Index.Latest);
        Assert.Contains(session.Problems, p => p.Contains("저장하지 않았습니다"));
    }

    [Fact]
    public async Task 올리는_도중_새로_저장한_것도_같은_업로드에서_올린다()
    {
        var api = await LoggedInMock();
        var world = await api.CreateWorldAsync("이어 올리기 섬");
        SaveRegistry.Register(new FakeSection("build", 1, null));
        var session = new WorldSaveSession(api, world, new LocalSaveStore(Path.Combine(_root, "coalesce")), Gen);
        await session.OpenAsync();
        session.SaveLocal(false, 0); // 1

        api.DelayMilliseconds = 150;
        var first = session.UploadPendingAsync();
        session.SaveLocal(false, 0); // 2 (1을 올리는 중)
        var second = session.UploadPendingAsync();
        Assert.Same(first, second);
        await second;

        Assert.Equal(2, session.Store.Index.UploadedLatest);
        api.DelayMilliseconds = 0;
        Assert.Equal(2, (await api.ListWorldsAsync()).Single().Latest!.SaveIndex);
    }

    [Fact]
    public async Task 아는_서버_번호보다_작은_칸은_보내지_않고_409를_반복하지_않는다()
    {
        var api = await LoggedInMock();
        var world = await api.CreateWorldAsync("반복 섬");
        SaveRegistry.Register(new FakeSection("build", 1, null));
        await api.UploadSaveAsync(world.WorldId, SaveSlot.Latest, WorldSaveFile.Write(NewSave(5, world.WorldId)), 5, 0, Gen);

        // 로컬: 아침 4, 최신 6 (아직 안 올림). 서버 최신은 5.
        var dir = Path.Combine(_root, "known-server");
        var store = new LocalSaveStore(dir);
        store.Write(SaveSlot.Morning, WorldSaveFile.Write(NewSave(4, world.WorldId)));
        store.Write(SaveSlot.Latest, WorldSaveFile.Write(NewSave(6, world.WorldId)));
        var session = new WorldSaveSession(api, (await api.ListWorldsAsync()).Single(), new LocalSaveStore(dir), Gen);
        await session.OpenAsync();
        await session.UploadPendingAsync();
        Assert.Empty(session.Problems); // 아침 4는 보내지 않았다(보냈다면 409)
        Assert.Equal(6, (await api.ListWorldsAsync()).Single().Latest!.SaveIndex);

        // 다른 PC가 더 큰 번호(20)를 올림 → 7은 한 번 거절되고, 다시 불러도 같은 번호를 또 보내지 않는다
        await api.UploadSaveAsync(world.WorldId, SaveSlot.Latest, WorldSaveFile.Write(NewSave(20, world.WorldId)), 20, 0, Gen);
        session.SaveLocal(false, 0);
        await session.UploadPendingAsync();
        await session.UploadPendingAsync();
        Assert.Single(session.Problems);
    }

    // ---- 도우미 ----

    private static WorldSaveData NewSave(long index, long worldId = 42) => new()
    {
        WorldId = worldId,
        SaveIndex = index,
        Seed = 123456789,
        GenVersion = Gen,
        DaysSurvived = 1,
        SavedAt = new DateTimeOffset(2026, 12, 8, 3, 4, 5, TimeSpan.Zero),
    };

    private static WorldSummary World(long latest, long morning, int gen) => new()
    {
        WorldId = 42,
        Seed = 1,
        GenVersion = gen,
        Latest = latest > 0 ? new SaveInfo { SaveIndex = latest } : null,
        Morning = morning > 0 ? new SaveInfo { SaveIndex = morning } : null,
    };

    private static async Task<MockLobbyApi> LoggedInMock()
    {
        var api = new MockLobbyApi { DelayMilliseconds = 0 };
        await api.RegisterAsync("saver", "password-1234");
        await api.LoginAsync("saver", "password-1234");
        return api;
    }

    private sealed class FakeSection(string id, int order, List<string>? log) : ISaveSection
    {
        public int Value { get; set; }

        public bool Throw { get; init; }

        public string Id => id;

        public int Version => 1;

        public int Order => order;

        public JToken Capture()
        {
            if (Throw) throw new InvalidOperationException("일부러 실패");
            return new JValue(Value);
        }

        public void Restore(JToken data, int version)
        {
            if (Throw) throw new InvalidOperationException("일부러 실패");
            log?.Add(data == null ? $"restore {id}(null)" : $"restore {id}");
            Value = data == null ? 0 : (int)data;
        }
    }
}
