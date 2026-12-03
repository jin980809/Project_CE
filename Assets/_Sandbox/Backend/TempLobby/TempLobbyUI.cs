using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using kcp2k;
using Mirror;
using UnityEngine;

namespace ProjectCE.Sandbox.Backend.TempLobby
{
    /// <summary>
    /// [임시] 로그인 → 닉네임 → 방 목록 → 방 만들기/참가 → Mirror 접속까지 한 화면에서 확인하는 테스트 UI.
    /// 빈 씬의 빈 GameObject 하나에 이 컴포넌트만 붙이면 된다. NetworkManager와 KCP Transport는 실행 중에 만든다.
    /// 화면은 IMGUI(OnGUI)로 그린다. 정식 UI는 UI 담당이 따로 만든다.
    /// </summary>
    public sealed class TempLobbyUI : MonoBehaviour
    {
        private enum Page { Login, Nickname, Lobby, InRoom }

        private const string PrefsServerUrl = "ce.temp.serverUrl";
        private const string PrefsLoginId = "ce.temp.loginId";
        private const ushort DefaultPort = 7777;

        private Page _page = Page.Login;
        private TempApiClient _api;
        private TempNetworkManager _net;
        private KcpTransport _transport;

        // 입력칸
        private string _serverUrl;
        private string _loginId = "";
        private string _password = "";
        private string _nickname = "";
        private string _roomName = "테스트 방";
        private string _roomPassword = "";
        private string _hostAddress = "";
        private string _hostPort = DefaultPort.ToString();
        private string _joinPassword = "";
        private string _chat = "";

        // 상태
        private string _myNickname = "";
        private string _status = "";
        private bool _busy;
        private TempApiClient.RoomSummary[] _rooms = Array.Empty<TempApiClient.RoomSummary>();
        private long _selectedRoomId;
        private long _hostingRoomId;
        private Coroutine _heartbeat;
        private Vector2 _roomScroll;
        private Vector2 _chatScroll;

        private void Awake()
        {
            _serverUrl = ReadServerUrl();
            _loginId = PlayerPrefs.GetString(PrefsLoginId, "");
            _hostAddress = FindLanAddress();
            CreateNetworkManager();
        }

        // 씬에 NetworkManager를 미리 두지 않고 여기서 만든다.
        // 비활성 상태로 만들고 설정을 다 넣은 뒤 켜야 NetworkManager.Awake가 Transport를 제대로 찾는다.
        private void CreateNetworkManager()
        {
            var go = new GameObject("TempNetworkManager");
            go.SetActive(false);
            _transport = go.AddComponent<KcpTransport>();
            _net = go.AddComponent<TempNetworkManager>();
            _net.transport = _transport;
            _net.autoCreatePlayer = false; // 플레이어 프리팹 없이 메시지만 쓴다
            _net.maxConnections = 4;
            _net.ClientDisconnected += OnClientDisconnected;
            go.SetActive(true);
        }

        private void OnDestroy()
        {
            if (_net != null) _net.ClientDisconnected -= OnClientDisconnected;
        }

        private void OnApplicationQuit()
        {
            // 방장이 창을 닫을 때 방을 닫아 둔다. 실패해도 하트비트가 끊기면 30초 뒤 목록에서 빠진다.
            if (_hostingRoomId != 0 && _api != null)
            {
                _ = _api.CloseRoom(_hostingRoomId);
            }
        }

        // ----------------------------------------------------------------- 화면

