using kcp2k;
using Mirror;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 로컬(같은 공유기) 멀티용 NetworkManager. 로비 씬(오프라인 씬)에 하나 두면 섬 씬으로 넘어가도 남아 있다(DontDestroyOnLoad).
    ///
    /// - 방 만들기: <see cref="HostRoom"/> → Mirror Host 시작 → 섬 씬(온라인 씬)으로 넘어가 섬 생성
    /// - 참가: <see cref="JoinRoom"/> → 방장 PC에 접속 → 인증(시드 받음) → 섬 씬으로 넘어가 같은 섬 생성
    /// - 나가기: <see cref="Leave"/> → 로비 씬으로 돌아감. 방장이 나가면 모두 로비로 돌아간다(호스트 구조라 피할 수 없음).
    ///
    /// 지은 님 아웃게임(Features/Outgame, 로그인·로비 API)과는 따로 돈다. 그쪽은 고치지 않았다.
    /// 로비 씬이 다시 열리면 씬에 있는 새 NetworkManager는 Mirror가 지우고 남아 있던 것을 쓰므로,
    /// 화면 코드는 씬 참조 대신 <see cref="Instance"/>로 찾는다.
    /// </summary>
    [RequireComponent(typeof(LocalAuthenticator), typeof(LocalRoomDiscovery))]
    // KcpTransport.Awake보다 먼저 돌아야 아래 끊김 시간이 적용된다(전송기는 Awake에서 설정을 굳힌다).
    [DefaultExecutionOrder(-1000)]
    public sealed class LocalNetworkManager : NetworkManager
    {
        // 섬 씬을 열면 섬 생성(약 6초) 동안 게임이 멈춰 접속 신호를 못 보낸다. 기본 10초면 느린 PC에서 그 사이 끊긴다.
        // 그래서 섬 접속은 30초 동안 아무 신호가 없을 때만 끊는다(진짜 끊김은 그만큼 늦게 알아챈다).
        private const int ConnectionTimeoutMs = 30000;

        // 참가자: 섬에 들어간 뒤 방장 소식이 이만큼(초) 없으면 끊긴 것으로 본다. 방장은 섬 시계를 1초마다 보내므로 정상이면 늘 1초 안팎이다.
        private const float HostSilenceSeconds = 15f;
        // 내 PC가 잠깐 멈춘 프레임을 방장이 조용한 시간으로 세지 않게 한 프레임에 더하는 최대치(초).
        private const float SilenceStep = .25f;

        private float _hostSilence, _lastHeardAt;

        public static LocalNetworkManager Instance => singleton as LocalNetworkManager;

        public LocalRoomDiscovery Discovery { get; private set; }

        /// <summary>참가 접속을 시도 중(인증 전). 로비 화면이 "접속 중" 표시와 실패 확인에 쓴다.</summary>
        public bool Joining { get; private set; }

        // 내가 직접 나간 경우. 끊김 안내("방장이 방을 닫았어요")를 띄우지 않으려고 둔다.
        private bool _leaving;

        public override void Awake()
        {
            if (GetComponent<KcpTransport>() is KcpTransport kcp && kcp.Timeout < ConnectionTimeoutMs) kcp.Timeout = ConnectionTimeoutMs;
            base.Awake();
            Discovery = GetComponent<LocalRoomDiscovery>();
            if (authenticator == null) authenticator = GetComponent<LocalAuthenticator>();
            maxConnections = LocalSession.MaxPlayers;
        }

        /// <summary>
        /// 방 만들기. seed가 0이면 섬 씬이 열릴 때 검증된 시드 목록에서 고른다(<see cref="LocalIslandBootstrap"/>).
        /// 실패하면(같은 PC에서 이미 방을 열어 포트가 겹침 등) false.
        /// </summary>
        public bool HostRoom(string roomName, ulong seed)
        {
            if (NetworkServer.active || NetworkClient.active) return false;
            _leaving = false;
            LocalSession.ResetGame();
            LocalSession.Seed = seed;
            LocalSession.RoomName = roomName;
            Discovery.StopSearching();
            SetPort(LocalSession.GamePort);
            try
            {
                StartHost();
            }
            catch (System.Exception e)
            {
                // 포트가 이미 쓰이면 KCP가 예외를 던진다. 아래에서 반쯤 켜진 상태를 끈다(안 끄면 다음 시도가 "already started"로 막힘).
                Debug.LogWarning("[LocalMulti] 방을 열지 못했습니다: " + e.Message);
            }

            if (!NetworkServer.active)
            {
                StopHost();
                LocalSession.LastMessage = "방을 열지 못했어요. 이 PC에서 이미 방을 열었는지 확인해 주세요.";
                return false;
            }
            Discovery.StartAdvertising();
            return true;
        }

        /// <summary>방 참가. 실패하면 로비에 남고 <see cref="LocalSession.LastMessage"/>에 이유가 남는다.</summary>
        public void JoinRoom(string address, ushort port)
        {
            if (NetworkServer.active || NetworkClient.active) return;
            _leaving = false;
            LocalSession.ResetGame();
            Discovery.StopSearching();
            networkAddress = address;
            SetPort(port == 0 ? LocalSession.GamePort : port);
            Joining = true;
            StartClient();
        }

        /// <summary>방에서 나와 로비로. 방장이면 방이 닫힌다.</summary>
        public void Leave()
        {
            _leaving = true;
            // 방장이 나가면 섬이 닫히므로 닫기 전에 저장한다(월드로 연 방만, 아니면 저장기가 없음).
            if (NetworkServer.active) ProjectCE.Core.WorldSaveRunner.Current?.SaveOnLeave();
            if (NetworkServer.active && NetworkClient.isConnected) StopHost();
            else if (NetworkClient.active) StopClient();
            else if (NetworkServer.active) StopServer();
        }

        public override void Update()
        {
            base.Update();
            WatchHostSilence();
        }

        // EOS 연결은 끊김 알림이 안 오면(방장 PC 멈춤, 로그인 만료, 알림 놓침) 이어진 것으로 남아, 방장이 없는데도 혼자 계속 놀 수 있었다(12-18 테스트).
        // 방장 소식이 오래 없으면 직접 끊는다. 그러면 평소 끊겼을 때처럼 LocalSessionWatch가 방장 기다리기 화면을 띄우고,
        // 방장이 살아 있었으면(잠깐 멈춤) 저절로 다시 들어간다.
        private void WatchHostSilence()
        {
            // 섬을 만드는 동안에는 받은 메시지를 쌓아 두기만 하므로 세지 않는다. 준비(Ready)된 뒤부터 센다.
            if (NetworkServer.active || !NetworkClient.isConnected || !NetworkClient.ready || NetworkClient.isLoadingScene
                || NetworkClient.connection == null || ProjectCE.Core.IslandLoadProgress.Building)
            {
                _hostSilence = 0f;
                return;
            }
            float heardAt = NetworkClient.connection.lastMessageTime;
            if (heardAt != _lastHeardAt)
            {
                _lastHeardAt = heardAt;
                _hostSilence = 0f;
                return;
            }
            _hostSilence += Mathf.Min(Time.unscaledDeltaTime, SilenceStep);
            if (_hostSilence < HostSilenceSeconds) return;
            _hostSilence = 0f;
            Debug.LogWarning($"[LocalMulti] 방장 소식이 {HostSilenceSeconds:0}초 동안 없어 연결을 끊습니다(방장을 기다리는 화면으로).");
            LocalSession.LastMessage = "방장과 연결이 끊겼어요.";
            NetworkClient.Disconnect();
        }

        public override void OnClientConnect()
        {
            Joining = false;
            // 방장: 섬 씬이 열린 뒤 여기서 접속 준비(Ready)·내 아바타 요청을 한다. 섬을 만드는 중이면 다 될 때까지 미룬다.
            if (ProjectCE.Core.IslandLoadProgress.Building)
            {
                StartCoroutine(WhenIslandBuilt(ClientConnectNow));
                return;
            }
            ClientConnectNow();
        }

        private void ClientConnectNow() => base.OnClientConnect();

        public override void OnClientSceneChanged()
        {
            // 참가자: 섬 씬이 열리면 여기서 준비(Ready)한다. 섬을 여러 프레임에 나눠 만드는 동안(12-18) 준비하면 방장이 보내는
            // 섬 상태(스냅샷)를 받을 곳이 아직 없다. 다 될 때까지 준비를 미루고 받은 메시지도 쌓아 둔다(예전에 섬을 만드느라 멈춰 있던 때와 같게).
            if (ProjectCE.Core.IslandLoadProgress.Building)
            {
                NetworkClient.isLoadingScene = true;
                StartCoroutine(WhenIslandBuilt(ClientSceneChangedNow));
                return;
            }
            base.OnClientSceneChanged();
        }

        private void ClientSceneChangedNow()
        {
            NetworkClient.isLoadingScene = false;
            base.OnClientSceneChanged();
        }

        private System.Collections.IEnumerator WhenIslandBuilt(System.Action then)
        {
            while (ProjectCE.Core.IslandLoadProgress.Building) yield return null;
            // 기다리는 동안 끊겼으면(방 나가기 등) 하지 않는다. 쌓아 두던 메시지 처리는 다시 켠다.
            if (!NetworkClient.isConnected)
            {
                NetworkClient.isLoadingScene = false;
                yield break;
            }
            then();
        }

        public override void OnClientDisconnect()
        {
            base.OnClientDisconnect();
            // 방장이 아닌데 끊겼다 = 접속 실패이거나 방장이 방을 닫음. (거절이면 인증이 이미 이유를 적어 둠)
            if (!_leaving && !NetworkServer.active && string.IsNullOrEmpty(LocalSession.LastMessage))
                LocalSession.LastMessage = Joining ? "방에 접속하지 못했어요. 방이 닫혔거나 방화벽이 막고 있을 수 있어요." : "방장이 방을 닫았어요.";
            Joining = false;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            LocalWorldSync.RegisterServerHandlers();
            LocalBuildSync.RegisterServerHandlers();
            LocalWildlifeSync.RegisterServerHandlers();
            LocalStorageSync.RegisterServerHandlers();
            LocalStationSync.RegisterServerHandlers();
            LocalDishSync.RegisterServerHandlers();
            LocalBedSync.RegisterServerHandlers();
            LocalTorchSync.RegisterServerHandlers();
            LocalFarmSync.RegisterServerHandlers();
            LocalCampSync.RegisterServerHandlers();
            LocalEscapeSync.RegisterServerHandlers();
            LocalGimmickSync.RegisterServerHandlers();
            PerfRecorder.RegisterServerHandlers();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            // 섬 씬이 열리기 전에 처리기를 먼저 등록한다(모르는 메시지를 받으면 Mirror가 접속을 끊음).
            LocalWorldSync.RegisterClientHandlers();
            LocalBuildSync.RegisterClientHandlers();
            LocalWildlifeSync.RegisterClientHandlers();
            LocalStorageSync.RegisterClientHandlers();
            LocalStationSync.RegisterClientHandlers();
            LocalDishSync.RegisterClientHandlers();
            LocalBedSync.RegisterClientHandlers();
            LocalTorchSync.RegisterClientHandlers();
            LocalFarmSync.RegisterClientHandlers();
            LocalCampSync.RegisterClientHandlers();
            LocalEscapeSync.RegisterClientHandlers();
            LocalGimmickSync.RegisterClientHandlers();
            LocalMapSync.RegisterClientHandlers();
            PerfRecorder.RegisterClientHandlers();
        }

        public override void OnServerReady(NetworkConnectionToClient conn)
        {
            base.OnServerReady(conn);
            // 늦게(또는 방금) 들어온 참가자에게 지금 섬 상태를 보낸다. 방장 자신은 이미 같은 섬에 있다.
            if (conn is LocalConnectionToClient) return;
            // 방장 섬이 아직 만드는 중이면(12-18, 여러 프레임에 나눠 만듦) 보낼 섬 상태가 없다. 다 된 뒤에 보낸다.
            if (ProjectCE.Core.IslandLoadProgress.Building)
            {
                StartCoroutine(SnapshotWhenIslandBuilt(conn));
                return;
            }
            SendSnapshots(conn);
        }

        private System.Collections.IEnumerator SnapshotWhenIslandBuilt(NetworkConnectionToClient conn)
        {
            while (ProjectCE.Core.IslandLoadProgress.Building) yield return null;
            if (conn != null && conn.isReady && NetworkServer.connections.ContainsKey(conn.connectionId)) SendSnapshots(conn);
        }

        private static void SendSnapshots(NetworkConnectionToClient conn)
        {
            LocalWorldSync.Instance?.SendSnapshot(conn);
            LocalBuildSync.Instance?.SendSnapshot(conn);
            // 모닥불을 먼저 알린 뒤 증류기·칸 내용(12-11).
            LocalStationSync.Instance?.SendSnapshot(conn);
            LocalDishSync.Instance?.SendSnapshot(conn);
            LocalBedSync.Instance?.SendSnapshot(conn);
            LocalTorchSync.Instance?.SendSnapshot(conn);
            LocalWildlifeSync.Instance?.SendSnapshot(conn);
            // 가축 표시는 동물이 먼저 있어야 붙는다(12-29).
            LocalFarmSync.Instance?.SendSnapshot(conn);
            LocalEscapeSync.Instance?.SendSnapshot(conn);
            LocalGimmickSync.Instance?.SendSnapshot(conn);
            PerfRecorder.SendSnapshot(conn);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            Discovery.StopDiscovery();
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            Joining = false;
            LocalSession.ResetGame();
        }

        private void SetPort(ushort port)
        {
            if (transport is PortTransport portTransport) portTransport.Port = port;
        }
    }
}
