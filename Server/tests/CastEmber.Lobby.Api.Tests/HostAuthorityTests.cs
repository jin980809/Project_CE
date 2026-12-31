using ProjectCE.Core;
using ProjectCE.Features.HostAuthority;

namespace CastEmber.Lobby.Api.Tests;

/// <summary>방장 판정(Unity 쪽 Features/HostAuthority)의 가방 사본과 버리기 판정을 Unity 없이 검사한다.</summary>
public class HostAuthorityTests
{
    private const int Slots = 25; // 퀵슬롯 5 + 가방 20 (PlayerInventory 기본)

    // 재료는 20개, 도구(돌도끼)는 1개씩 쌓인다고 가정.
    private static int Stack(ResourceType type) => type == ResourceType.StoneAxe ? 1 : 20;

    private static HostPlayer PlayerWith(params (int Slot, ResourceType Type, int Count)[] items)
    {
        var player = new HostPlayer(1, Slots, Stack);
        var types = new int[Slots];
        var counts = new int[Slots];
        foreach (var (slot, type, count) in items)
        {
            types[slot] = (int)type;
            counts[slot] = count;
        }
        Assert.True(player.AcceptReport(0, types, counts));
        return player;
    }

    // ---- 가방 사본 ----

    [Fact]
    public void Bag_add_fills_same_type_then_first_empty_like_player_inventory()
    {
        var bag = new HostBag(Slots, Stack);
        Assert.Equal(15, bag.Add(ResourceType.Wood, 15));
        Assert.Equal(10, bag.Add(ResourceType.Wood, 10)); // 0번 칸 20까지 채우고 남은 5는 1번 칸
        Assert.Equal(20, bag.CountAt(0));
        Assert.Equal(5, bag.CountAt(1));
        Assert.Equal(1, bag.Add(ResourceType.StoneAxe, 1));
        Assert.Equal(ResourceType.StoneAxe, bag.TypeAt(2));
        Assert.Equal(25, bag.Count(ResourceType.Wood));
    }

    [Fact]
    public void Bag_add_stops_when_full()
    {
        var bag = new HostBag(2, Stack);
        Assert.Equal(40, bag.Add(ResourceType.Stone, 100));
        Assert.Equal(0, bag.Add(ResourceType.Wood, 1));
    }

    [Fact]
    public void Bag_load_rejects_wrong_size_negative_overstack_and_unknown_type()
    {
        var bag = new HostBag(Slots, Stack);
        Assert.False(bag.Load(new int[Slots - 1], new int[Slots - 1]));

        var types = new int[Slots];
        var counts = new int[Slots];
        counts[0] = -1;
        Assert.False(bag.Load(types, counts));

        counts[0] = 21; // 재료 한 칸 최대 20
        Assert.False(bag.Load(types, counts));

        types[0] = 9999; // 없는 종류
        counts[0] = 1;
        Assert.False(bag.Load(types, counts));

        Assert.Equal(0, bag.Revision); // 실패한 덮어쓰기는 아무것도 바꾸지 않는다
    }

    [Fact]
    public void Bag_snapshot_roundtrips_through_load()
    {
        var bag = new HostBag(Slots, Stack);
        bag.Add(ResourceType.Wood, 7);
        bag.Add(ResourceType.StoneAxe, 1);
        bag.Snapshot(out var types, out var counts);

        var copy = new HostBag(Slots, Stack);
        Assert.True(copy.Load(types, counts));
        Assert.Equal(7, copy.Count(ResourceType.Wood));
        Assert.Equal(1, copy.Count(ResourceType.StoneAxe));
    }

    // ---- 버리기 판정 (B6) ----

    [Fact]
    public void Drop_allowed_when_slot_has_enough()
    {
        var player = PlayerWith((0, ResourceType.Stone, 3));
        Assert.True(DropRule.Check(player, 0, 3, 1f).Ok);
        Assert.Equal(3, DropRule.Apply(player, 0, 3));
        Assert.True(player.Bag.IsEmpty(0));
    }

    [Fact]
    public void Drop_more_than_owned_is_rejected()
    {
        var player = PlayerWith((0, ResourceType.Stone, 3));
        var verdict = DropRule.Check(player, 0, 999, 1f);
        Assert.False(verdict.Ok);
        Assert.Equal(RejectReasons.NotEnough, verdict.Reason);
    }

    [Theory]
    [InlineData(-1, 1, RejectReasons.BadSlot)]
    [InlineData(Slots, 1, RejectReasons.BadSlot)]
    [InlineData(0, 0, RejectReasons.BadAmount)]
    [InlineData(0, -5, RejectReasons.BadAmount)]
    [InlineData(1, 1, RejectReasons.SlotEmpty)]
    public void Drop_bad_input_is_rejected(int slot, int amount, string reason)
    {
        var player = PlayerWith((0, ResourceType.Stone, 3));
        Assert.Equal(reason, DropRule.Check(player, slot, amount, 1f).Reason);
    }

