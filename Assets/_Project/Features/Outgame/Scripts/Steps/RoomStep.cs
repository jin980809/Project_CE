using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ProjectCE.Core;
using ProjectCE.Core.Api;
using UnityEngine;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 방에 들어간 뒤(대기실, 인게임)의 일. 방장이면 Mirror 호스트 + 로비 서버 하트비트, 참가자면 Mirror 클라이언트.
    /// 대기실 명단·준비·출발은 방장 PC가 Mirror로 알려 준다. (<see cref="ISessionNetwork"/>)
    /// </summary>
    public sealed class RoomStep
    {
        private readonly OutgameFlow _flow;
        private CancellationTokenSource _heartbeat;

        // 하트비트를 주기보다 일찍 보내게 깨우는 신호. 인원이 바뀌거나 출발하면 목록에 바로 반영되게 한다.
        private TaskCompletionSource<bool> _heartbeatWake = NewWake();

        // 서버에 마지막으로 알린 인원과 출발 여부. 달라졌을 때만 일찍 보낸다.
        private int _sentPlayers;
        private bool _sentStarted;

        public bool IsHost { get; private set; }

        /// <summary>방 번호. 방에 없으면 0.</summary>
        public long RoomId { get; private set; }

        // 참가자: 로비에서 받은 참가표. 섬으로 넘어갈 때 방장에게 낸다.
        private string _ticket;

        public string RoomName { get; private set; }

        /// <summary>방장일 때 플레이할 내 월드. 참가자면 null.</summary>
        public WorldSummary World { get; private set; }

        /// <summary>참가자: 접속한 방장 주소 / 방장: 방에 등록한 내 주소.</summary>
        public string Address { get; private set; }

        public ushort Port { get; private set; }

        /// <summary>대기실 명단 (방장이 맨 앞).</summary>
        public IReadOnlyList<RoomMember> Members => Late ? _alone : _flow.Network.Members;

        /// <summary>
        /// 이미 출발한 방에 늦게 왔는지. 방장 PC는 대기실을 닫고 섬을 열어 두어서 대기실로 접속할 수 없다.
        /// 그래서 접속하지 않고 대기실에 혼자 있다가, 섬 준비가 끝나면 직접 출발한다(기획 C02).
        /// </summary>
        public bool Late { get; private set; }

        /// <summary>명단에서 내 번호. 아직 모르면 -1.</summary>
        public int MyId => Late ? LateId : _flow.Network.MyId;

        private const int LateId = 1;
        private RoomMember[] _alone = Array.Empty<RoomMember>();

        // 늦게 온 참가자가 출발할 때 입장을 다시 확인하는 데 쓴다. 방에서 나오면 지운다.
        private string _password;

        /// <summary>비공개 방인지. 방을 열 때만 정하고, 바꾸려면 방을 다시 연다(12/11 결정).</summary>
        public bool IsPrivate { get; private set; }

        /// <summary>최대 인원. 서버 RoomOptions.MaxPlayers와 같다(방장은 방 목록을 받지 않아 여기 값을 쓴다).</summary>
        public int MaxPlayers { get; private set; } = DefaultMaxPlayers;

        public const int DefaultMaxPlayers = RoomLimits.MaxPlayers;

        /// <summary>방장이 출발했는지. 참가자는 출발 뒤에 들어와도 합류할 수 있다(<see cref="Late"/>).</summary>
        public bool GameStarted => Late || _flow.Network.GameStarted;

        /// <summary>내가 준비했는지. (참가자만. 방장은 준비 없이 출발한다)</summary>
        public bool IsReady { get; private set; }

        /// <summary>내 PC의 섬 미리 계산 진행률(0~1). 계산할 것이 없으면 1.</summary>
        public float PrepProgress
        {
            get
            {
                if (IsHost)
                {
                    return IslandPrebuild.Progress(WorldLaunch.Seed);
                }

                // 방장이 seed를 알려 주기 전이면 아직 시작도 못 했다.
                return Map.State == WaitingMap.Kind.Loading ? 0f
                    : Map.GenVersion != WorldLaunch.GenVersion ? 1f : IslandPrebuild.Progress(Map.Seed);
            }
        }

        /// <summary>섬 미리 계산이 끝났는지. 끝나야 준비·출발할 수 있다(선착장 기획, 12-23 다시 확인).</summary>
        public bool Prepared => PrepProgress >= 1f;

        /// <summary>방장: 섬 준비가 끝났고 참가자가 모두 준비했으면 출발할 수 있다. (혼자여도 출발 가능)</summary>
        public bool CanStart => IsHost && !GameStarted && Prepared && Members.Where(m => !m.IsHost).All(m => m.Ready);

        /// <summary>방장: 마지막 하트비트 결과. 실패하면 실패 코드 (방이 목록에서 빠질 수 있음).</summary>
        public string LastHeartbeatError { get; private set; }
        public DateTime? LastHeartbeatAt { get; private set; }

        /// <summary>대기실 미니맵에 보여 줄 내 지도.</summary>
        public WaitingMap Map { get; private set; } = new WaitingMap(WaitingMap.Kind.Unknown);

        internal RoomStep(OutgameFlow flow)
        {
            _flow = flow;
            // Network는 OutgameFlow와 함께 만들어지고 함께 사라져서 따로 떼지 않는다.
            flow.Network.GuestArrived += OnGuestArrived;
            flow.Network.MapReceived += OnMapReceived;
        }

        // ---- 들어가기 ----

        internal async Task EnterAsHostAsync(WorldSummary world, string roomName, string password)
        {
            // 출발할 때 섬 만들기 시간을 줄이려고 대기실에 있는 동안 섬 데이터를 미리 계산한다(다른 스레드).
            // 방 등록이 실패해도 계산해 둔 것은 같은 월드로 다시 열 때 그대로 쓴다.
            IslandPrebuild.Request(WorldLaunch.Seed);

            // 게임을 켜자마자 만들면 EOS 로그인 전이라 인터넷 주소 없이 방이 올라간다. 로그인이 끝날 때까지 잠깐 기다린다.
            await OnlineSession.WaitUntilSettledAsync();

            _flow.Wardrobe.LoadFromAccount();

            // 순서: Mirror 호스트를 먼저 켜고(포트가 열려야 사람들이 들어올 수 있음) → 서버에 방 등록
            if (!_flow.Network.StartHost(_flow.HostPort, _flow.Me?.Nickname, _flow.Wardrobe.Look))
            {
                throw new OutgameException(OutgameErrors.HostStartFailed, $"포트 {_flow.HostPort}에서 호스트를 열지 못했습니다.");
            }

            CreateRoomResult created;
            try
            {
                // IP와 인터넷 주소를 둘 다 올린다. 참가자는 자기가 쓸 수 있는 쪽으로 들어온다(EOS 설정이 없는 사람도 같은 공유기면 IP로).
                created = await _flow.Api.CreateRoomAsync(roomName, password, _flow.Network.LocalAddress, _flow.HostPort, world.WorldId, OnlineSession.LocalAddress);
            }
            catch
            {
                // 방 등록에 실패하면 켜 둔 호스트도 끈다.
                _flow.Network.Stop();
                throw;
            }

            IsHost = true;
            IsReady = true;
            IsPrivate = password != null;
            MaxPlayers = DefaultMaxPlayers;
            RoomId = created.RoomId;
            RoomName = roomName;
            World = world;
            Address = _flow.Network.LocalAddress;
            Port = _flow.HostPort;
            Map = FindMap(SavedIslandMaps.Owner);
            StartHeartbeat(created.RoomId, created.HeartbeatIntervalSeconds);
            await _flow.AfterEnterRoom();
            if (OnlineSession.LanBlocked)
            {
                _flow.ShowNotice(OutgameTexts.LanBlockedNotice(_flow.HostPort));
            }
        }

        internal async Task EnterAsGuestAsync(RoomSummary room, JoinRoomResult target, string password)
        {
            IsHost = false;
            IsReady = false;
            IsPrivate = room.Locked;
            MaxPlayers = room.MaxPlayers > 0 ? room.MaxPlayers : DefaultMaxPlayers;
            RoomId = room.RoomId;
            RoomName = room.Name;
            World = null;
            // 내 PC가 EOS를 쓸 수 있으면 인터넷 주소로, 아니면 IP로. (로그인 중이면 잠깐 기다렸다가 고른다)
            await OnlineSession.WaitUntilSettledAsync();
            Address = OnlineSession.PickAddress(target.Address, target.OnlineAddress);
            Port = (ushort)target.Port;
            _ticket = target.Ticket;
            Map = new WaitingMap(WaitingMap.Kind.Loading);

            _flow.Wardrobe.LoadFromAccount();

            // 이미 출발한 방: 방장 PC는 대기실을 닫고 같은 포트로 섬 방을 열어 두었다. 대기실로 접속하면 섬 쪽이
            // 알아듣지 못해 바로 끊으므로, 접속하지 않고 섬만 준비한다. 시드는 방장 대신 서버가 알려 준 것을 쓴다.
            if (room.InProgress)
            {
                Late = true;
                _password = password;
                _alone = new[] { new RoomMember(LateId, _flow.Me?.Nickname, false, false, _flow.Wardrobe.Look) };
                Map = new WaitingMap(WaitingMap.Kind.Unknown, target.Seed, WorldLaunch.GenVersion);
                IslandPrebuild.Request(target.Seed);
                await _flow.AfterEnterRoom();
                return;
            }

            _flow.Network.StartClient(Address, (ushort)target.Port, _flow.Me?.Nickname, _ticket, _flow.Wardrobe.Look);
            await _flow.AfterEnterRoom();
        }

        // ---- 대기실 ----

        // ---- 내 지도 ----

        // 방장: 열어 둔 저장본(WorldLaunch)에서 그 계정의 지도를 찾는다.
        private static WaitingMap FindMap(long accountId)
        {
            try
            {
                var found = SavedIslandMaps.Find(WorldLaunch.Save, accountId);
                return found.Visited
                    ? new WaitingMap(WaitingMap.Kind.Visited, WorldLaunch.Seed, WorldLaunch.GenVersion, found.Map)
                    : WithSeed(WaitingMap.Kind.New);
            }
            catch (Exception e)
            {
                // 지도는 꾸밈이라 못 읽어도 방은 그대로 연다.
                Debug.LogWarning($"[Outgame] 저장본에서 지도를 읽지 못했습니다: {e.Message}");
                return WithSeed(WaitingMap.Kind.Unknown);
            }
        }

        // 밝힌 곳은 없어도 seed는 알려 준다. 참가자가 대기실에서 섬 데이터를 미리 계산해 출발 시간을 줄인다.
        // (seed는 어차피 섬에 접속할 때 받는 값이라 미리 알려도 달라지는 것이 없다)
        private static WaitingMap WithSeed(WaitingMap.Kind kind) =>
            new WaitingMap(kind, WorldLaunch.Seed, WorldLaunch.GenVersion);

        // 방장: 참가표로 누구인지 확인한 뒤 본인 지도만 보낸다. 닉네임은 바꾸거나 속일 수 있어서 쓰지 않는다.
        private async void OnGuestArrived(int connectionId, string ticket)
        {
            var room = RoomId;
            var map = WithSeed(WaitingMap.Kind.Unknown);
            if (room != 0 && !string.IsNullOrEmpty(ticket))
            {
                try
                {
                    var owner = await _flow.Api.VerifyJoinTicketAsync(room, ticket);
                    if (RoomId != room || Launched)
                    {
                        return; // 확인하는 동안 방을 닫았거나 섬으로 넘어감
                    }

                    if (owner.AccountId > 0)
                    {
                        map = FindMap(owner.AccountId);
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Outgame] 참가표를 확인하지 못해 지도를 보내지 않습니다: {e.Message}");
                }
            }

            if (RoomId == room && !Launched)
            {
                _flow.Network.SendMap(connectionId, map);
            }
        }

        private void OnMapReceived(WaitingMap map)
        {
            if (IsHost || RoomId == 0)
            {
                return;
            }

            Map = map;
            // 방장이 알려 준 seed로 섬 데이터를 미리 계산한다. 생성기 버전이 다르면 같은 seed라도 다른 섬이라 하지 않는다.
            if (map != null && map.GenVersion == WorldLaunch.GenVersion)
            {
                IslandPrebuild.Request(map.Seed);
            }

            _flow.NotifyChanged();
        }

        /// <summary>참가자: 준비 / 준비 취소. 방장이 이미 출발했으면 준비하는 순간 합류한다.</summary>
        public void SetReady(bool ready)
        {
            if (IsHost || (ready && !Prepared))
            {
                return;
            }

            if (Late)
            {
                _flow.Run(JoinIslandAsync);
                return;
            }

            IsReady = ready;
            _flow.Network.SetReady(ready);
            _flow.NotifyChanged();
        }

        // 늦게 온 참가자: 섬으로 출발. 대기실에 있는 동안 방이 닫히거나 가득 찼을 수 있고, 참가표도 30분이면 만료되므로
        // 서버에 입장을 다시 확인하고 새 주소와 참가표를 받는다.
        private async Task JoinIslandAsync()
        {
            var room = RoomId;
            JoinRoomResult target;
            try
            {
                target = await _flow.Api.JoinRoomAsync(room, _password);
            }
            catch (ApiException e) when (e.Code == ApiErrorCodes.RoomNotFound)
            {
                // 방이 닫혔다. 더 기다릴 것이 없으니 방 목록으로 돌려보낸다(실패 문구는 Run이 띄운다).
                if (RoomId == room)
                {
                    await LeaveAsync();
                }

                throw;
            }

            // 기다리는 동안 로그아웃되는 등으로 방에서 나왔다.
            if (RoomId != room || !Late)
            {
                return;
            }

            Address = OnlineSession.PickAddress(target.Address, target.OnlineAddress);
            Port = (ushort)target.Port;
            _ticket = target.Ticket;
            IsReady = true;
            _flow.JoinRunningIsland();
        }

        /// <summary>방장: 출발. 준비한 참가자와 함께 인게임으로 간다.</summary>
        public void StartGame()
        {
            if (!CanStart)
            {
                return;
            }

            // 모두에게 "출발"을 알린다. 섬으로 넘어가는 건 출발 상태를 받은 OutgameFlow가 LaunchIsland로 한다.
            _flow.Network.StartGame();
        }

        /// <summary>섬으로 넘어갔는지. 넘어간 뒤에는 대기실 접속이 꺼져 있다.</summary>
        public bool Launched { get; private set; }

        /// <summary>
        /// 대기실 접속을 닫고 섬 접속에 넘긴다(T01·T02). 방장은 같은 월드로 방을 다시 열고, 참가자는 같은 방장 주소로 다시 접속한다.
        /// 로비 서버 방은 그대로 두고 하트비트도 계속 보낸다(진행 중인 방으로 목록에 보임).
        /// </summary>
        internal void LaunchIsland()
        {
            if (Launched || RoomId == 0)
            {
                return;
            }

            Launched = true;
            _launchServerSeen = false;
            _launchedAt = DateTime.UtcNow;
            var nickname = _flow.Me?.Nickname;
            if (IsHost)
            {
                SessionLaunch.SetHost(RoomName, nickname, RoomId);
            }
            else
            {
                SessionLaunch.SetGuest(Address, nickname, _ticket, RoomId);
            }

            _flow.Network.Release();
        }

        // ---- 나가기 ----

        /// <summary>방에서 나온다. 방장이면 방을 닫는다. 그 뒤 플레이 로비로 간다.</summary>
        public async Task LeaveAsync()
        {
            var closing = IsHost ? RoomId : 0;
            StopLocal();
            if (closing != 0)
            {
                try
                {
                    await _flow.Api.CloseRoomAsync(closing);
                }
                catch (ApiException e)
                {
                    // 닫기에 실패해도 하트비트가 끊겼으니 잠시 뒤 목록에서 빠진다. 화면은 그대로 넘어간다.
                    Debug.LogWarning($"[Outgame] 방 닫기 실패 (하트비트가 끊겨 곧 목록에서 빠짐): {e}");
                }
            }

            await _flow.AfterLeaveRoom();
        }

        /// <summary>창을 닫을 때, 세션이 끊겼을 때처럼 기다릴 수 없을 때. 방 닫기 요청은 보내기만 한다.</summary>
        /// <param name="closeOnServer">false: 서버에서 이미 방이 닫혔을 때. 닫기 요청을 보내지 않는다.</param>
        internal void LeaveWithoutWaiting(bool closeOnServer = true)
        {
            var closing = IsHost ? RoomId : 0;
            StopLocal();
            if (closeOnServer && closing != 0 && _flow.Api.IsLoggedIn)
            {
                _ = _flow.Api.CloseRoomAsync(closing);
            }
        }

        private void StopLocal()
        {
            _heartbeat?.Cancel();
            _heartbeat = null;
            _flow.Network.Stop();
            // 방에서 나왔으니 섬으로 넘길 월드도 비운다.
            WorldLaunch.Clear();
            IsHost = false;
            IsReady = false;
            Late = false;
            _password = null;
            _alone = Array.Empty<RoomMember>();
            Launched = false;
            RoomId = 0;
            World = null;
            Map = new WaitingMap(WaitingMap.Kind.Unknown);
            LastHeartbeatError = null;
            LastHeartbeatAt = null;
        }

        // ---- 하트비트 ----

        // 방장: 서버에 "아직 살아 있음 + 지금 인원"을 주기적으로 알린다. 끊기면 서버가 방을 목록에서 뺀다.
        private void StartHeartbeat(long roomId, int intervalSeconds)
        {
            _heartbeat?.Cancel();
            _heartbeat = new CancellationTokenSource();
            // 방을 만들 때 서버는 1명, 대기 중으로 기록한다.
            _sentPlayers = 1;
            _sentStarted = false;
            _ = HeartbeatLoop(roomId, Math.Max(1, intervalSeconds), _heartbeat.Token);
        }

        /// <summary>
        /// 대기실 상태가 바뀌었을 때 OutgameFlow가 부른다. 방장이고 인원이나 출발 여부가 바뀌었으면 하트비트를 바로 보낸다.
        /// 다 찬 방은 목록에서 빠지고 출발한 방은 "진행 중"으로 보이므로, 주기(수 초)만큼 늦지 않게 한다.
        /// </summary>
        internal void OnRoomStateChanged()
        {
            if (IsHost && RoomId != 0 && (CurrentPlayers != _sentPlayers || GameStarted != _sentStarted))
            {
                _heartbeatWake.TrySetResult(true);
            }
        }

        private int CurrentPlayers => Math.Max(1, _flow.Network.PlayerCount);

        // 넘어간 직후에는 섬 서버가 켜지기 전이라 잠깐 꺼져 있다. 그래서 한 번 켜진 걸 본 뒤에 꺼지면 "나감"으로 본다.
        private bool _launchServerSeen;
        private DateTime _launchedAt;

        // 섬 서버가 3분 안에 한 번도 안 켜지면(방 다시 열기 실패) 그것도 나감으로 본다. 출발 화면이 기다리는 시간과 같다.
        private const int LaunchTimeoutSeconds = 180;

        private bool LaunchServerGone()
        {
            if (Mirror.NetworkServer.active)
            {
                _launchServerSeen = true;
                return false;
            }

            return _launchServerSeen || (DateTime.UtcNow - _launchedAt).TotalSeconds > LaunchTimeoutSeconds;
        }

        private static TaskCompletionSource<bool> NewWake() =>
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        private async Task HeartbeatLoop(long roomId, int intervalSeconds, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var wake = _heartbeatWake.Task;
                    await Task.WhenAny(Task.Delay(intervalSeconds * 1000, ct), wake);
                    ct.ThrowIfCancellationRequested();
                    if (wake.IsCompleted)
                    {
                        _heartbeatWake = NewWake();
                    }

                    // 섬으로 넘어간 뒤: 섬 서버가 꺼졌으면(방장이 섬에서 나감) 방을 닫고 멈춘다.
                    if (Launched && LaunchServerGone())
                    {
                        Debug.Log("[Outgame] 섬 방을 닫아 로비 서버의 방도 닫습니다.");
                        _ = _flow.Api.CloseRoomAsync(roomId);
                        _heartbeat = null;
                        Launched = false;
                        RoomId = 0;
                        WorldLaunch.Clear();
                        return;
                    }

                    var players = CurrentPlayers;
                    var started = GameStarted || Launched;
                    // TODO(인게임): 버틴 일수는 인게임 시계에서 받는다. 지금은 월드에 저장된 값을 그대로 보낸다.
                    await _flow.Api.HeartbeatAsync(roomId, players, World?.DaysSurvived ?? 0, started, ct);
                    _sentPlayers = players;
                    _sentStarted |= started;
                    LastHeartbeatError = null;
                    LastHeartbeatAt = DateTime.Now;

                    // 보내는 동안 인원이나 출발 여부가 또 바뀌었으면 바로 한 번 더 보낸다.
                    // (예: 3→4명을 보내는 사이 다시 3명이 됨. 그대로 두면 다음 주기까지 "다 찬 방"으로 숨겨진다)
                    OnRoomStateChanged();
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (ApiException e) when (e.Code == ApiErrorCodes.RoomNotFound || e.Code == ApiErrorCodes.RoomNotHost)
                {
                    // 서버에서 방이 닫혔다 (월드 삭제, 다른 곳에서 새 방을 엶 등). 하트비트를 계속 보내도 살아나지 않으므로 방에서 나온다.
                    Debug.LogWarning($"[Outgame] 서버에서 방이 닫혀 방에서 나옵니다: {e}");
                    _flow.OnHostRoomClosed();
                    return;
                }
                catch (ApiException e)
                {
                    LastHeartbeatError = e.Code;
                    Debug.LogWarning($"[Outgame] 하트비트 실패: {e}");
                }

                _flow.NotifyChanged();
            }
        }
    }
}
