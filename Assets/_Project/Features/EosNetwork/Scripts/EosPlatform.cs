using System;
using Epic.OnlineServices;
using Epic.OnlineServices.Connect;
using Epic.OnlineServices.Logging;
using Epic.OnlineServices.Platform;
using UnityEngine;

namespace ProjectCE.Features.EosNetwork
{
    /// <summary>
    /// EOS 시작과 로그인. 씬이 바뀌어도 하나만 남는다(<see cref="Ensure"/>).
    ///
    /// 로그인은 기기 ID(Connect DeviceID)로 뒤에서 자동으로 한다. 플레이어는 Epic 계정이 없어도 되고 화면에 아무것도 뜨지 않는다.
    /// 로그인하면 <see cref="LocalUserId"/>(ProductUserId)가 생긴다. 이게 P2P 주소다: 방장의 이 값을 알면 참가자가 접속할 수 있다.
    ///
    /// 주의: 기기 ID는 PC(윈도우 사용자)마다 하나라서, 한 PC에서 두 개를 띄우면 같은 ID가 되어 서로 접속할 수 없다.
    /// 한 PC에서 테스트할 때는 지금처럼 LAN(KCP)으로 하고, EOS는 PC 두 대로 테스트한다.
    /// </summary>
    public sealed class EosPlatform : MonoBehaviour
    {
        public static EosPlatform Instance { get; private set; }

        public PlatformInterface Platform { get; private set; }
        public ProductUserId LocalUserId { get; private set; }
        public bool IsLoggedIn => LocalUserId != null && LocalUserId.IsValid();

        /// <summary>로그인 진행 중(아직 성공도 실패도 아님).</summary>
        public bool IsStarting => _starting && !IsLoggedIn;

        private bool _starting;
        // 로그인 갱신 알림 등록 번호. 0이면 아직 등록 안 함.
        private ulong _expiryNotify;
        private ulong _statusNotify;
        private bool _refreshing;

        /// <summary>내 P2P 주소(ProductUserId 문자열). 로그인 전이면 빈 문자열.</summary>
        public string LocalAddress => IsLoggedIn ? LocalUserId.ToString() : "";

        /// <summary>지금 상태(디버그 화면용).</summary>
        public string Status { get; private set; } = "시작 전";

        /// <summary>로그인이 끝나면 한 번.</summary>
        public event Action LoggedIn;

        /// <summary>없으면 만든다. 설정 파일이 없으면 만들어도 로그인하지 않는다(<see cref="IsLoggedIn"/> = false).</summary>
        public static EosPlatform Ensure()
        {
            if (Instance == null)
            {
                var go = new GameObject("EOS");
                go.AddComponent<EosPlatform>();
            }

            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            Startup();
        }

        private void Update()
        {
            // EOS는 콜백(로그인 결과, P2P 접속 요청 등)을 Tick 안에서 부른다.
            Platform?.Tick();
        }