    [Theory]
    [InlineData(DropRule.MaxDistance + .1f, RejectReasons.TooFar)]
    [InlineData(float.NaN, RejectReasons.BadValue)]
    [InlineData(float.PositiveInfinity, RejectReasons.BadValue)]
    public void Drop_far_or_bad_position_is_rejected(float distance, string reason)
    {
        var player = PlayerWith((0, ResourceType.Stone, 3));
        Assert.Equal(reason, DropRule.Check(player, 0, 1, distance).Reason);
    }

    [Fact]
    public void Drop_before_bag_is_known_is_rejected()
    {
        var player = new HostPlayer(1, Slots, Stack);
        Assert.Equal(RejectReasons.BagUnknown, DropRule.Check(player, 0, 1, 0f).Reason);
        Assert.Equal(RejectReasons.BagUnknown, DropRule.Check(null, 0, 1, 0f).Reason);
    }

    // ---- 복사 막기: 요청 번호와 보고 순서 ----

    [Fact]
    public void Same_request_id_is_handled_once()
    {
        var player = PlayerWith((0, ResourceType.Stone, 3));
        Assert.True(player.TryBegin(1));
        Assert.False(player.TryBegin(1)); // 재전송
        Assert.False(player.TryBegin(0)); // 더 오래된 번호
        Assert.True(player.TryBegin(2));
    }

    [Fact]
    public void Stale_report_cannot_refill_a_dropped_slot()
    {
        // 철 대신 돌 3개. 방장이 1번 요청(3개 버리기)을 허락해 사본에서 뺐다.
        var player = PlayerWith((0, ResourceType.Stone, 3));
        Assert.True(player.TryBegin(1));
        DropRule.Apply(player, 0, 3);

        // 참가자가 결과를 적용하기 전에 보낸 보고(적용한 요청 0)에는 아직 돌 3개가 있다. 받으면 또 버릴 수 있다(복사).
        var types = new int[Slots];
        var counts = new int[Slots];
        types[0] = (int)ResourceType.Stone;
        counts[0] = 3;
        Assert.False(player.AcceptReport(0, types, counts));
        Assert.True(player.Bag.IsEmpty(0));
        Assert.Equal(RejectReasons.SlotEmpty, DropRule.Check(player, 0, 3, 1f).Reason);

        // 결과를 적용한 뒤 보고(적용한 요청 1)는 받는다.
        counts[0] = 0;
        Assert.True(player.AcceptReport(1, types, counts));
    }

    // ---- 손 닿는 거리 ----

    [Theory]
    [InlineData(0f, true)]
    [InlineData(4f, true)]
    [InlineData(4.01f, false)]
    [InlineData(float.NaN, false)]
    [InlineData(float.PositiveInfinity, false)]
    public void Reach_allows_within_limit_only(float distance, bool ok)
    {
        var verdict = ReachRule.Check(distance, ReachRule.Chest);
        Assert.Equal(ok, verdict.Ok);
    }

    // ---- 들어온 것 장부 ----

    private static (int[] Types, int[] Counts) Bag(params (int Slot, ResourceType Type, int Count)[] items)
    {
        var types = new int[Slots];
        var counts = new int[Slots];
        foreach (var (slot, type, count) in items)
        {
            types[slot] = (int)type;
            counts[slot] = count;
        }
        return (types, counts);
    }

    [Fact]
    public void Granted_gain_is_explained_and_extra_is_flagged()
    {
        var player = PlayerWith((0, ResourceType.Wood, 2));
        player.Grant(ResourceType.Wood, 3, 0f); // 방장이 줍기를 허락함

        var unexplained = new List<(ResourceType Type, int Amount)>();
        var (types, counts) = Bag((0, ResourceType.Wood, 5));
        Assert.True(player.AcceptReport(0, types, counts, 1f, unexplained));
        Assert.Empty(unexplained);

        // 허락 없이 돌 4개가 생기면 설명 안 되는 증가로 잡는다(관찰만, 보고는 받아들임).
        (types, counts) = Bag((0, ResourceType.Wood, 5), (1, ResourceType.Stone, 4));
        Assert.True(player.AcceptReport(0, types, counts, 2f, unexplained));
        Assert.Equal(new[] { (ResourceType.Stone, 4) }, unexplained);
    }

    [Fact]
    public void Grant_is_used_once_and_expires()
    {
        var player = PlayerWith();
        player.Grant(ResourceType.Wood, 3, 0f);
        var unexplained = new List<(ResourceType Type, int Amount)>();

        // 장부의 3개보다 2개 더 늘었다.
        var (types, counts) = Bag((0, ResourceType.Wood, 5));
        player.AcceptReport(0, types, counts, 1f, unexplained);
        Assert.Equal(new[] { (ResourceType.Wood, 2) }, unexplained);

        // 기다리는 시간이 지난 장부는 지운다.
        unexplained.Clear();
        player.Grant(ResourceType.Wood, 3, 2f);
        (types, counts) = Bag((0, ResourceType.Wood, 8));
        player.AcceptReport(0, types, counts, 2f + HostPlayer.CreditSeconds + 1f, unexplained);
        Assert.Equal(new[] { (ResourceType.Wood, 3) }, unexplained);
    }