        private void OnGUI()
        {
            // 해상도가 달라도 비슷한 크기로 보이게 720p 기준으로 확대한다.
            var scale = Mathf.Max(1f, UnityEngine.Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            GUILayout.BeginArea(new Rect(20, 20, 640, 680), GUI.skin.box);
            GUILayout.Label($"[임시] CAST EMBER 로비 테스트 — {_page}");
            GUI.enabled = !_busy;

            switch (_page)
            {
                case Page.Login: DrawLogin(); break;
                case Page.Nickname: DrawNickname(); break;
                case Page.Lobby: DrawLobby(); break;
                case Page.InRoom: DrawInRoom(); break;
            }

            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            if (!string.IsNullOrEmpty(_status)) GUILayout.Label(_status);
            GUILayout.EndArea();
        }

        private void DrawLogin()
        {
            _serverUrl = Field("서버 주소", _serverUrl);
            _loginId = Field("아이디", _loginId);
            GUILayout.BeginHorizontal();
            GUILayout.Label("비밀번호", GUILayout.Width(110));
            _password = GUILayout.PasswordField(_password, '*');
            GUILayout.EndHorizontal();
            GUILayout.Label("아이디: 영문 소문자로 시작 4~20자 / 비밀번호: 8~64자");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("로그인")) Run(Login);
            if (GUILayout.Button("가입")) Run(Register);
            GUILayout.EndHorizontal();
        }

        private void DrawNickname()
        {
            GUILayout.Label("닉네임을 정해 주세요. (2글자 이상, 한글 2 / 영문·숫자 1로 세서 너비 16 이하)");
            _nickname = Field("닉네임", _nickname);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("중복 확인")) Run(CheckNickname);
            if (GUILayout.Button("이걸로 정하기")) Run(SetNickname);
            GUILayout.EndHorizontal();
        }

        private void DrawLobby()
        {
            GUILayout.Label($"내 닉네임: {_myNickname}");

            GUILayout.Space(6);
            GUILayout.Label("── 방 목록 ──");
            if (GUILayout.Button("새로고침")) Run(RefreshRooms);
            _roomScroll = GUILayout.BeginScrollView(_roomScroll, GUILayout.Height(200));
            if (_rooms.Length == 0) GUILayout.Label("(열린 방 없음)");
            foreach (var room in _rooms)
            {
                var label = $"{(room.locked ? "[잠금]" : "[공개]")} {room.name}  |  방장 {room.hostNickname}  |  {room.currentPlayers}/{room.maxPlayers}명  |  {room.daysSurvived}일째";
                if (GUILayout.Toggle(_selectedRoomId == room.roomId, label, GUI.skin.button)) _selectedRoomId = room.roomId;
            }
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            GUILayout.Label("비밀번호", GUILayout.Width(110));
            _joinPassword = GUILayout.TextField(_joinPassword);
            if (GUILayout.Button("참가", GUILayout.Width(120)) && _selectedRoomId != 0) Run(JoinRoom);
            GUILayout.EndHorizontal();

            GUILayout.Space(10);
            GUILayout.Label("── 방 만들기 (내가 방장) ──");
            _roomName = Field("방 이름", _roomName);
            _roomPassword = Field("비밀번호", _roomPassword);
            GUILayout.Label("비밀번호를 비우면 공개방");
            _hostAddress = Field("내 사내 IP", _hostAddress);
            _hostPort = Field("포트", _hostPort);
            GUILayout.Label("같은 PC 두 창으로 테스트할 땐 127.0.0.1도 됨");
            if (GUILayout.Button("방 만들기")) Run(CreateRoom);
        }

        private void DrawInRoom()
        {
            var role = NetworkServer.active ? "방장" : "참가자";
            var link = NetworkClient.isConnected ? "연결됨" : "연결 중...";
            GUILayout.Label($"{role} | {link} | Mirror 주소 {_net.networkAddress}:{_transport.Port}");

            GUILayout.Label("── 접속자 (Mirror로 받은 명단) ──");
            foreach (var name in _net.Roster) GUILayout.Label(" • " + name);

            GUILayout.Label("── 채팅 (Mirror 메시지) ──");
            _chatScroll = GUILayout.BeginScrollView(_chatScroll, GUILayout.Height(220));
            foreach (var line in _net.ChatLog) GUILayout.Label(line);
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            _chat = GUILayout.TextField(_chat);
            var enter = Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return;
            if (GUILayout.Button("보내기", GUILayout.Width(120)) || enter)
            {
                _net.SendChat(_chat);
                _chat = "";
                _chatScroll.y = float.MaxValue;
            }
            GUILayout.EndHorizontal();

            if (GUILayout.Button("나가기")) Leave();
        }

