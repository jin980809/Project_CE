using System;
using System.Collections;
using System.Threading.Tasks;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Core.Api;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 참가자: 섬에서 방장과 끊겼을 때 최대 3분 기다렸다가 방장이 돌아오면 저절로 다시 들어간다. <see cref="LocalSessionWatch"/>가 부른다.
    ///
    /// 끊긴 순간에는 "방장이 닫음 / 방장이 튕김 / 내 인터넷이 끊김"을 구분할 수 없어서 로비 서버에 몇 초마다 묻는다.
    /// - 방장이 닫았으면 기다리지 않고 끝낸다(지금까지처럼 타이틀로).
    /// - 방장이 튕겼으면 기다린다. 방장이 게임을 다시 켜서 같은 월드로 방을 열면 방 번호가 바뀌는데, 서버가 새 방까지 이어 준다.
    ///   방장이 대기실에 있는 동안은 돌아온 것이므로 남은 시간을 세지 않고, 출발하면 따라 들어간다.
    /// - 내 인터넷이 끊겼으면 서버에도 닿지 못한다. 같은 화면에서 기다리다가 이어지면 들어간다.
    ///
    /// 끊기면 Mirror가 임시 로비 씬을 연다. 섬 접속 관리자는 그대로 남아 있어서 그 씬에서 다시 참가한다(처음 들어올 때와 같은 길).
    /// </summary>
    public sealed class HostReturnWait
    {
        /// <summary>방장을 기다리는 시간(기획 답변 12/02).</summary>
        private const float WaitSeconds = 180f;
        // 방장이 방을 닫으면 서버에도 바로 알린다. 그 소식이 먼저 닿게 잠깐 있다가 처음 묻는다.
        private const float FirstAskDelay = .7f;
        private const float AskInterval = 3f;
        // 꺼진 방장에게 접속을 시도하면 30초나 매달린다. 이 시간 안에 이어지지 않으면 그만두고 서버에 다시 묻는다.
        private const float ConnectSeconds = 12f;
        // 접속한 뒤 섬 씬이 열릴 때까지 기다리는 최대 시간. 섬 생성이 1분 넘게 걸려 60초에서 늘렸다(12-18).
        private const float EnterSeconds = 180f;
        private const float LobbySceneSeconds = 10f;
        private const string LobbyScene = "LocalLobby";

        private readonly ILobbyApi _api;
        private readonly Func<bool> _cancelled;
        private float _left = WaitSeconds;

        /// <summary>섬에 다시 들어갔는지. false면 섬에서 나가야 한다.</summary>
        public bool Returned { get; private set; }

        /// <summary>지금 방 번호(방장이 방을 다시 열었으면 새 번호). 또 끊겼을 때 이 번호로 묻는다.</summary>
        public long RoomId { get; private set; }

        /// <summary>돌아가지 못했을 때 타이틀에서 보여 줄 안내. 스스로 나갔으면 null.</summary>
        public string Notice { get; private set; }

        /// <param name="cancelled">true가 되면 바로 그만둔다(기다리는 동안 다른 곳에서 로그인해 로그아웃됨).</param>
        public HostReturnWait(ILobbyApi api, long roomId, Func<bool> cancelled)
        {
            _api = api;
            RoomId = roomId;
            _cancelled = cancelled;
        }

        private static bool Joined =>
            NetworkClient.isConnected && NetworkClient.connection != null && NetworkClient.connection.isAuthenticated;

        public IEnumerator Run(Transform owner)
        {
            var screen = HostReturnScreen.Show(owner);
            screen.SetStatus("방장과 연결이 끊겼어요.", _left);

            // Mirror가 임시 로비 씬을 다 연 뒤에 움직인다(씬을 여는 중에 다시 접속하면 꼬임).
            float giveUpAt = Time.realtimeSinceStartup + LobbySceneSeconds;
            while ((NetworkClient.active || SceneManager.GetActiveScene().name != LobbyScene) && Time.realtimeSinceStartup < giveUpAt)
                yield return null;
            yield return Pause(FirstAskDelay);

            while (!_cancelled())
            {
                if (screen.LeavePressed) break;
                if (_left <= 0f)
                {
                    Notice = "방장이 돌아오지 않아 섬에서 나왔어요.";
                    break;
                }

                var ask = _api.ReturnToRoomAsync(RoomId);
                while (!ask.IsCompleted && !_cancelled() && !screen.LeavePressed)
                {
                    Tick(screen);
                    yield return null;
                }
                if (_cancelled() || screen.LeavePressed)
                {
                    Forget(ask);
                    break;
                }

                if (ask.IsFaulted || ask.IsCanceled)
                {
                    var error = ask.Exception?.GetBaseException() as ApiException;
                    // 방이 없다(월드 삭제 등)는 답이면 기다려도 소용없다. 로그인이 끊겼으면 감시(LocalSessionWatch)가 데려간다.
                    if (error != null && error.Status == 404)
                    {
                        Notice = "방장이 방을 닫았어요.";
                        break;
                    }
                    Debug.LogWarning("[HostReturn] 방 상태를 묻지 못했습니다(다시 물음): " + ask.Exception?.GetBaseException().Message);
                    screen.SetStatus("인터넷 연결을 확인하고 있어요.", _left);
                }
                else
                {
                    var answer = ask.Result;
                    if (answer == null || answer.State == RoomReturn.Closed)
                    {
                        Notice = "방장이 방을 닫았어요.";
                        break;
                    }

                    if (answer.RoomId != 0) RoomId = answer.RoomId;
                    if (answer.State == RoomReturn.Ready)
                    {
                        screen.SetStatus("섬에 다시 접속하는 중이에요.", _left);
                        yield return Join(answer, screen);
                        if (Returned) break;
                        continue;
                    }

                    if (answer.State == RoomReturn.Waiting)
                    {
                        // 방장이 돌아왔다. 출발 전에 또 튕기면 처음부터 다시 센다.
                        _left = WaitSeconds;
                        screen.SetStatus("방장이 돌아왔어요. 출발하면 저절로 들어가요.", null);
                    }
                    else
                    {
                        screen.SetStatus("방장과 연결이 끊겼어요. 방장이 돌아오면 저절로 다시 들어가요.", _left);
                    }
                }

                float next = Time.realtimeSinceStartup + AskInterval;
                while (Time.realtimeSinceStartup < next && _left > 0f && !_cancelled() && !screen.LeavePressed)
                {
                    Tick(screen);
                    yield return null;
                }
            }

            // 나가기로 했는데 접속 시도가 남아 있으면 끈다.
            if (!Returned) StopJoining();
            // 나갈 때는 타이틀이 열릴 때까지 화면을 남겨 임시 로비가 보이지 않게 한다(owner와 함께 사라짐).
            if (Returned) UnityEngine.Object.Destroy(screen.gameObject);
            else screen.ShowLeaving();
        }

        private IEnumerator Join(RoomReturn room, HostReturnScreen screen)
        {
            var manager = LocalNetworkManager.Instance;
            if (manager == null)
            {
                yield return Pause(AskInterval);
                yield break;
            }

            LocalSession.LastMessage = null;
            // 임시 로비 씬이 열릴 때 지워지므로 접속할 때마다 새 참가표를 넣는다. 방 번호는 방장만 쓴다.
            LocalSession.SetLobby(0, room.Ticket);
            OnlineSession.Prepare(manager);
            manager.JoinRoom(OnlineSession.PickAddress(room.Address, room.OnlineAddress), 0);

            float connectBy = Time.realtimeSinceStartup + ConnectSeconds;
            while (NetworkClient.active && !Joined && !_cancelled() && !screen.LeavePressed)
            {
                if (!NetworkClient.isConnected && Time.realtimeSinceStartup > connectBy) break;
                // 이어진 뒤에는 방장이 참가표를 확인하는 중이라 세지 않는다.
                if (!NetworkClient.isConnected) Tick(screen);
                yield return null;
            }

            if (Joined)
            {
                screen.ShowEntering();
                float enterBy = Time.realtimeSinceStartup + EnterSeconds;
                while (NetworkClient.active && !_cancelled() && Time.realtimeSinceStartup < enterBy)
                {
                    if (NetworkClient.ready && SceneManager.GetActiveScene().name != LobbyScene)
                    {
                        // 화면이 자리 잡을 시간(카메라·HUD 첫 프레임).
                        yield return Pause(.5f);
                        Returned = NetworkClient.active;
                        break;
                    }
                    yield return null;
                }
                if (Returned) yield break;
            }

            if (!string.IsNullOrEmpty(LocalSession.LastMessage))
                Debug.Log("[HostReturn] 다시 접속하지 못했습니다(다시 시도함): " + LocalSession.LastMessage);
            StopJoining();
            if (_cancelled() || screen.LeavePressed) yield break;

            screen.SetStatus("섬에 다시 접속하는 중이에요.", _left);
            // 접속이 끊기며 임시 로비 씬이 다시 열릴 수 있어 그게 끝나기를 기다린다.
            float settleBy = Time.realtimeSinceStartup + LobbySceneSeconds;
            while ((NetworkClient.active || SceneManager.GetActiveScene().name != LobbyScene) && Time.realtimeSinceStartup < settleBy)
                yield return null;
            float next = Time.realtimeSinceStartup + AskInterval;
            while (Time.realtimeSinceStartup < next && !_cancelled() && !screen.LeavePressed)
            {
                Tick(screen);
                yield return null;
            }
        }

        private static void StopJoining()
        {
            var manager = LocalNetworkManager.Instance;
            if (manager != null && NetworkClient.active && !NetworkServer.active) manager.StopClient();
        }

        private void Tick(HostReturnScreen screen)
        {
            if (!screen.Counting) return;
            _left = Mathf.Max(0f, _left - Time.unscaledDeltaTime);
            screen.SetLeft(_left);
        }

        private static IEnumerator Pause(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        // 답을 기다리지 않고 나갈 때, 나중에 실패해도 조용히 넘어가게 한다.
        private static async void Forget(Task task)
        {
            try
            {
                await task;
            }
            catch (Exception)
            {
                // 이미 섬에서 나왔으므로 결과가 필요 없다.
            }
        }
    }
}