    [Fact]
    public void Thrown_arrows_coming_back_are_explained_but_not_more_than_left()
    {
        var player = PlayerWith((0, ResourceType.Arrow, 10));
        var unexplained = new List<(ResourceType Type, int Amount)>();

        // 9발 쏘고(빠짐), 나중에 박힌 화살 9개를 주웠다(돌아옴).
        var (types, counts) = Bag((0, ResourceType.Arrow, 1));
        player.AcceptReport(0, types, counts, 1f, unexplained);
        (types, counts) = Bag((0, ResourceType.Arrow, 10));
        player.AcceptReport(0, types, counts, 600f, unexplained);
        Assert.Empty(unexplained);

        // 빠진 것보다 많이 돌아오면 그 차이는 모르는 증가.
        (types, counts) = Bag((0, ResourceType.Arrow, 12));
        player.AcceptReport(0, types, counts, 601f, unexplained);
        Assert.Equal(new[] { (ResourceType.Arrow, 2) }, unexplained);
    }

    [Fact]
    public void Returned_items_expire_and_other_items_never_return()
    {
        var player = PlayerWith((0, ResourceType.Spear, 1), (1, ResourceType.Wood, 5));
        var unexplained = new List<(ResourceType Type, int Amount)>();

        var (types, counts) = Bag();
        player.AcceptReport(0, types, counts, 1f, unexplained);
        // 나무는 되돌아오는 물건이 아니다(태우기·넣기 등으로 빠진 것).
        (types, counts) = Bag((1, ResourceType.Wood, 5));
        player.AcceptReport(0, types, counts, 2f, unexplained);
        Assert.Equal(new[] { (ResourceType.Wood, 5) }, unexplained);

        unexplained.Clear();
        (types, counts) = Bag((0, ResourceType.Spear, 1), (1, ResourceType.Wood, 5));
        player.AcceptReport(0, types, counts, 2f + ReturnRule.Seconds + 1f, unexplained);
        Assert.Equal(new[] { (ResourceType.Spear, 1) }, unexplained);
    }

    [Fact]
    public void Cancelled_kit_dropped_on_ground_is_explained_once()
    {
        var player = PlayerWith((0, ResourceType.CampfireKit, 1));
        var (types, counts) = Bag();
        player.AcceptReport(0, types, counts, 1f);

        // 설치를 그만뒀는데 가방이 차서 발밑에 떨어졌다.
        Assert.Equal(HostPlayer.SpawnVerdict.Explained, player.CheckSpawn(ResourceType.CampfireKit, 1, 2f));
        Assert.Equal(HostPlayer.SpawnVerdict.Unknown, player.CheckSpawn(ResourceType.CampfireKit, 1, 3f));
    }

    [Fact]
    public void Water_scoop_is_explained_only_by_spent_bowls()
    {
        var player = PlayerWith((0, ResourceType.Bowl, 2));
        var unexplained = new List<(ResourceType Type, int Amount)>();

        // 그릇 1개 → 바닷물 1잔: 물 뜨기.
        var (types, counts) = Bag((0, ResourceType.Bowl, 1), (1, ResourceType.SeaWater, 1));
        Assert.True(player.AcceptReport(0, types, counts, 1f, unexplained));
        Assert.Empty(unexplained);

        // 그릇은 그대로인데 연못 물 2잔이 늘면 설명 안 되는 증가.
        (types, counts) = Bag((0, ResourceType.Bowl, 1), (1, ResourceType.SeaWater, 1), (2, ResourceType.PondWater, 2));
        Assert.True(player.AcceptReport(0, types, counts, 2f, unexplained));
        Assert.Equal(new[] { (ResourceType.PondWater, 2) }, unexplained);
    }

    [Fact]
    public void Bottle_works_like_a_bowl_but_only_for_its_own_water()
    {
        var player = PlayerWith((0, ResourceType.BottlePureWater, 1), (1, ResourceType.Bowl, 1));
        var unexplained = new List<(ResourceType Type, int Amount)>();

        // 마시면 빈 물통이 남고, 그 물통으로 다시 뜬다.
        var (types, counts) = Bag((0, ResourceType.Bottle, 1), (1, ResourceType.Bowl, 1));
        Assert.True(player.AcceptReport(0, types, counts, 1f, unexplained));
        (types, counts) = Bag((0, ResourceType.BottleSeaWater, 1), (1, ResourceType.Bowl, 1));
        Assert.True(player.AcceptReport(0, types, counts, 2f, unexplained));
        Assert.Empty(unexplained);

        // 그릇을 쓰고 물통에 든 물이 늘면 설명이 안 된다.
        (types, counts) = Bag((0, ResourceType.BottleSeaWater, 2));
        Assert.True(player.AcceptReport(0, types, counts, 3f, unexplained));
        Assert.Equal(new[] { (ResourceType.BottleSeaWater, 1) }, unexplained);
    }

    // ---- 내구도 (12-14) ----