        private static string Field(string label, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(110));
            value = GUILayout.TextField(value ?? "");
            GUILayout.EndHorizontal();
            return value;
        }

        // ----------------------------------------------------------------- 동작

        private async void Run(Func<System.Threading.Tasks.Task> action)
        {
            _busy = true;
            _status = "...";
            try
            {
                await action();
            }
            catch (TempApiClient.ApiError e)
            {
                _status = $"실패: {e.Code} ({e.Message})";
                // 다른 곳에서 같은 계정으로 로그인했거나 세션이 끝나면 로그인 화면으로
                if (e.Code == "SESSION_REPLACED" || e.Code == "SESSION_EXPIRED" || e.Code == "UNAUTHORIZED")
                {
                    StopNetwork();
                    _page = Page.Login;
                }
            }
            catch (Exception e)
            {
                _status = "오류: " + e.Message;
                Debug.LogException(e);
            }
            finally
            {
                _busy = false;
            }
        }

        private async System.Threading.Tasks.Task Register()
        {
            _api = new TempApiClient(_serverUrl);
            var result = await _api.Register(_loginId.Trim(), _password);
            // 실제 게임에서는 복구 코드를 꼭 화면에 크게 보여 줘야 한다. (이때 한 번만 받음)
            _status = $"가입 완료. 복구 코드: {result.recoveryCode}  → 이제 로그인하세요";
            Debug.Log($"[TempLobby] 복구 코드: {result.recoveryCode}");
        }

        private async System.Threading.Tasks.Task Login()
        {
            _api = new TempApiClient(_serverUrl);
            var result = await _api.Login(_loginId.Trim(), _password);
            PlayerPrefs.SetString(PrefsServerUrl, _serverUrl);
            PlayerPrefs.SetString(PrefsLoginId, _loginId.Trim());
            _password = "";
            _myNickname = result.account.nickname;

            if (string.IsNullOrEmpty(_myNickname))
            {
                _page = Page.Nickname;
                _status = "로그인 성공. 닉네임을 정해 주세요.";
                return;
            }

            _page = Page.Lobby;
            _status = "로그인 성공";
            await RefreshRooms();
        }

        private async System.Threading.Tasks.Task CheckNickname()
        {
            var result = await _api.CheckNickname(_nickname);
            _status = result.available ? $"'{result.nickname}' 사용 가능" : $"'{result.nickname}' 사용 불가: {result.reason}";
        }

        private async System.Threading.Tasks.Task SetNickname()
        {
            var profile = await _api.SetNickname(_nickname);
            _myNickname = profile.nickname;
            _page = Page.Lobby;
            _status = "닉네임 설정 완료";
            await RefreshRooms();
        }

        private async System.Threading.Tasks.Task RefreshRooms()
        {
            _rooms = await _api.ListRooms();
            if (_rooms.All(r => r.roomId != _selectedRoomId)) _selectedRoomId = 0;
            _status = $"방 {_rooms.Length}개";
        }

        private async System.Threading.Tasks.Task CreateRoom()
        {
            if (!ushort.TryParse(_hostPort, out var port))
            {
                _status = "포트는 1~65535 숫자";
                return;
            }

            // 순서: Mirror 호스트를 먼저 켜고(포트가 열려야 사람들이 들어올 수 있음) → 서버에 방 등록
            _net.LocalNickname = _myNickname;
            _transport.Port = port;
            _net.StartHost();

            try
            {
                var created = await _api.CreateRoom(_roomName, _roomPassword, _hostAddress.Trim(), port);
                _hostingRoomId = created.roomId;
                _heartbeat = StartCoroutine(HeartbeatLoop(created.roomId, created.heartbeatIntervalSeconds));
                _page = Page.InRoom;
                _status = $"방 {created.roomId} 생성. 다른 사람이 목록에서 볼 수 있습니다.";
            }
            catch
            {
                // 방 등록에 실패하면 켜 둔 호스트도 끈다.
                _net.StopHost();
                throw;
            }
        }

        private async System.Threading.Tasks.Task JoinRoom()
        {
            var target = await _api.JoinRoom(_selectedRoomId, _joinPassword);
            _net.LocalNickname = _myNickname;
            _net.networkAddress = target.address;
            _transport.Port = (ushort)target.port;
            _net.StartClient();
            _page = Page.InRoom;
            _status = $"{target.address}:{target.port} 에 접속 중...";
        }

        // 방장: 서버에 "아직 살아 있음 + 지금 인원"을 주기적으로 알린다. 끊기면 30초 뒤 목록에서 빠진다.
        private IEnumerator HeartbeatLoop(long roomId, int intervalSeconds)
        {
            var wait = new WaitForSecondsRealtime(Mathf.Max(1, intervalSeconds));
            while (_hostingRoomId == roomId)
            {
                yield return wait;
                if (_hostingRoomId != roomId) yield break;
                var players = Mathf.Clamp(_net.ServerPlayerCount, 1, _net.maxConnections);
                var task = _api.Heartbeat(roomId, players, 0);
                yield return new WaitUntil(() => task.IsCompleted);
                if (task.IsFaulted) Debug.LogWarning("[TempLobby] 하트비트 실패: " + task.Exception?.GetBaseException().Message);
            }
        }

        private void Leave()
        {
            StopNetwork();
            _page = Page.Lobby;
            _status = "방에서 나왔습니다";
            Run(RefreshRooms);
        }

        private void StopNetwork()
        {
            if (_hostingRoomId != 0)
            {
                var roomId = _hostingRoomId;
                _hostingRoomId = 0;
                if (_heartbeat != null) StopCoroutine(_heartbeat);
                _ = _api.CloseRoom(roomId);
            }

            if (NetworkServer.active) _net.StopHost();
            else if (NetworkClient.active) _net.StopClient();
        }

        // 참가자: 방장이 나가거나 접속에 실패하면 로비로 돌아간다.
        private void OnClientDisconnected()
        {
            if (_page != Page.InRoom || NetworkServer.active) return;
            _page = Page.Lobby;
            _status = "연결이 끊겼습니다 (방장이 나갔거나 접속 실패 — 방화벽·IP 확인)";
        }

        // ----------------------------------------------------------------- 설정

        // 서버 주소: Assets 밖 설정 파일 → 지난번 입력값 → localhost 순서.
        // 공개 저장소라 EC2 IP를 코드에 적지 않는다. (Config/*.secret.json은 git 제외)
        private static string ReadServerUrl()
        {
            var file = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Config", "client.secret.json");
            if (File.Exists(file))
            {
                var config = JsonUtility.FromJson<ClientConfig>(File.ReadAllText(file));
                if (!string.IsNullOrEmpty(config?.apiBaseUrl)) return config.apiBaseUrl;
            }

            return PlayerPrefs.GetString(PrefsServerUrl, "http://localhost:5000");
        }

        [Serializable]
        private class ClientConfig { public string apiBaseUrl; }

        // 내 사내 IP(192.168.x.x 등)를 찾는다. 여러 개면 첫 번째. 틀리면 입력칸에서 고친다.
        private static string FindLanAddress()
        {
            try
            {
                var address = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                    .Select(a => a.Address)
                    .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && IsPrivate(a.GetAddressBytes()));
                return address?.ToString() ?? "127.0.0.1";
            }
            catch
            {
                return "127.0.0.1";
            }
        }

        private static bool IsPrivate(byte[] b) =>
            b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
    }
}
