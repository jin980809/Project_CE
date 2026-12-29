using System;
using System.Threading.Tasks;
using ProjectCE.Core;
using ProjectCE.Core.Api;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 아웃게임 흐름 관리자. 씬에 하나 두고, 화면(View)은 이 컴포넌트만 보고 그린다.
    ///
    /// - 단계별 일은 각 Step(<see cref="LoginStep"/> 등)이 하고, **단계 사이의 순서는 이 파일의 "단계 순서" 구역에서만** 정한다.
    ///   UX 기획으로 순서가 바뀌면 여기만 고친다. (단계 목록과 그림은 <see cref="OutgameStep"/>)
    /// - 화면은 버튼이 눌리면 <c>flow.Run(() => flow.Login.LoginAsync(id, pw))</c>처럼 부른다.
    ///   요청 중 표시(<see cref="Busy"/>)와 실패 코드(<see cref="ErrorCode"/>)는 Run이 한곳에서 처리한다.
    /// - 화면이 바뀌어야 할 때마다 <see cref="Changed"/>가 불린다.
    /// </summary>
    public sealed class OutgameFlow : MonoBehaviour
    {
        [Tooltip("방장이 Mirror 호스트를 여는 포트 (KCP, UDP)")]
        [SerializeField] private ushort _hostPort = 7777;

        [Tooltip("START 뒤에 여는 씬. 섬 접속(LocalNetworkManager)이 있는 로비 씬. Build Settings에 들어 있어야 한다")]
        [SerializeField] private string _islandLobbyScene = "LocalLobby";

        public ILobbyApi Api { get; private set; }
        public ISessionNetwork Network { get; private set; }

        public LoginStep Login { get; private set; }
        public PasswordResetStep PasswordReset { get; private set; }
        public NicknameStep Nickname { get; private set; }
        public JoinStep Join { get; private set; }
        public CreateRoomStep CreateRoom { get; private set; }
        public WardrobeStep Wardrobe { get; private set; }
        public RoomStep Room { get; private set; }
        public SettingsStep Settings { get; private set; }

        /// <summary>대기실로 쓰는 선착장 씬.</summary>
        public OutgameDock Dock { get; private set; }

        /// <summary>지금 단계.</summary>
        public OutgameStep Current { get; private set; } = OutgameStep.Login;

        /// <summary>요청 중. 화면은 이때 버튼을 막는다.</summary>
        public bool Busy { get; private set; }

        /// <summary>마지막 실패 코드 (ApiErrorCodes 또는 OutgameErrors). 없으면 null. 문구는 화면이 정한다.</summary>
        public string ErrorCode { get; private set; }

        /// <summary>섬에서 돌아온 이유처럼 코드가 없는 안내 문구(예: "방장이 방을 닫았어요."). 실패 문구 자리에 같이 보인다. 없으면 null.</summary>
        public string Notice { get; private set; }

        // 플레이 로비 목록을 저절로 새로 받는 간격(와이어프레임에 새로고침 버튼이 없음).
        private const float LobbyRefreshSeconds = 5f;
        private float _nextLobbyRefresh;
        private bool _prepared = true;

        /// <summary>내 계정. 로그인 전이면 null.</summary>
        public AccountProfile Me => Api.Me;

        public ushort HostPort => _hostPort;

        /// <summary>단계, 요청 상태, 데이터가 바뀌었다. 화면은 다시 그린다.</summary>
        public event Action Changed;

        private void Awake()
        {
            Api = LobbyApi.Current;
            Network = new MirrorSessionNetwork();

            Login = new LoginStep(this);
            PasswordReset = new PasswordResetStep(this);
            Nickname = new NicknameStep(this);
            Join = new JoinStep(this);
            CreateRoom = new CreateRoomStep(this);
            Wardrobe = new WardrobeStep(this);
            Room = new RoomStep(this);
            Settings = new SettingsStep(this);
            // 씬을 다시 만들지 않아도 되게 코드로 붙인다.
            Dock = gameObject.AddComponent<OutgameDock>();
            Dock.Bind(this);

            Api.SessionLost += OnSessionLost;
            Network.Disconnected += OnNetworkDisconnected;
            Network.RoomStateChanged += OnRoomStateChanged;

            // 서버 설정이 없는 빌드: 아이디를 치기 전에 바로 알린다.
            if (LobbyApi.ServerConfigMissing)
            {
                ErrorCode = OutgameErrors.ServerConfigMissing;
            }

            // 섬에서 로그인이 끊겨 돌아왔다(다른 곳에서 같은 계정으로 로그인 등). 로그인 화면에서 이유를 보여 준다.
            var loggedOut = SessionLaunch.TakeLoggedOut();
            if (loggedOut != null)
            {
                Current = OutgameStep.Login;
                ErrorCode = loggedOut;
                SavedLogin.Clear();
            }

            // 다른 씬에서 돌아왔는데 이미 로그인돼 있으면 로그인을 건너뛴다(섬에서 나오면 타이틀로).
            if (Api.IsLoggedIn)
            {
                Run(AfterLogin);
            }
            else if (loggedOut == null && !LobbyApi.IsMock)
            {
                // 게임을 켰다: 지난번에 자동 로그인을 켜 두었으면 바로 로그인한다.
                var saved = SavedLogin.Load();
                if (saved != null)
                {
                    Run(() => Login.ResumeAsync(saved));
                }
            }

            // 섬에서 돌아온 이유(방장이 방을 닫음, 접속 실패 등). Run이 시작할 때 안내를 지우므로 그 뒤에 넣는다.
            Notice = SessionLaunch.TakeReturnNotice();
        }

        private void OnDestroy()
        {
            Api.SessionLost -= OnSessionLost;
            Network.Disconnected -= OnNetworkDisconnected;
            Network.RoomStateChanged -= OnRoomStateChanged;
        }

        private void Update()
        {
            Network.Tick();

            // 섬 준비가 끝나는 순간 준비·출발 버튼이 풀리게 화면에 알린다.
            var prepared = Current != OutgameStep.WaitingRoom || Room.Prepared;
            if (prepared != _prepared)
            {
                _prepared = prepared;
                NotifyChanged();
            }

            // 플레이 로비에 있는 동안 방 목록을 저절로 새로 받는다. 요청 중이거나 팝업(로비 생성하기)이 떠 있으면 건너뛴다.
            if (Current == OutgameStep.Join && !Busy && Time.unscaledTime >= _nextLobbyRefresh)
            {
                _nextLobbyRefresh = Time.unscaledTime + LobbyRefreshSeconds;
                _ = Join.RefreshQuietlyAsync();
            }
        }

        private void OnApplicationQuit()
        {
            // 방장이 창을 닫을 때 방을 닫아 둔다. 실패해도 하트비트가 끊기면 잠시 뒤 목록에서 빠진다.
            Room.LeaveWithoutWaiting();
        }

        /// <summary>
        /// 화면의 버튼이 부르는 입구. 요청 중이면 무시하고, 실패하면 <see cref="ErrorCode"/>에 코드를 남긴다.
        /// </summary>
        public async void Run(Func<Task> action)
        {
            if (Busy)
            {
                return;
            }

            Busy = true;
            ErrorCode = null;
            Notice = null;
            NotifyChanged();
            try
            {
                await action();
            }
            catch (ApiException e)
            {
                ErrorCode = e.Code;
                Debug.Log($"[Outgame] 요청 실패 {e}");
            }
            catch (OutgameException e)
            {
                ErrorCode = e.Code;
                Debug.Log($"[Outgame] {e.Code}: {e.Message}");
            }
            catch (Exception e)
            {
                ErrorCode = OutgameErrors.Unknown;
                Debug.LogException(e);
            }
            finally
            {
                if (this != null)
                {
                    Busy = false;
                    NotifyChanged();
                }
            }
        }

        /// <summary>실패는 아니지만 알려야 할 것(예: 인터넷으로만 방을 엶). 실패 문구 자리에 보인다.</summary>
        internal void ShowNotice(string text)
        {
            Notice = text;
            NotifyChanged();
        }

        /// <summary>화면에서 실패 문구를 닫을 때.</summary>
        public void ClearError()
        {
            ErrorCode = null;
            Notice = null;
            NotifyChanged();
        }

        /// <summary>게임 종료. 방에 있으면 나오고 끈다. 에디터에서는 플레이를 멈춘다.</summary>
        public void Quit()
        {
            Room.LeaveWithoutWaiting();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        internal void NotifyChanged()
        {
            // 섬으로 넘어가 이 씬이 닫힌 뒤에도 방장 하트비트(RoomStep)가 계속 돌며 부른다. 화면이 없으니 알리지 않는다.
            if (this == null)
            {
                return;
            }

            Changed?.Invoke();
        }

        // ================= 단계 순서 (UX 기획에 따라 바뀌는 곳은 여기뿐) =================

        // 로그인 → (닉네임 없으면 닉네임) → 타이틀
        internal Task AfterLogin() =>
            Api.Me != null && Api.Me.HasNickname ? GoToAsync(OutgameStep.MainMenu) : GoToAsync(OutgameStep.Nickname);

        internal Task AfterNickname() => GoToAsync(OutgameStep.MainMenu);

        internal Task AfterLogout() => GoToAsync(OutgameStep.Login);

        // 로그인 → 회원가입 / 비밀번호 재설정 팝업 → (← 로그인으로)
        public void OpenRegister() => Run(() => GoToAsync(OutgameStep.Register));

        public void OpenPasswordReset() => Run(() => GoToAsync(OutgameStep.PasswordReset));

        public void BackToLogin() => Run(() => GoToAsync(OutgameStep.Login));

        public void BackToMainMenu() => Run(() => GoToAsync(OutgameStep.MainMenu));

        // 타이틀 → 설정
        public void OpenSettings()
        {
            Settings.Reset();
            Run(() => GoToAsync(OutgameStep.Settings));
        }

        // 타이틀 → 플레이 로비 → 로비 생성하기 팝업
        public void OpenLobby() => Run(() => GoToAsync(OutgameStep.Join));

        public void OpenCreateRoom() => Run(() => GoToAsync(OutgameStep.CreateRoom));

        public void BackToLobby() => Run(() => GoToAsync(OutgameStep.Join));

        // 방 열기 / 참가 → 대기실 → (출발) → 인게임
        internal Task AfterEnterRoom() => GoToAsync(OutgameStep.WaitingRoom);

        // 대기실에서 나오면 플레이 로비로
        internal Task AfterLeaveRoom() => GoToAsync(OutgameStep.Join);

        private async Task GoToAsync(OutgameStep step)
        {
            Current = step;
            NotifyChanged();

            // 들어갈 때 목록을 새로 받는 단계
            switch (step)
            {
                case OutgameStep.Join:
                    _nextLobbyRefresh = Time.unscaledTime + LobbyRefreshSeconds;
                    await Join.RefreshAsync();
                    break;
                case OutgameStep.CreateRoom:
                    await CreateRoom.RefreshAsync();
                    break;
            }
        }

        // 대기실 상태가 바뀜: 방장이 출발했고 나도 준비됐으면(방장은 항상) 인게임으로.
        // 출발 뒤에 들어온 참가자는 준비하는 순간 여기서 합류한다.
        private void OnRoomStateChanged()
        {
            Room.OnRoomStateChanged();
            if (Current == OutgameStep.WaitingRoom && Room.GameStarted && (Room.IsHost || Room.IsReady))
            {
                Current = OutgameStep.InGame;
                StartCoroutine(LaunchIsland());
            }

            NotifyChanged();
        }

        // 진행 중인 방에 늦게 온 참가자가 섬 준비를 끝내고 출발했다.
        internal void JoinRunningIsland()
        {
            Current = OutgameStep.InGame;
            StartCoroutine(LaunchIsland());
            NotifyChanged();
        }

        // 대기실 → 섬 (T01). 대기실 접속을 닫고 로비 씬을 연다. 로비 씬의 섬 접속(LocalMulti)이 SessionLaunch를 읽어
        // 방장은 같은 월드로 방을 다시 열고, 참가자는 같은 방장에게 다시 접속한다. 그 뒤 섬 씬으로 가는 건 지금 로컬 멀티와 같다.
        private System.Collections.IEnumerator LaunchIsland()
        {
            // 선착장에서 비행기가 떠나는 장면(DockDeparture). 접속은 그대로 두고, 모두 같은 시간만큼 본 뒤 넘어간다.
            if (Dock.CanDepart)
            {
                _departing = true;
                yield return new WaitForSecondsRealtime(DockLobby.DepartSeconds);
                _departing = false;
                if (Current != OutgameStep.InGame)
                {
                    yield break; // 보는 동안 방장이 나감
                }

                NotifyChanged();
            }

            // 방장은 "출발" 상태가 참가자들에게 도착할 시간을 준 뒤 닫는다. 바로 닫으면 참가자는 끊김으로 받는다.
            if (Room.IsHost)
            {
                yield return new WaitForSecondsRealtime(HostLaunchDelay);
            }

            if (Current != OutgameStep.InGame)
            {
                yield break; // 기다리는 동안 나감
            }

            Room.LaunchIsland();
            SceneManager.LoadScene(_islandLobbyScene);
        }

        // 출발 장면이 길어진 만큼 PC마다 끝나는 때가 더 어긋날 수 있어 1초에서 늘렸다.
        private const float HostLaunchDelay = 2f;

        private bool _departing;

        /// <summary>선착장에서 비행기가 떠나는 장면을 보여 주는 중. 이때는 로딩 화면으로 가리지 않는다.</summary>
        public bool Departing => _departing && Current == OutgameStep.InGame;

        // ================= 끊김 처리 =================

        // 다른 곳에서 같은 계정으로 로그인했거나 세션이 만료됐다. 방에 있었으면 나오고 로그인으로 돌아간다.
        private void OnSessionLost(string code)
        {
            Room.LeaveWithoutWaiting();
            SavedLogin.Clear();
            Current = OutgameStep.Login;
            ErrorCode = code;
            NotifyChanged();
        }

        // 방장: 서버에서 내 방이 닫혔다 (월드 삭제, 다른 곳에서 새 방을 엶 등). 방에서 나와 플레이 로비로 간다.
        // 서버 방은 이미 닫혔으므로 닫기 요청은 보내지 않는다.
        // TODO(인게임): 인게임 중이면 바로 내보내지 말고 "로비 목록에서 빠짐" 안내만 할지 정한다.
        internal void OnHostRoomClosed()
        {
            Room.LeaveWithoutWaiting(closeOnServer: false);
            Current = OutgameStep.Join;
            ErrorCode = ApiErrorCodes.RoomNotFound;
            NotifyChanged();
        }

        // 참가자 연결이 끊겼다 (방장 종료, 접속 실패). 플레이 로비로 돌아간다.
        private void OnNetworkDisconnected()
        {
            if (Current != OutgameStep.WaitingRoom && Current != OutgameStep.InGame)
            {
                return;
            }

            Room.LeaveWithoutWaiting();
            Current = OutgameStep.Join;
            ErrorCode = OutgameErrors.Disconnected;
            NotifyChanged();
        }
    }
}