    private static List<(ResourceType Type, int Was, int Now)> ReportAxes(HostPlayer player, float now, params int[] axes)
    {
        var types = new int[Slots];
        var counts = new int[Slots];
        var durabilities = new int[Slots];
        for (int i = 0; i < axes.Length; i++)
        {
            types[i] = (int)ResourceType.StoneAxe;
            counts[i] = 1;
            durabilities[i] = axes[i];
        }
        var repaired = new List<(ResourceType Type, int Was, int Now)>();
        Assert.True(player.AcceptReport(0, types, counts, now, null, durabilities, repaired));
        return repaired;
    }

    [Fact]
    public void Worn_tools_may_swap_and_break_but_not_recover()
    {
        var player = new HostPlayer(1, Slots, Stack);
        Assert.Empty(ReportAxes(player, 1f, 100, 40));
        Assert.Empty(ReportAxes(player, 2f, 40, 99)); // 자리 바꿈 + 닳음
        Assert.Equal(new[] { (ResourceType.StoneAxe, 99, 120) }, ReportAxes(player, 3f, 40, 120));
        Assert.Empty(ReportAxes(player, 4f, 40)); // 하나가 부서짐
        Assert.Equal(40, player.Bag.DurabilityAt(0));
    }

    [Fact]
    public void Granted_tools_explain_higher_durability()
    {
        var player = new HostPlayer(1, Slots, Stack);
        ReportAxes(player, 1f, 10);
        player.GrantUsed(ResourceType.StoneAxe, 1, 2f, 80);
        Assert.Empty(ReportAxes(player, 3f, 10, 80));

        ReportAxes(player, 4f, 10);
        player.Grant(ResourceType.StoneAxe, 1, 5f); // 만든 것은 새것
        Assert.Empty(ReportAxes(player, 6f, 10, 150));
    }

    [Fact]
    public void Arrow_hit_counts_when_bow_broke_on_that_shot()
    {
        var player = PlayerWith((0, ResourceType.Bow, 1));
        var (types, counts) = Bag();
        Assert.True(player.AcceptReport(0, types, counts, 1f));
        Assert.True(player.HasOrJustHad(ResourceType.Bow, 2f));
        Assert.False(player.HasOrJustHad(ResourceType.Bow, 600f));
    }

    // ---- 제작 (C8) ----

    [Fact]
    public void Craft_needs_materials_in_host_copy()
    {
        var costs = new[] { new ResourceCost(ResourceType.Wood, 4), new ResourceCost(ResourceType.Stone, 2) };
        var player = PlayerWith((0, ResourceType.Wood, 3), (1, ResourceType.Stone, 5));
        Assert.Equal(RejectReasons.NotEnough, CraftRule.Check(player, costs, false, float.PositiveInfinity).Reason);

        player = PlayerWith((0, ResourceType.Wood, 2), (3, ResourceType.Wood, 2), (1, ResourceType.Stone, 5));
        Assert.True(CraftRule.Check(player, costs, false, float.PositiveInfinity).Ok);
        CraftRule.Apply(player, costs);
        Assert.Equal(0, player.Bag.Count(ResourceType.Wood));
        Assert.Equal(3, player.Bag.Count(ResourceType.Stone));
    }

    [Fact]
    public void Workbench_recipe_needs_bench_in_reach()
    {
        var costs = new[] { new ResourceCost(ResourceType.Wood, 1) };
        var player = PlayerWith((0, ResourceType.Wood, 1));
        Assert.Equal(RejectReasons.NoWorkbench, CraftRule.Check(player, costs, true, float.PositiveInfinity).Reason);
        Assert.Equal(RejectReasons.NoWorkbench, CraftRule.Check(player, costs, true, ReachRule.Workbench + 1f).Reason);
        Assert.True(CraftRule.Check(player, costs, true, 1f).Ok);
        Assert.Equal(RejectReasons.BagUnknown, CraftRule.Check(new HostPlayer(1, Slots, Stack), costs, false, 0f).Reason);
    }

    [Fact]
    public void Long_grant_waits_for_craft_result()
    {
        var player = PlayerWith();
        player.Grant(ResourceType.Wood, 1, 0f, 100f);
        var unexplained = new List<(ResourceType Type, int Amount)>();
        var (types, counts) = Bag((0, ResourceType.Wood, 1));
        player.AcceptReport(0, types, counts, 90f, unexplained);
        Assert.Empty(unexplained);
    }

    // ---- 채집 (C1) ----

    [Fact]
    public void Spawn_from_denied_harvest_is_blocked_and_allowed_one_is_explained()
    {
        var player = PlayerWith();
        player.ExpectSpawn(ResourceType.Wood, 3, 0f, allowed: true);
        player.ExpectSpawn(ResourceType.Stone, 2, 0f, allowed: false);

        // 채집물은 1개씩 튀어나온다.
        Assert.Equal(HostPlayer.SpawnVerdict.Explained, player.CheckSpawn(ResourceType.Wood, 1, 1f));
        Assert.Equal(HostPlayer.SpawnVerdict.Explained, player.CheckSpawn(ResourceType.Wood, 2, 1f));
        Assert.Equal(HostPlayer.SpawnVerdict.Unknown, player.CheckSpawn(ResourceType.Wood, 1, 1f));
        Assert.Equal(HostPlayer.SpawnVerdict.Blocked, player.CheckSpawn(ResourceType.Stone, 1, 1f));
        Assert.Equal(HostPlayer.SpawnVerdict.Blocked, player.CheckSpawn(ResourceType.Stone, 1, 1f));
        Assert.Equal(HostPlayer.SpawnVerdict.Unknown, player.CheckSpawn(ResourceType.Stone, 1, 1f));

        // 시간이 지난 장부는 지운다.
        player.ExpectSpawn(ResourceType.Stone, 1, 10f, allowed: false);
        Assert.Equal(HostPlayer.SpawnVerdict.Unknown, player.CheckSpawn(ResourceType.Stone, 1, 10f + HostPlayer.SpawnSeconds + 1f));
    }
    // ---- 동물 공격 (B7) ----