        private void OnApplicationQuit() => Close();

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Close();
                Instance = null;
            }
        }

        private void Startup()
        {
            var config = EosConfig.Load();
            if (config == null)
            {
                Status = "설정 파일 없음 (Config/eos.secret.json)";
                return;
            }

            if (!EosLibrary.Load())
            {
                Status = "EOS 라이브러리를 불러오지 못함";
                return;
            }

            var init = new InitializeOptions { ProductName = config.productName, ProductVersion = config.productVersion };
            var result = PlatformInterface.Initialize(ref init);
            // 에디터에서 Play를 다시 누르면 이미 초기화된 상태일 수 있다.
            if (result != Result.Success && result != Result.AlreadyConfigured)
            {
                Fail($"초기화 실패: {result}");
                return;
            }

            LoggingInterface.SetLogLevel(LogCategory.AllCategories, LogLevel.Warning);
            LoggingInterface.SetCallback((ref LogMessage message) => Debug.Log($"[EOS SDK] {message.Category}: {message.Message}"));

            var options = new Options
            {
                ProductId = config.productId,
                SandboxId = config.sandboxId,
                DeploymentId = config.deploymentId,
                ClientCredentials = new ClientCredentials { ClientId = config.clientId, ClientSecret = config.clientSecret },
                IsServer = false,
                // 우리는 Epic 오버레이(친구 창 등)를 쓰지 않는다.
                Flags = Application.isEditor ? PlatformFlags.LoadingInEditor | PlatformFlags.DisableOverlay : PlatformFlags.DisableOverlay,
                CacheDirectory = Application.temporaryCachePath,
            };
            Platform = PlatformInterface.Create(ref options);
            if (Platform == null)
            {
                Fail("플랫폼 생성 실패 (키 값을 확인하세요)");
                return;
            }

            Status = "로그인 중";
            _starting = true;
            CreateDeviceId();
        }

        // 1. 이 PC의 기기 ID를 만든다(이미 있으면 DuplicateNotAllowed → 그대로 씀).
        private void CreateDeviceId()
        {
            var options = new CreateDeviceIdOptions { DeviceModel = SystemInfo.deviceModel };
            Platform.GetConnectInterface().CreateDeviceId(ref options, null, (ref CreateDeviceIdCallbackInfo info) =>
            {
                if (info.ResultCode == Result.Success || info.ResultCode == Result.DuplicateNotAllowed)
                {
                    Login();
                }
                else
                {
                    Fail($"기기 ID 만들기 실패: {info.ResultCode}");
                }
            });
        }

        // 2. 기기 ID로 로그인. 처음인 기기면 InvalidUser가 오고, 이어서 사용자(ProductUserId)를 만든다.
        private void Login()
        {
            var options = new LoginOptions
            {
                Credentials = new Credentials { Type = ExternalCredentialType.DeviceidAccessToken, Token = null },
                // 기기 ID 로그인에는 표시 이름이 꼭 있어야 한다(다른 사람에게 보이지 않음).
                UserLoginInfo = new UserLoginInfo { DisplayName = "CastEmberPlayer" },
            };
            Platform.GetConnectInterface().Login(ref options, null, (ref LoginCallbackInfo info) =>
            {
                if (info.ResultCode == Result.Success)
                {
                    Succeed(info.LocalUserId);
                }
                else if (info.ResultCode == Result.InvalidUser)
                {
                    CreateUser(info.ContinuanceToken);
                }
                else
                {
                    Fail($"로그인 실패: {info.ResultCode}");
                }
            });
        }

        private void CreateUser(ContinuanceToken token)
        {
            var options = new CreateUserOptions { ContinuanceToken = token };
            Platform.GetConnectInterface().CreateUser(ref options, null, (ref CreateUserCallbackInfo info) =>
            {
                if (info.ResultCode == Result.Success)
                {
                    Succeed(info.LocalUserId);
                }
                else
                {
                    Fail($"사용자 만들기 실패: {info.ResultCode}");
                }
            });
        }

        private void Succeed(ProductUserId id)
        {
            bool refreshed = _refreshing && IsLoggedIn;
            _refreshing = false;
            LocalUserId = id;
            Status = "로그인됨";
            if (refreshed)
            {
                // 같은 기기 ID라 P2P 주소는 그대로다. 방·접속은 건드리지 않는다.
                Debug.Log($"[EOS] 로그인을 갱신했습니다. P2P 주소: {LocalAddress}");
                return;
            }

            Debug.Log($"[EOS] 로그인됨. 내 P2P 주소: {LocalAddress}");
            WatchExpiry();
            LoggedIn?.Invoke();
        }

        // EOS 로그인(Connect)은 약 1시간 뒤 만료된다. 만료되면 P2P가 InvalidAuth로 모두 멈춰서,
        // 1시간쯤 놀면 방장·참가자 연결이 다 끊겼다(12-18 빌드 테스트). 만료 약 10분 전에 오는 알림을 받아 같은 기기 ID로 다시 로그인한다.
        // 알림을 놓쳐 로그인이 풀린 경우(절전 등)도 상태 변경 알림으로 한 번 더 시도한다.
        private void WatchExpiry()
        {
            var connect = Platform.GetConnectInterface();
            if (_expiryNotify == 0)
            {
                var expiry = new AddNotifyAuthExpirationOptions();
                _expiryNotify = connect.AddNotifyAuthExpiration(ref expiry, null, (ref AuthExpirationCallbackInfo info) => Refresh("만료 전 갱신"));
            }

            if (_statusNotify == 0)
            {
                var status = new AddNotifyLoginStatusChangedOptions();
                _statusNotify = connect.AddNotifyLoginStatusChanged(ref status, null, (ref LoginStatusChangedCallbackInfo info) =>
                {
                    if (info.CurrentStatus == LoginStatus.NotLoggedIn) Refresh("로그인이 풀림");
                });
            }
        }

        private void Refresh(string why)
        {
            if (Platform == null || _refreshing) return;
            _refreshing = true;
            Debug.Log($"[EOS] 로그인을 다시 합니다 ({why}).");
            Login();
        }

        private void Fail(string message)
        {
            if (_refreshing)
            {
                // 갱신 실패: 지금 로그인은 아직 남아 있을 수 있다. 다음 알림(만료·상태 변경) 때 다시 시도한다.
                _refreshing = false;
                Debug.LogWarning("[EOS] 로그인 갱신 실패: " + message);
                return;
            }

            _starting = false;
            Status = message;
            Debug.LogError("[EOS] " + message);
        }

        private void Close()
        {
            if (Platform == null)
            {
                return;
            }

            _starting = false;
            var connect = Platform.GetConnectInterface();
            if (_expiryNotify != 0) connect.RemoveNotifyAuthExpiration(_expiryNotify);
            if (_statusNotify != 0) connect.RemoveNotifyLoginStatusChanged(_statusNotify);
            _expiryNotify = _statusNotify = 0;
            Platform.Release();
            Platform = null;
            LocalUserId = null;
            PlatformInterface.Shutdown();
            // 에디터: 라이브러리를 내려야 다음 Play에서 다시 초기화할 수 있다.
            EosLibrary.Unload();
        }
    }
}
