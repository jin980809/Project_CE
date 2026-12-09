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

        public string RoomName { get; private set; }

        /// <summary>방장일 때 플레이할 내 월드. 참가자면 null.</summary>
        public WorldSummary World { get; private set; }

        /// <summary>참가자: 접속한 방장 주소 / 방장: 방에 등록한 내 주소.</summary>
        public string Address { get; private set; }

        public ushort Port { get; private set; }

        /// <summary>대기실 명단 (방장이 맨 앞).</summary>
        public IReadOnlyList<RoomMember> Members => _flow.Network.Members;

        /// <summary>방장이 출발했는지. 참가자는 출발 뒤에 들어와도 준비하면 합류한다.</summary>
        public bool GameStarted => _flow.Network.GameStarted;

        /// <summary>내가 준비했는지. (참가자만. 방장은 준비 없이 출발한다)</summary>
        public bool IsReady { get; private set; }

        /// <summary>방장: 참가자가 모두 준비했으면 출발할 수 있다. (혼자여도 출발 가능)</summary>
        public bool CanStart => IsHost && !GameStarted && Members.Where(m => !m.IsHost).All(m => m.Ready);

        /// <summary>방장: 마지막 하트비트 결과. 실패하면 실패 코드 (방이 목록에서 빠질 수 있음).</summary>
        public string LastHeartbeatError { get; private set; }
        public DateTime? LastHeartbeatAt { get; private set; }

        internal RoomStep(OutgameFlow flow)
        {
            _flow = flow;
        }

        // ---- 들어가기 ----

        internal async Task EnterAsHostAsync(WorldSummary world, string roomName, string password)
        {
            // 순서: Mirror 호스트를 먼저 켜고(포트가 열려야 사람들이 들어올 수 있음) → 서버에 방 등록
            if (!_flow.Network.StartHost(_flow.HostPort, _flow.Me?.Nickname))
            {
                throw new OutgameException(OutgameErrors.HostStartFailed, $"포트 {_flow.HostPort}에서 호스트를 열지 못했습니다.");
            }

            CreateRoomResult created;
            try
            {
                created = await _flow.Api.CreateRoomAsync(roomName, password, _flow.Network.LocalAddress, _flow.HostPort, world.WorldId);
            }
            catch
            {
                // 방 등록에 실패하면 켜 둔 호스트도 끈다.
                _flow.Network.Stop();
                throw;
            }

            IsHost = true;
            IsReady = true;
            RoomId = created.RoomId;
            RoomName = roomName;
            World = world;
            Address = _flow.Network.LocalAddress;
            Port = _flow.HostPort;
            StartHeartbeat(created.RoomId, created.HeartbeatIntervalSeconds);
            await _flow.AfterEnterRoom();
        }

        internal async Task EnterAsGuestAsync(RoomSummary room, JoinRoomResult target)
        {
            _flow.Network.StartClient(target.Address, (ushort)target.Port, _flow.Me?.Nickname);
            IsHost = false;
            IsReady = false;
            RoomId = room.RoomId;
            RoomName = room.Name;
            World = null;
            Address = target.Address;
            Port = (ushort)target.Port;
            await _flow.AfterEnterRoom();
        }

        // ---- 대기실 ----

        /// <summary>참가자: 준비 / 준비 취소. 방장이 이미 출발했으면 준비하는 순간 합류한다.</summary>
        public void SetReady(bool ready)
        {
            if (IsHost)
            {
                return;
            }

            IsReady = ready;
            _flow.Network.SetReady(ready);
            _flow.NotifyChanged();
        }

        /// <summary>방장: 출발. 준비한 참가자와 함께 인게임으로 간다.</summary>
        public void StartGame()
        {
            if (!CanStart)
            {
                return;
            }

            // TODO(인게임): 여기서 인게임 씬을 불러오고, 참가자에게도 씬 전환을 알린다. (Mirror ServerChangeScene 등)
            _flow.Network.StartGame();
        }

        // ---- 나가기 ----

        /// <summary>방에서 나온다. 방장이면 방을 닫는다. 그 뒤 멀티플레이 화면으로 간다.</summary>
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
            RoomId = 0;
            World = null;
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

                    var players = CurrentPlayers;
                    var started = GameStarted;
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