    [Theory]
    [InlineData(2f, 6.3f, 1f, 99f, true, false, null)]                    // 창으로 바로 앞
    [InlineData(20f, 6.3f, 1f, 99f, true, false, RejectReasons.TooFar)]   // 창인데 20m
    [InlineData(2f, 6.3f, 1f, 99f, false, true, RejectReasons.NoWeapon)]  // 창 힘인데 창이 없음
    [InlineData(100f, 50f, 1f, 99f, false, true, null)]                   // 활로 100m
    [InlineData(200f, 50f, 1f, 99f, false, true, RejectReasons.TooFar)]   // 활로 200m
    [InlineData(100f, 50f, 1f, 99f, true, false, RejectReasons.NoWeapon)] // 화살 힘인데 활이 없음
    [InlineData(100f, 500f, 1f, 99f, true, true, RejectReasons.BadValue)] // 말도 안 되는 힘
    [InlineData(2f, 6.3f, 30f, 99f, true, true, RejectReasons.BadValue)]  // 맞은 자리가 동물과 멂
    [InlineData(2f, 6.3f, 1f, .1f, true, true, RejectReasons.TooFast)]    // 너무 빨리 또 맞힘
    public void Animal_hit_checks_range_weapon_point_and_interval(float distance, float blow, float gap, float since, bool spear, bool bow, string? reason)
    {
        var verdict = HuntRule.Check(distance, blow, gap, since, spear, bow);
        Assert.Equal(reason == null, verdict.Ok);
        if (reason != null) Assert.Equal(reason, verdict.Reason);
    }

    [Fact]
    public void Hit_interval_is_per_animal()
    {
        var player = PlayerWith();
        Assert.True(float.IsPositiveInfinity(player.SinceHit(7, 0f)));
        player.NoteHit(7, 1f);
        Assert.Equal(.5f, player.SinceHit(7, 1.5f), 3);
        Assert.True(float.IsPositiveInfinity(player.SinceHit(8, 1.5f)));
    }

    // ---- 위치 (B1) ----

    [Fact]
    public void Trusted_position_follows_normal_running()
    {
        var p = new TrustedPosition();
        p.Follow(0, 0, 0, 0);
        // 0.1초에 0.56m(달리기) → 그대로 따라감
        Assert.False(p.Follow(0.56f, 1, 0, 0.1f));
        Assert.Equal(0.56f, p.X, 3);
        Assert.Equal(1f, p.Y, 3); // 높이는 그대로
        Assert.Equal(0f, p.Lag, 3);
    }

    [Fact]
    public void Trusted_position_lags_behind_teleport_then_catches_up()
    {
        var p = new TrustedPosition();
        p.Follow(0, 0, 0, 0);
        // 한 프레임에 50m: 9m/s × 0.1초 = 0.9m만 따라가고 한 번만 알린다.
        Assert.True(p.Follow(50, 0, 0, 0.1f));
        Assert.Equal(0.9f, p.X, 3);
        Assert.False(p.Follow(50, 0, 0, 0.1f));
        // 몇 초 뒤에는 따라잡는다(게임 안의 짧은 이동은 저절로 풀림).
        for (int i = 0; i < 60; i++) p.Follow(50, 0, 0, 0.1f);
        Assert.Equal(50f, p.X, 3);
        Assert.Equal(0f, p.Lag, 3);
    }

    [Fact]
    public void Trusted_position_jumps_right_away_while_released()
    {
        // 섬에 들어온 직후: 생성 자리(0)에서 참가자 위치(300m)로 바로 옮긴다.
        var p = new TrustedPosition();
        p.Release(TrustedPosition.JoinSeconds);
        p.Follow(0, 0, 0, 0);
        Assert.False(p.Follow(300, 0, 0, 0.1f));
        Assert.Equal(300f, p.X, 3);
        // 시간이 지나면 다시 최대 속도로만 따라간다.
        for (int i = 0; i < 60; i++) p.Follow(300, 0, 0, 0.1f);
        Assert.True(p.Follow(400, 0, 0, 0.1f));
        Assert.Equal(300.9f, p.X, 3);
        // 깨어나 거점으로 옮겨짐: 다시 바로 따른다.
        p.Release(TrustedPosition.WakeSeconds);
        Assert.False(p.Follow(0, 0, 0, 0.1f));
        Assert.Equal(0f, p.X, 3);
    }

