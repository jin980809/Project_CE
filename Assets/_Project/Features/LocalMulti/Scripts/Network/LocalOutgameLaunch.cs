using System.Collections;
using Mirror;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 아웃게임 대기실에서 START를 눌러 로비 씬으로 넘어왔을 때(<see cref="SessionLaunch"/>), 로비 화면 대신 자동으로 방을 열거나 참가한다.
    ///
    /// - 방장: 아웃게임에서 고른 월드의 seed(<see cref="WorldLaunch.Seed"/>)로 <see cref="LocalNetworkManager.HostRoom"/>.
    /// - 참가자: 대기실에서 접속했던 방장 주소로 <see cref="LocalNetworkManager.JoinRoom"/>. 방장이 방을 다시 여는 데 시간이 걸려 몇 번 다시 시도한다.
    /// 그 뒤 섬 씬으로 가는 것, 자리 번호·seed 받기, 동기화는 지금 로컬 멀티와 똑같다.
    ///
    /// 임시 로비를 직접 쓰면(<see cref="SessionLaunch.Pending"/>이 false) 아무것도 하지 않는다. 로비 쪽 파일은 고치지 않는다.
    /// </summary>
    public sealed class LocalOutgameLaunch : MonoBehaviour
    {
        // 방장이 대기실을 닫고 섬 방을 다시 여는 시간(약 1~2초)을 기다린 뒤 참가를 시작한다.
        private const float FirstJoinDelay = 2f;
        private const float RetryDelay = 1.5f;
        // 방장이 섬을 만드는 동안(빌드에서 50초 넘게) 방장 게임이 멈춰 접속을 못 받는다. 출발 화면(3분)보다 조금 짧게.
        private const float GiveUpSeconds = 170f;

        private static bool _hooked;

        private static bool Joined => NetworkClient.isConnected && NetworkClient.connection != null && NetworkClient.connection.isAuthenticated;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => _hooked = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!SessionLaunch.Pending)
            {
                // 아웃게임 섬에서 나와 로비 씬으로 돌아왔으면 로비 서버 방 정보(참가표 등)를 지운다.
                // 그 뒤 임시 로비 화면에서 여는 방은 같은 공유기 방이라 참가표 없이 받아야 한다. (임시 로비 파일은 고치지 않으려고 여기서 지운다)
                if (!NetworkServer.active && !NetworkClient.active) LocalSession.SetLobby(0, null);
                return;
            }
            // 섬용 NetworkManager는 로비 씬에 있다. Awake가 끝난 뒤라 Instance로 찾을 수 있다.
            if (LocalNetworkManager.Instance == null) return;
            new GameObject(nameof(LocalOutgameLaunch)).AddComponent<LocalOutgameLaunch>();
        }

        private IEnumerator Start()
        {
            var role = SessionLaunch.Role;
            var address = SessionLaunch.Address;
            var roomName = SessionLaunch.RoomName;
            // 계정 닉네임을 섬 이름표로 쓴다(2자 미만이면 저장된 닉네임 그대로).
            LocalSession.Nickname = SessionLaunch.Nickname;
            var lobbyRoomId = SessionLaunch.LobbyRoomId;
            // 섬 접속 쪽의 방 번호는 "참가표를 확인할 방"이라 방장만 넣는다.
            LocalSession.SetLobby(role == SessionLaunch.Kind.Host ? lobbyRoomId : 0, SessionLaunch.Ticket);
            SessionLaunch.Clear();
            // 섬에 있는 동안 같은 계정이 다른 곳에서 로그인하면 이 PC를 로그아웃시킨다(뒤에 로그인한 PC가 남음).
            LocalSessionWatch.Begin(lobbyRoomId, role == SessionLaunch.Kind.Host);

            var manager = LocalNetworkManager.Instance;
            if (manager == null)
            {
                Destroy(gameObject);
                yield break;
            }

            // 대기실과 같은 방법으로 연결한다: 방장은 LAN과 인터넷(EOS)을 같이 듣고, 참가자는 주소 모양("eos:..." 또는 IP)으로 고른다.
            // 씬의 NetworkManager(로컬 멀티)는 그대로 두고 실행 중에만 덧붙인다. 임시 로비로 직접 열 때는 여기를 지나지 않는다.
            OnlineSession.Prepare(manager);

            if (role == SessionLaunch.Kind.Host)
            {
                // seed가 0이면(월드 없이 들어옴) 섬 씬이 검증된 시드 목록에서 고른다.
                if (!manager.HostRoom(roomName, (ulong)WorldLaunch.Seed))
                    Debug.LogWarning("[LocalMulti] 아웃게임에서 넘어와 방을 다시 열지 못했습니다: " + LocalSession.LastMessage);
                Destroy(gameObject);
                yield break;
            }

            yield return new WaitForSecondsRealtime(FirstJoinDelay);
            float giveUpAt = Time.realtimeSinceStartup + GiveUpSeconds;
            while (manager != null && !Joined && Time.realtimeSinceStartup < giveUpAt)
            {
                if (!NetworkClient.active)
                {
                    LocalSession.LastMessage = null;
                    manager.JoinRoom(address, 0);
                }

                // 접속·인증이 끝날 때까지 기다린다(성공하면 섬 씬으로 넘어감).
                // 방장 섬이 아직 준비 중이면 인증이 거절되고 끊기므로, 그때는 잠시 쉬고 다시.
                while (manager != null && NetworkClient.active && !Joined) yield return null;
                if (Joined) break;
                yield return new WaitForSecondsRealtime(RetryDelay);
            }

            if (!Joined)
                Debug.LogWarning($"[LocalMulti] 아웃게임에서 넘어와 방장({address})에게 접속하지 못했습니다: {LocalSession.LastMessage}");
            Destroy(gameObject);
        }
    }
}
