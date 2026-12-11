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
    /// - 섬 연결이 끝나면(ESC 나가기, 엔딩 뒤 나가기, 방장이 나감, 접속 실패) 아웃게임 타이틀로 돌아간다(T03).
    ///   스스로 나간 게 아니면 이유(<see cref="LocalSession.LastMessage"/>)를 <see cref="SessionLaunch.SetReturnNotice"/>로 넘겨 타이틀에서 보여 준다.
    /// - ESC 메뉴의 "나가기"는 <see cref="IslandExit.LeaveToTitle"/>로 들어온다(<see cref="LeaveIsland"/>).
    /// 아웃게임을 거치지 않은 섬(임시 로비)에서는 이 감시가 없으므로 지금처럼 임시 로비로 돌아간다.
    /// </summary>
    public sealed class LocalSessionWatch : MonoBehaviour
    {
        private const float CheckSeconds = 15f;
        // 섬에 접속하기까지 기다리는 시간(LocalOutgameLaunch는 20초까지 다시 시도한다).
        private const float ConnectWaitSeconds = 40f;
        // 섬에서 나온 뒤 로비 씬이 열릴 때까지 기다리는 최대 시간.
        private const float LeaveWaitSeconds = 5f;
        private const string LobbyScene = "LocalLobby";

        private static LocalSessionWatch _instance;

        private ILobbyApi _api;
        private bool _loggingOut;
        private bool _checking;
        private bool _leftByMe;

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
            if (_instance != null) _instance._leftByMe = true;
            manager.Leave();
        }

        /// <summary>아웃게임에서 섬으로 넘어올 때 부른다. 로그인하지 않았으면(목업·임시 로비) 아무것도 하지 않는다.</summary>
        public static void Begin()
        {
            if (_instance != null || !LobbyApi.Current.IsLoggedIn) return;
            var go = new GameObject(nameof(LocalSessionWatch));
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<LocalSessionWatch>();
        }

        private void Awake()
        {
            _api = LobbyApi.Current;
            _api.SessionLost += OnSessionLost;
        }

        private void OnDestroy()
        {
            if (_api != null) _api.SessionLost -= OnSessionLost;
            if (_instance == this) _instance = null;
        }

        private IEnumerator Start()
        {
            float giveUpAt = Time.realtimeSinceStartup + ConnectWaitSeconds;
            while (!NetworkClient.isConnected && Time.realtimeSinceStartup < giveUpAt) yield return null;

            while (NetworkClient.active && !_loggingOut)
            {
                float next = Time.realtimeSinceStartup + CheckSeconds;
                while (NetworkClient.active && Time.realtimeSinceStartup < next) yield return null;
                yield return Check();
            }

            // 섬 연결이 끊겼다(직접 나감, 엔딩 뒤 나감, 방장이 닫음, 접속 실패, 방장이 같은 계정의 옛 접속으로 끊음).
            // 이유는 끊긴 순간에 읽어 둔다(로비 씬이 열리면 지워질 수 있음).
            string notice = _leftByMe ? null : LocalSession.LastMessage;
            // 끊긴 이유가 로그인 대체인지 한 번 더 본다. 그렇다면 OnSessionLost가 로그인 화면으로 데려간다.
            if (!_loggingOut) yield return Check();
            if (_loggingOut) yield break;
            _loggingOut = true;
            SessionLaunch.SetReturnNotice(notice);
            yield return ReturnToOutgame();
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
            // Mirror가 섬을 닫으며 로비 씬(offline scene)을 여는 중에 다른 씬을 열면 꼬여서, 로비 씬이 열린 뒤에 넘어간다.
            float giveUpAt = Time.realtimeSinceStartup + LeaveWaitSeconds;
            while ((NetworkClient.active || NetworkServer.active || SceneManager.GetActiveScene().name != LobbyScene)
                   && Time.realtimeSinceStartup < giveUpAt)
                yield return null;

            // 섬 접속 관리자는 씬이 바뀌어도 남는다. 남아 있으면 아웃게임 대기실이 이걸 대기실 접속으로 잘못 쓰므로 없앤다.
            // (다음에 로비 씬이 열리면 씬에 있는 관리자가 다시 생긴다)
            var manager = LocalNetworkManager.Instance;
            if (manager != null) Destroy(manager.gameObject);
            yield return null;

            SceneManager.LoadScene(SessionLaunch.OutgameScene);
            Destroy(gameObject);
        }
    }
}