    [Fact]
    public void Trusted_position_ignores_nan()
    {
        var p = new TrustedPosition();
        p.Follow(1, 2, 3, 0);
        Assert.False(p.Follow(float.NaN, 0, 0, 0.1f));
        Assert.Equal(1f, p.X, 3);
    }

    [Theory]
    [InlineData(1f, 55f, true, null)]
    [InlineData(10f, 55f, true, RejectReasons.TooFar)]
    [InlineData(1f, 200f, true, RejectReasons.BadValue)]
    [InlineData(1f, 55f, false, RejectReasons.NoWeapon)]
    public void Shot_checks_tip_speed_and_bow(float tip, float speed, bool bow, string? reason)
    {
        var verdict = HuntRule.CheckShot(tip, speed, bow);
        Assert.Equal(reason == null, verdict.Ok);
        if (reason != null) Assert.Equal(reason, verdict.Reason);
    }

    [Theory]
    [InlineData(false, true, 2f, 1f, true, 100f, null)]
    [InlineData(false, false, 2f, 0f, true, 100f, RejectReasons.NotFound)] // 창은 물고기를 맞혀야 함
    [InlineData(true, false, 5f, 0f, true, 100f, null)]                   // 낚싯대는 입질로도 잡힘
    [InlineData(true, false, 5f, 0f, true, 1f, RejectReasons.TooFast)]
    [InlineData(true, false, 30f, 0f, true, 100f, RejectReasons.TooFar)]
    [InlineData(false, true, 2f, 9f, true, 100f, RejectReasons.TooFar)]    // 엉뚱한 물고기 번호
    [InlineData(true, false, 5f, 0f, false, 100f, RejectReasons.NoWeapon)]
    public void Fish_catch_checks_fish_reach_tool_and_rod_interval(bool rod, bool known, float distance, float gap, bool tool, float since, string? reason)
    {
        var verdict = HuntRule.CheckFish(rod, known, distance, gap, tool, since);
        Assert.Equal(reason == null, verdict.Ok);
        if (reason != null) Assert.Equal(reason, verdict.Reason);
    }

    [Fact]
    public void Spent_items_are_remembered_briefly_and_used_once()
    {
        var player = PlayerWith((0, ResourceType.Meat, 3));
        // 참가자가 고기 1개를 빼고 보고한 뒤 모닥불에 올려 달라고 함
        var (types, counts) = Bag((0, ResourceType.Meat, 2));
        Assert.True(player.AcceptReport(0, types, counts, 1f));
        Assert.True(player.UseSpent(ResourceType.Meat, 1, 1.1f));
        Assert.False(player.UseSpent(ResourceType.Meat, 1, 1.2f)); // 한 번만
        Assert.False(player.UseSpent(ResourceType.Fish, 1, 1.2f)); // 빠지지 않은 재료

        // 오래된 기록은 못 쓴다
        (types, counts) = Bag((0, ResourceType.Meat, 1));
        Assert.True(player.AcceptReport(0, types, counts, 2f));
        Assert.False(player.UseSpent(ResourceType.Meat, 1, 2f + HostPlayer.SpentSeconds + 1f));
    }

    // ---- 생존 수치 (B2) ----

    private static readonly VitalsLimits Limits = new()
    {
        HealthRegen = 1f,
        StaminaRegen = 10f,
        TemperatureRate = .1f,
        EffectDecay = 2f,
        HandDrinkPerSecond = 12.5f,
        WakeHealth = 30f,
        WakeHunger = 50f,
        WakeThirst = 50f,
        FaintSeconds = 8f,
    };

    private static PlayerVitals V(float health = 80, float hunger = 50, float thirst = 50, float temperature = 36.5f, float bleeding = 0) =>
        new() { Health = health, Stamina = 100, Hunger = hunger, Thirst = thirst, Temperature = temperature, Bleeding = bleeding };

    [Fact]
    public void Vitals_follow_natural_regen_but_not_faster()
    {
        var v = new TrustedVitals();
        Assert.True(v.Accept(V(health: 50), 0f, Limits, false));
        var log = new List<string>();
        Assert.True(v.Accept(V(health: 51), 1f, Limits, false, log)); // 초당 1 회복
        Assert.Empty(log);
        Assert.True(v.Accept(V(health: 100), 2f, Limits, false, log)); // 1초 만에 가득
        Assert.Single(log);
        Assert.True(v.Value.Health < 55f);
        // 다치는 쪽은 그대로 믿는다
        Assert.True(v.Accept(V(health: 10), 3f, Limits, false));
        Assert.Equal(10f, v.Value.Health);
    }

    [Fact]
    public void Hunger_rises_only_by_food_that_left_the_bag()
    {
        var v = new TrustedVitals();
        v.Accept(V(hunger: 20), 0f, Limits, false);
        var log = new List<string>();
        v.Accept(V(hunger: 60), 1f, Limits, false, log);
        Assert.Single(log);
        Assert.True(v.Value.Hunger <= 21f);

        v.AddFood(35f, 5f, 0f, 2f); // 구운 고기를 먹음
        log.Clear();
        v.Accept(V(hunger: v.Value.Hunger + 35f), 2.5f, Limits, false, log);
        Assert.Empty(log);
        // 한 번 쓴 음식은 다시 못 쓴다
        float was = v.Value.Hunger;
        v.Accept(V(hunger: was + 35f), 3f, Limits, false, log);
        Assert.Single(log);
    }

