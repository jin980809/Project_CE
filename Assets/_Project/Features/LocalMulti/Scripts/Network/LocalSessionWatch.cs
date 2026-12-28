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
    /// 아웃게임에서 섬에 들어간 동안 로그인이 살아 있는지 지켜본다. 한 계정은 한 PC에서만 논다(뒤에 로그인한 PC가 남는다).
    ///
    /// 왜 필요한가: 로비 서버는 같은 계정으로 새로 로그인하면 옛 로그인을 끊지만(SESSION_REPLACED),
    /// 섬에서 노는 동안 참가자 PC는 로비 서버에 아무것도 묻지 않아서 끊긴 걸 몰랐다. 그래서 옛 PC가 계속 플레이됐다.
    ///
    /// - 섬에 있는 동안 <see cref="CheckSeconds"/>마다 로비 서버에 내 계정을 묻는다. 대체됐으면 로비 API가 SessionLost를 알린다.
    /// - 섬 연결이 끊기면 한 번 더 묻는다. 같은 섬에 같은 계정이 들어오면 방장이 옛 접속을 끊는데(LocalAuthenticator),
    ///   그때 "방장이 방을 닫음"이 아니라 "다른 곳에서 로그인"으로 알리려고.
    /// - 로그인이 끊겼으면: 방장이면 섬을 저장하고, 섬에서 나와 아웃게임 로그인 화면으로 간다. 이유는 <see cref="SessionLaunch.SetLoggedOut"/>로 넘긴다.
    /// - 참가자가 스스로 나가지 않았는데 끊기면 방장을 최대 3분 기다렸다가 다시 들어간다(<see cref="HostReturnWait"/>).
    ///   방장이 방을 닫은 것이면 기다리지 않도록, 방장 PC는 섬을 닫는 즉시 로비 서버의 방도 닫는다.
    /// - 섬 연결이 끝나면(ESC 나가기, 엔딩 뒤 나가기, 방장이 나감, 접속 실패) 아웃게임 타이틀로 돌아간다(T03).
    ///   스스로 나간 게 아니면 이유(<see cref="LocalSession.LastMessage"/>)를 <see cref="SessionLaunch.SetReturnNotice"/>로 넘겨 타이틀에서 보여 준다.
    /// - ESC 메뉴의 "나가기"는 <see cref="IslandExit.LeaveToTitle"/>로 들어온다(<see cref="LeaveIsland"/>).
    /// 아웃게임을 거치지 않은 섬(임시 로비)에서는 이 감시가 없으므로 지금처럼 임시 로비로 돌아간다.
    /// </summary>
    public sealed class LocalSessionWatch : MonoBehaviour
    {
        private const float CheckSeconds = 15f;
        // 섬에 접속하기까지 기다리는 시간. 빌드에서 섬 생성이 1분 넘게 걸려, 40초면 방장이 섬에 들어가자마자 방을 닫고 나왔다(12-18).
        // 출발 화면(IslandLoadingScreen)과 같은 3분.
        private const float ConnectWaitSeconds = 180f;
        // 섬에서 나온 뒤 로비 씬이 열릴 때까지 기다리는 최대 시간.
        private const float LeaveWaitSeconds = 5f;
        private const string LobbyScene = "LocalLobby";

        private static LocalSessionWatch _instance;

        private ILobbyApi _api;
        private bool _loggingOut;
        private bool _checking;
        private bool _leftByMe;
        // 나갈 때 거치는 임시 로비를 가리는 화면. 방장을 기다리는 동안(_waiting)은 기다리는 화면이 대신 가린다.
        private HostReturnScreen _cover;
        private bool _waiting;
        private long _roomId;
        private bool _host;
        private bool _roomClosed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _instance = null;

        // ESC 메뉴(다른 기능)가 LocalMulti를 직접 참조하지 않고 부르도록 Core의 IslandExit에 붙인다.
        // IslandExit는 SubsystemRegistration에서 비워지므로 그 뒤(BeforeSceneLoad)에 붙인다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterExit() => IslandExit.Register(LeaveIsland, () => InIsland && NetworkServer.active, () => InIsland);

        // 섬 접속(LocalNetworkManager)이 켜져 있는지. 아웃게임 대기실도 Mirror를 쓰므로 관리자가 섬 쪽인지까지 본다.
        private static bool InIsland =>
            LocalNetworkManager.Instance != null && NetworkManager.singleton == LocalNetworkManager.Instance
            && (NetworkClient.active || NetworkServer.active);

        /// <summary>
        /// ESC 메뉴 "나가기". 아웃게임에서 들어온 섬이면 섬에서 나와 타이틀로, 아니면(임시 로비) 섬에서 나오기만 한다.
        /// 방장이면 <see cref="LocalNetworkManager.Leave"/>가 닫기 전에 저장하고, 참가자들은 끊겨서 타이틀로 돌아간다.
        /// </summary>
        private static void LeaveIsland()
        {
            var manager = LocalNetworkManager.Instance;
            if (manager == null) return;
            // 감시가 연결 끊김을 보고 타이틀로 데려간다(Start의 끝). 스스로 나갔으니 안내는 없다.
            if (_instance != null)
            {
                _instance._leftByMe = true;
                _instance.ShowCover();
            }
            manager.Leave();
        }

        /// <summary>아웃게임에서 섬으로 넘어올 때 부른다. 로그인하지 않았으면(목업·임시 로비) 아무것도 하지 않는다.</summary>
        /// <param name="lobbyRoomId">로비 서버의 방 번호. 모르면 0(방장을 기다리지 않음).</param>
        public static void Begin(long lobbyRoomId, bool host)
        {
            if (_instance != null || !LobbyApi.Current.IsLoggedIn) return;
            var go = new GameObject(nameof(LocalSessionWatch));
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<LocalSessionWatch>();
            _instance._roomId = lobbyRoomId;
            _instance._host = host;
        }

        private void Awake()
        {
            _api = LobbyApi.Current;
            _api.SessionLost += OnSessionLost;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDestroy()
        {
            if (_api != null) _api.SessionLost -= OnSessionLost;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_instance == this) _instance = null;
        }

        // 섬이 닫히면 Mirror가 임시 로비 씬을 연다. 어떻게 나왔든 그 씬이 그려지기 전에 가린다(12-28).
        // 처음 섬에 들어갈 때 거치는 임시 로비는 이 감시가 생기기 전에 열리므로 해당되지 않는다.
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == LobbyScene)
            {
                if (!_waiting) ShowCover();
            }
            else if (scene.name != SessionLaunch.OutgameScene) HideCover(); // 섬으로 다시 들어갔다
        }

        private void ShowCover()
        {
            if (_cover != null) return;
            _cover = HostReturnScreen.Show(transform);
            _cover.ShowLeaving();
        }

        private void HideCover()
        {
            if (_cover == null) return;
            _cover.gameObject.SetActive(false);
            Destroy(_cover.gameObject);
            _cover = null;
        }

        private IEnumerator Start()
        {
            float giveUpAt = Time.realtimeSinceStartup + ConnectWaitSeconds;
            while (!NetworkClient.isConnected && Time.realtimeSinceStartup < giveUpAt) yield return null;

            string notice;
            while (true)
            {
                // 섬에 한 번이라도 들어갔는지. 들어가지도 못한 접속 실패는 기다리지 않는다.
                bool entered = false;
                while (NetworkClient.active && !_loggingOut)
                {
                    float next = Time.realtimeSinceStartup + CheckSeconds;
                    while (NetworkClient.active && Time.realtimeSinceStartup < next)
                    {
                        entered |= NetworkClient.ready && SceneManager.GetActiveScene().name != LobbyScene;
                        yield return null;
                    }
                    if (NetworkClient.active) yield return Check();
                }

                // 섬 연결이 끊겼다(직접 나감, 엔딩 뒤 나감, 방장이 닫음, 방장이 튕김, 접속 실패, 방장이 같은 계정의 옛 접속으로 끊음).
                // 이유는 끊긴 순간에 읽어 둔다(로비 씬이 열리면 지워질 수 있음).
                notice = _leftByMe ? null : LocalSession.LastMessage;
                if (_host) CloseLobbyRoom();
                // 끊긴 이유가 로그인 대체인지 한 번 더 본다. 그렇다면 OnSessionLost가 로그인 화면으로 데려간다.
                if (!_loggingOut && (_host || _leftByMe || !entered || _roomId == 0)) yield return Check();
                if (_loggingOut) yield break;
                if (_host || _leftByMe || !entered || _roomId == 0) break;

                // 참가자: 방장이 튕겼거나 내 인터넷이 끊겼을 수 있다. 로그인 대체는 방 상태를 물을 때 같이 드러난다(SessionLost).
                var wait = new HostReturnWait(_api, _roomId, () => _loggingOut);
                _waiting = true;
                HideCover();
                yield return wait.Run(transform);
                _waiting = false;
                if (_loggingOut) yield break;
                if (!wait.Returned)
                {
                    notice = wait.Notice;
                    break;
                }
                _roomId = wait.RoomId;
            }

            _loggingOut = true;
            SessionLaunch.SetReturnNotice(notice);
            yield return ReturnToOutgame();
        }

        // 방장: 섬을 닫았으면 로비 서버의 방도 바로 닫는다. 아웃게임 하트비트도 닫지만 최대 10초 늦어서,
        // 그동안 참가자가 "방장이 튕겼다"고 보고 기다리게 된다. 둘 다 닫아도 두 번째는 "방 없음"으로 끝날 뿐이다.
        private async void CloseLobbyRoom()
        {
            if (_roomClosed || _roomId == 0 || !_api.IsLoggedIn) return;
            _roomClosed = true;
            try
            {
                await _api.CloseRoomAsync(_roomId);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[LocalMulti] 로비 서버의 방을 닫지 못했습니다(참가자가 잠시 기다릴 수 있음): " + e.Message);
            }
        }

        // 방장이 섬에서 게임을 꺼도 직접 닫은 것이다. 요청이 나갈 시간을 조금 준다(저장·올리기는 WorldSaveRunner가 끝낸 뒤라 여기서 멈춰도 된다).
        // 튕긴 상황을 시험하려면 작업 관리자로 방장 게임을 강제로 끝낸다(그때는 여기가 불리지 않는다).
        private void OnApplicationQuit()
        {
            if (!_host || _roomClosed) return;
            CloseLobbyRoom();
            System.Threading.Thread.Sleep(300);
        }

        // 로그인이 끊겼으면 로비 API가 SessionLost를 알린다(OnSessionLost). 서버에 닿지 못한 실패는 다음에 다시 묻는다.
        private IEnumerator Check()
        {
            if (_checking || !_api.IsLoggedIn) yield break;
            _checking = true;
            Task task = _api.GetMeAsync();
            while (!task.IsCompleted) yield return null;
            _checking = false;
            if (task.IsFaulted && !(task.Exception?.InnerException is ApiException))
                Debug.LogWarning("[LocalMulti] 로그인 확인 실패: " + task.Exception?.InnerException?.Message);
        }

        private void OnSessionLost(string code)
        {
            if (_loggingOut) return;
            _loggingOut = true;
            StartCoroutine(LogOut(code));
        }

        private IEnumerator LogOut(string code)
        {
            Debug.Log($"[LocalMulti] 로그인이 끊겨({code}) 섬에서 나와 로그인 화면으로 갑니다.");
            SessionLaunch.SetLoggedOut(code);

            // 방장이면 Leave가 섬을 닫기 전에 저장한다(클라우드 올리기는 로그인이 끊겨 실패해도 다음 로그인 때 올라간다).
            var manager = LocalNetworkManager.Instance;
            if (manager != null && (NetworkClient.active || NetworkServer.active)) manager.Leave();
            yield return ReturnToOutgame();
        }

        // 섬에서 나온 뒤 아웃게임 씬으로 간다. 로그인 화면으로 갈지 타이틀로 갈지는 아웃게임이 로그인 상태를 보고 정한다.
        private IEnumerator ReturnToOutgame()
        {
            ShowCover();
            // Mirror가 섬을 닫으며 로비 씬(offline scene)을 여는 중에 다른 씬을 열면 꼬여서, 로비 씬이 열린 뒤에 넘어간다.
            float giveUpAt = Time.realtimeSinceStartup + LeaveWaitSeconds;
            while ((NetworkClient.active || NetworkServer.active || SceneManager.GetActiveScene().name != LobbyScene)
                   && Time.realtimeSinceStartup < giveUpAt)
                yield return null;

            // 섬 접속 관리자는 씬이 바뀌어도 남는다. 남아 있으면 아웃게임 대기실이 이걸 대기실 접속으로 잘못 쓰므로 없앤다.
            // (다음에 로비 씬이 열리면 씬에 있는 관리자가 다시 생긴다)
            // 5초 안에 안 꺼졌으면(섬 생성 중 멈춤 등) 직접 끈다. 켜진 채 없애면 Mirror 연결이 남아,
            // 아웃게임 대기실이 그 연결에 대기실 메시지를 보내 섬 서버가 끊었다(12-18 로그 "Unknown message id").
            var manager = LocalNetworkManager.Instance;
            if (manager != null)
            {
                if (NetworkServer.active) manager.StopHost();
                else if (NetworkClient.active) manager.StopClient();
                Destroy(manager.gameObject);
            }
            yield return null;

            SceneManager.LoadScene(SessionLaunch.OutgameScene);
            // 씬은 다음 프레임에 바뀐다. 아웃게임이 첫 화면을 그릴 때까지 가리개를 남긴다(이 오브젝트와 함께 사라짐).
            for (int i = 0; i < 3; i++) yield return null;
            Destroy(gameObject);
        }
    }
}