    [Fact]
    public void Hunger_and_thirst_fill_up_to_120_but_health_to_100()
    {
        var v = new TrustedVitals();
        v.Accept(V(health: 100, hunger: 95, thirst: 95), 0f, Limits, false);
        v.AddFood(35f, 35f, 0f, 1f);
        var log = new List<string>();
        v.Accept(V(health: 100, hunger: 120, thirst: 120), 1.5f, Limits, false, log);
        Assert.Empty(log);
        Assert.Equal(120f, v.Value.Hunger);
        Assert.Equal(120f, v.Value.Thirst);
        // 최대를 넘는 값은 자른다
        v.Release(2f);
        v.Accept(V(health: 150, hunger: 150, thirst: 150), 2.5f, Limits, false);
        Assert.Equal(100f, v.Value.Health);
        Assert.Equal(120f, v.Value.Hunger);
        Assert.Equal(120f, v.Value.Thirst);
    }

    [Fact]
    public void Health_rises_at_once_by_food_only_once()
    {
        var v = new TrustedVitals();
        v.Accept(V(health: 20), 0f, Limits, false);
        var log = new List<string>();
        v.AddFood(30f, 0f, 24f, 1f); // 대표 요리 한 그릇
        v.Accept(V(health: 44), 1f, Limits, false, log);
        Assert.Empty(log);
        Assert.Equal(44f, v.Value.Health);
        // 한 번 쓴 음식은 다시 못 쓴다
        v.Accept(V(health: 68), 2f, Limits, false, log);
        Assert.Single(log);
        Assert.True(v.Value.Health < 60f);
    }

    [Fact]
    public void Food_reported_after_health_still_catches_up()
    {
        var v = new TrustedVitals();
        v.Accept(V(health: 20), 0f, Limits, false);
        v.Accept(V(health: 30), .1f, Limits, false); // 수치 보고가 가방 보고보다 먼저 옴
        Assert.True(v.Value.Health < 30f);
        v.AddFood(35f, 0f, 10f, .2f);
        v.Accept(V(health: 30), 1f, Limits, false);
        Assert.Equal(30f, v.Value.Health);
    }

    [Fact]
    public void Thirst_by_hand_needs_water_nearby()
    {
        var v = new TrustedVitals();
        v.Accept(V(thirst: 20), 0f, Limits, false);
        var log = new List<string>();
        v.Accept(V(thirst: 32), 1f, Limits, nearWater: false, log);
        Assert.Single(log);
        log.Clear();
        v.Accept(V(thirst: v.Value.Thirst + 12f), 2f, Limits, nearWater: true, log);
        Assert.Empty(log);
    }

    [Fact]
    public void Bleeding_stops_at_once_only_after_bandage()
    {
        var v = new TrustedVitals();
        v.Accept(V(bleeding: 30), 0f, Limits, false);
        var log = new List<string>();
        v.Accept(V(bleeding: 0), 1f, Limits, false, log);
        Assert.Single(log);
        Assert.True(v.Value.Bleeding > 20f);

        v.AddCure(2f);
        log.Clear();
        v.Accept(V(bleeding: 0), 2.5f, Limits, false, log);
        Assert.Empty(log);
        Assert.Equal(0f, v.Value.Bleeding);
    }

    [Fact]
    public void Bleeding_stops_at_once_after_sleeping_until_morning()
    {
        var v = new TrustedVitals();
        v.Accept(V(bleeding: 30), 0f, Limits, false);
        v.AddSleep(1f);
        var log = new List<string>();
        v.Accept(V(bleeding: 0), 1.5f, Limits, false, log);
        Assert.Empty(log);
        Assert.Equal(0f, v.Value.Bleeding);
    }

    [Fact]
    public void Debug_window_values_are_trusted_only_for_a_while()
    {
        var v = new TrustedVitals();
        var hurt = V(hunger: 5, thirst: 5, bleeding: 30);
        hurt.Fracture = 60;
        v.Accept(hurt, 0f, Limits, false);
        v.Release(1f);
        var log = new List<string>();
        v.Accept(V(hunger: 100, thirst: 100), 1.5f, Limits, false, log);
        Assert.Empty(log);
        Assert.Equal(100f, v.Value.Hunger);
        Assert.Equal(0f, v.Value.Fracture);

        // 시간이 지나면 다시 따진다
        v.Accept(V(hunger: 20), 20f, Limits, false);
        v.Accept(V(hunger: 100), 21f, Limits, false, log);
        Assert.Equal(20f, v.Value.Hunger);
    }

    [Fact]
    public void Fracture_heals_at_once_only_after_splint()
    {
        var v = new TrustedVitals();
        var hurt = V();
        hurt.Fracture = 60;
        v.Accept(hurt, 0f, Limits, false);
        v.AddCure(1f); // 붕대로는 골절이 낫지 않는다
        var log = new List<string>();
        v.Accept(V(), 1.5f, Limits, false, log);
        Assert.Single(log);
        Assert.True(v.Value.Fracture > 50f);

        v.AddSplint(2f);
        log.Clear();
        v.Accept(V(), 2.5f, Limits, false, log);
        Assert.Empty(log);
        Assert.Equal(0f, v.Value.Fracture);

        // 부목 하나로 한 번만 낫는다
        v.Accept(hurt, 3f, Limits, false);
        v.Accept(V(), 3.5f, Limits, false, log);
        Assert.Single(log);
    }

    [Fact]
    public void Fracture_heals_over_time_and_fatigue_clears_after_sleep()
    {
        var v = new TrustedVitals();
        var hurt = V();
        hurt.Fracture = 60;
        hurt.Fatigue = 20;
        hurt.Awake = 2000;
        v.Accept(hurt, 0f, Limits, false);

        var log = new List<string>();
        var healed = V(); // 1초 만에 골절이 나음: 믿지 않는다. 피로는 자고 나면 한 번에 풀리므로 믿는다
        v.Accept(healed, 1f, Limits, false, log);
        Assert.Single(log);
        Assert.True(v.Value.Fracture > 50f);
        Assert.Equal(0f, v.Value.Fatigue);
        Assert.Equal(0f, v.Value.Awake);

        var broken = V();
        broken.Fatigue = float.NaN;
        Assert.False(v.Accept(broken, 2f, Limits, false));
    }

    [Fact]
    public void Waking_from_faint_allows_wake_values_after_faint_time()
    {
        var v = new TrustedVitals();
        v.Accept(V(health: 5, hunger: 10, thirst: 10), 0f, Limits, false);
        v.Accept(V(health: 0, hunger: 10, thirst: 10), 1f, Limits, false);
        var log = new List<string>();
        v.Accept(V(health: 30, hunger: 50, thirst: 50), 10f, Limits, false, log);
        Assert.Empty(log);
        Assert.Equal(30f, v.Value.Health);

        // 깨어날 때 값보다 많이 가지고 깨어나면 기록
        v.Accept(V(health: 0, hunger: 10, thirst: 10), 11f, Limits, false);
        log.Clear();
        v.Accept(V(health: 100, hunger: 50, thirst: 50), 20f, Limits, false, log);
        Assert.Single(log);
    }

    [Fact]
    public void Broken_vitals_report_is_ignored()
    {
        var v = new TrustedVitals();
        v.Accept(V(), 0f, Limits, false);
        var bad = V();
        bad.Health = float.NaN;
        Assert.False(v.Accept(bad, 1f, Limits, false));
        Assert.Equal(80f, v.Value.Health);
    }

    [Fact]
    public void Eating_from_bag_gives_vitals_budget_and_drinking_returns_bowl()
    {
        HostPlayers.HungerOf = t => t == ResourceType.RoastMeat ? 35f : 0f;
        HostPlayers.ThirstOf = t => t == ResourceType.PondWater ? 25f : 0f;
        HostPlayers.HealOf = t => t == ResourceType.RoastMeat ? 10f : 0f;
        try
        {
            var player = PlayerWith((0, ResourceType.RoastMeat, 1), (1, ResourceType.PondWater, 1));
            player.Vitals.Accept(V(health: 50, hunger: 20, thirst: 20), 0f, Limits, false);
            // 고기를 먹고, 물을 마셔 빈 그릇이 돌아옴
            var (types, counts) = Bag((1, ResourceType.Bowl, 1));
            var unexplained = new List<(ResourceType Type, int Amount)>();
            Assert.True(player.AcceptReport(0, types, counts, 1f, unexplained));
            Assert.Empty(unexplained);

            var log = new List<string>();
            player.Vitals.Accept(V(health: 60, hunger: 55, thirst: 45), 1.5f, Limits, false, log);
            Assert.Empty(log);
        }
        finally
        {
            HostPlayers.HungerOf = null;
            HostPlayers.ThirstOf = null;
            HostPlayers.HealOf = null;
        }
    }

    [Fact]
    public void Restored_bag_becomes_the_copy_and_bumps_restore_number()
    {
        var player = PlayerWith((0, ResourceType.Wood, 3));
        var (types, counts) = Bag((0, ResourceType.StoneAxe, 1), (1, ResourceType.Meat, 4));
        int seq = player.Restored(types, counts, V(health: 40), 1f);
        Assert.Equal(1, seq);
        Assert.Equal(seq, player.RestoreSeq);
        Assert.Equal(4, player.Bag.Count(ResourceType.Meat));
        Assert.Equal(0, player.Bag.Count(ResourceType.Wood));
        Assert.Equal(40f, player.Vitals.Value.Health);

        // 되돌린 뒤 같은 가방 보고는 설명할 것이 없다
        var unexplained = new List<(ResourceType Type, int Amount)>();
        Assert.True(player.AcceptReport(0, types, counts, 2f, unexplained));
        Assert.Empty(unexplained);
    }
}
