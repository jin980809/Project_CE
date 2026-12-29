using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using kcp2k;
using Mirror;
using ProjectCE.Core;
using UnityEngine;
using Msg = ProjectCE.Features.Outgame.WaitingRoomMessages;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// Mirror로 방을 켜고 접속하고, 대기실 상태를 주고받는 구현.
    /// 씬에 NetworkManager가 있으면 그것을 쓰고, 없으면 KCP Transport와 함께 실행 중에 만든다.
    /// (.unity를 텍스트로 고치지 않으려고, 그리고 인게임 NetworkManager가 정해지기 전에도 돌아가게 하려고)
    ///
    /// NetworkManager를 상속하지 않고 폴링(Tick)으로 접속·끊김을 확인한다. 인게임이 자기 NetworkManager를 쓰게 돼도 그대로 붙게 하려고.
    /// </summary>
    public sealed class MirrorSessionNetwork : ISessionNetwork
    {
        private const int MaxConnections = RoomLimits.MaxPlayers;

        private NetworkManager _manager;
        private bool _created; // _manager를 여기서 만들었는지 (Release 때 없앨지)
        private string _nickname = "";
        private string _ticket = "";
        private CharacterLook _look;
        private bool _clientExpected;
        private bool _helloSent;
        // 내가 켠 대기실 연결이 살아 있는지. 섬 접속(다른 NetworkManager)도 같은 Mirror 정적 상태(NetworkClient)를 쓰므로,
        // 이게 false면 그 연결은 내 것이 아니다. 예전에는 섬에서 아웃게임으로 돌아오는 순간 남은 섬 연결에 대기실 Hello를 보내
        // 섬 서버가 "모르는 메시지"로 방장 자신을 끊었다(12-18 로그 "Unknown message id").
        private bool _started;

        // 방장 PC에서만 쓰는 대기실 명단: 연결 번호 → (닉네임, 준비, 옷)
        private readonly Dictionary<int, (string Nickname, bool Ready, CharacterLook Look)> _serverMembers = new Dictionary<int, (string, bool, CharacterLook)>();
        private bool _serverStarted;

        // 선착장 자리. 방장 PC도 자기 것까지 이 길로 받는다.
        private readonly Dictionary<int, Msg.Pose> _poses = new Dictionary<int, Msg.Pose>();
        // 방장: 사람마다 마지막으로 전달한 시각. 너무 자주 보내는 사람 때문에 모두가 느려지지 않게 한다.
        private readonly Dictionary<int, float> _poseRelayedAt = new Dictionary<int, float>();
        private const float PoseRelayGap = .04f;
        // 선착장 지형(한 변 400m) 밖의 값은 잘못된 것으로 본다.
        private const float PoseLimit = 500f;
        private uint _poseOrder;

        // 방장: 선착장에서 모두가 함께 쓰는 것(사다리·단체 목표·기념품점 돈).
        private DockTeam _serverTeam = new DockTeam();

        private IReadOnlyList<RoomMember> _members = Array.Empty<RoomMember>();

        public bool IsHosting => NetworkServer.active;
        public int PlayerCount => NetworkServer.active ? Mathf.Clamp(NetworkServer.connections.Count, 1, MaxConnections) : 0;
        public string LocalAddress { get; private set; } = FindLanAddress();
        public IReadOnlyList<RoomMember> Members => _members;
        public int MyId { get; private set; } = -1;
        public bool GameStarted { get; private set; }
        public DockTeamView Team { get; private set; } = DockTeamView.Unknown;
        public event Action RoomStateChanged;
        public event Action Disconnected;
        public event Action<int, string> GuestArrived;
        public event Action<WaitingMap> MapReceived;

        public bool StartHost(ushort port, string nickname, CharacterLook look)
        {
            ResetState(nickname);
            _look = look;
            // 같은 공유기용 IP. 인터넷 주소(EOS)는 따로 올린다(OnlineSession.LocalAddress).
            // 게임을 켠 뒤 Wi-Fi를 바꿨을 수도 있으니 방을 열 때마다 다시 찾는다.
            LocalAddress = FindLanAddress();
            var manager = Manager();
            // 방장은 LAN과 인터넷을 같이 듣는다.
            OnlineSession.Prepare(manager);
            SetPort(manager, port);
            try
            {
                manager.StartHost();
            }
            catch (Exception e)
            {
                // 포트가 이미 쓰이면 KCP가 SocketException을 던진다. 반쯤 켜진 상태를 끄지 않으면
                // 다음 시도가 "Server already started"로 막혀 게임을 껐다 켜야 했다.
                Debug.LogWarning($"[Outgame] 호스트를 켜지 못했습니다: {e.Message}");
            }

            // 포트가 이미 쓰이는 등으로 실패하면 서버가 꺼진 채로 있다.
            if (!NetworkServer.active)
            {
                StopQuietly(manager);
                return false;
            }

            _started = true;

            NetworkServer.ReplaceHandler<Msg.Hello>(OnServerHello);
            NetworkServer.ReplaceHandler<Msg.SetReady>(OnServerSetReady);
            NetworkServer.ReplaceHandler<Msg.SetLook>(OnServerSetLook);
            NetworkServer.ReplaceHandler<Msg.Pose>(OnServerPose);
            NetworkServer.ReplaceHandler<Msg.TeamAsk>(OnServerTeamAsk);
            NetworkClient.ReplaceHandler<Msg.TeamState>(OnClientTeam);
            NetworkClient.ReplaceHandler<Msg.RoomState>(OnClientRoomState);
            NetworkClient.ReplaceHandler<Msg.PoseOf>(OnClientPose);
            return true;
        }

        public void StartClient(string address, ushort port, string nickname, string ticket, CharacterLook look)
        {
            ResetState(nickname);
            _look = look;
            _ticket = ticket ?? "";
            var manager = Manager();
            // 주소가 "eos:..."면 인터넷(EOS), IP면 LAN(KCP)으로 접속한다.
            OnlineSession.Prepare(manager);
            manager.networkAddress = address;
            SetPort(manager, port);
            try
            {
                manager.StartClient();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Outgame] 접속을 시작하지 못했습니다: {e.Message}");
                StopQuietly(manager);
            }

            NetworkClient.ReplaceHandler<Msg.RoomState>(OnClientRoomState);
            NetworkClient.ReplaceHandler<Msg.MyMap>(OnClientMap);
            NetworkClient.ReplaceHandler<Msg.TeamState>(OnClientTeam);
            NetworkClient.ReplaceHandler<Msg.PoseOf>(OnClientPose);
            _started = true;
            _clientExpected = true;
        }

        public void SetReady(bool ready)
        {
            if (NetworkClient.isConnected)
            {
                NetworkClient.Send(new Msg.SetReady { Ready = ready });
            }
        }

        public void SetLook(CharacterLook look)
        {
            _look = look;
            // 인사(Hello) 전이면 그때 같이 간다.
            if (NetworkClient.isConnected && _helloSent)
            {
                NetworkClient.Send(new Msg.SetLook { Look = look.Pack() });
            }
        }

        public void SendPose(DockPose pose, float prep)
        {
            // 대기실 연결일 때만. 섬 접속에 보내면 모르는 메시지라 섬이 끊는다(_started 설명 참고).
            if (!_started || !_helloSent || !NetworkClient.isConnected)
            {
                return;
            }

            NetworkClient.Send(new Msg.Pose
            {
                Order = ++_poseOrder, Position = pose.Position, Yaw = pose.Yaw, Motion = pose.Motion, Flags = pose.Flags,
                // 99.9%가 100으로 보이지 않게 내린다.
                Prep = (byte)Mathf.FloorToInt(Mathf.Clamp01(prep) * 100f),
            }, Channels.Unreliable);
        }

        public void AskTeam(DockAsk what, int number, LadderAnchor at)
        {
            // SendPose와 같은 까닭으로 대기실 연결일 때만 보낸다.
            if (!_started || !_helloSent || !NetworkClient.isConnected)
            {
                return;
            }

            NetworkClient.Send(new Msg.TeamAsk
            {
                What = (byte)what, Number = number, Foot = at.Foot, Top = at.Top, Landing = at.Landing, Front = at.Front,
            });
        }

        public bool TryGetPose(int id, out DockPose pose, out float prep)
        {
            var found = _poses.TryGetValue(id, out var p);
            pose = new DockPose(p.Position, p.Yaw, p.Motion, p.Flags);
            prep = p.Prep / 100f;
            return found;
        }

        public void StartGame()
        {
            if (!NetworkServer.active)
            {
                return;
            }

            _serverStarted = true;
            BroadcastRoomState();
        }

        public void Stop()
        {
            _clientExpected = false;
            // 내가 켠 것만 끈다. 섬 접속이 켜져 있을 때 끄면 섬이 닫힌다.
            var mine = _started && _manager != null;
            _started = false;
            if (mine)
            {
                if (NetworkServer.active)
                {
                    _manager.StopHost();
                }
                else if (NetworkClient.active)
                {
                    _manager.StopClient();
                }
            }

            ResetState(_nickname);
        }

        public void Release()
        {
            Stop();
            // 씬에 원래 있던 NetworkManager는 그 씬의 것이라 두고, 내가 만든 것만 없앤다.
            if (_manager != null && _created)
            {
                UnityEngine.Object.Destroy(_manager.gameObject);
            }

            _manager = null;
            _created = false;
        }

        public void Tick()
        {
            // 내가 켠 대기실 연결이 아니면(섬 접속 등) 아무것도 하지 않는다.
            if (!_started)
            {
                return;
            }

            // 접속되면 내 닉네임을 한 번 보낸다. (방장 자신의 로컬 클라이언트도 같은 길로 명단에 들어간다)
            if (NetworkClient.isConnected && !_helloSent)
            {
                _helloSent = true;
                NetworkClient.Send(new Msg.Hello { Nickname = _nickname, Ticket = _ticket, Look = _look.Pack() });
            }

            // 방장: 나간 사람을 명단에서 뺀다.
            if (NetworkServer.active && _serverMembers.Keys.Any(id => !NetworkServer.connections.ContainsKey(id)))
            {
                var refunded = false;
                foreach (var id in _serverMembers.Keys.Where(id => !NetworkServer.connections.ContainsKey(id)).ToList())
                {
                    _serverMembers.Remove(id);
                    // 출발하면서 나가는 사람은 산 것을 들고 섬으로 간다.
                    refunded |= !_serverStarted && _serverTeam.Leave(id);
                }

                BroadcastRoomState();
                if (refunded)
                {
                    BroadcastTeam();
                }
            }

            // 참가자인데 클라이언트가 꺼졌다 = 접속 실패 또는 방장 쪽 종료. (직접 Stop하면 _clientExpected가 먼저 false가 된다)
            if (_clientExpected && !NetworkClient.active)
            {
                _clientExpected = false;
                ResetState(_nickname);
                Disconnected?.Invoke();
            }
        }

        // ---- 방장 쪽 ----

        private void OnServerHello(NetworkConnectionToClient conn, Msg.Hello msg)
        {
            var name = string.IsNullOrWhiteSpace(msg.Nickname) ? $"손님{conn.connectionId}" : msg.Nickname.Trim();
            if (name.Length > 16)
            {
                name = name.Substring(0, 16);
            }

            var arrived = !_serverMembers.ContainsKey(conn.connectionId);
            _serverMembers[conn.connectionId] = (name, false, CharacterLook.Unpack(msg.Look));
            BroadcastRoomState();
            SendTeam(conn);

            // 한 접속에 한 번만. Hello를 여러 번 보내 방장이 서버에 계속 묻게 만들지 못하게 한다.
            if (arrived && !(conn is LocalConnectionToClient))
            {
                GuestArrived?.Invoke(conn.connectionId, msg.Ticket);
            }
        }

        public void SendMap(int connectionId, WaitingMap map)
        {
            if (NetworkServer.active && NetworkServer.connections.TryGetValue(connectionId, out var conn))
            {
                conn.Send(new Msg.MyMap
                {
                    State = (byte)map.State, Seed = map.Seed, GenVersion = map.GenVersion, Revealed = map.Revealed,
                });
            }
        }

        private void OnServerSetReady(NetworkConnectionToClient conn, Msg.SetReady msg)
        {
            if (_serverMembers.TryGetValue(conn.connectionId, out var member))
            {
                _serverMembers[conn.connectionId] = (member.Nickname, msg.Ready, member.Look);
                BroadcastRoomState();
            }
        }

        private void OnServerSetLook(NetworkConnectionToClient conn, Msg.SetLook msg)
        {
            var look = CharacterLook.Unpack(msg.Look);
            if (_serverMembers.TryGetValue(conn.connectionId, out var member) && !member.Look.Equals(look))
            {
                _serverMembers[conn.connectionId] = (member.Nickname, member.Ready, look);
                BroadcastRoomState();
            }
        }

        private void OnServerPose(NetworkConnectionToClient conn, Msg.Pose msg)
        {
            var id = conn.connectionId;
            // 다른 PC가 보낸 값이라 숫자가 아니거나 터무니없으면 버린다(NaN은 비교가 늘 거짓이라 함께 걸린다).
            var fine = Mathf.Abs(msg.Position.x) < PoseLimit && Mathf.Abs(msg.Position.y) < PoseLimit &&
                       Mathf.Abs(msg.Position.z) < PoseLimit && Mathf.Abs(msg.Yaw) < 100000f;
            var now = Time.unscaledTime;
            if (!fine || !_serverMembers.ContainsKey(id) || (_poseRelayedAt.TryGetValue(id, out var last) && now - last < PoseRelayGap))
            {
                return;
            }

            _poseRelayedAt[id] = now;
            NetworkServer.SendToAll(new Msg.PoseOf { Id = id, Pose = msg }, Channels.Unreliable);
        }

        private void OnServerTeamAsk(NetworkConnectionToClient conn, Msg.TeamAsk msg)
        {
            // 출발한 뒤에 산 것은 받을 틈이 없어 돈만 사라진다. 그때부터는 바꾸지 않는다.
            if (_serverStarted || !_serverMembers.ContainsKey(conn.connectionId))
            {
                return;
            }

            var at = new LadderAnchor { Foot = msg.Foot, Top = msg.Top, Landing = msg.Landing, Front = msg.Front };
            if (_serverTeam.Ask(conn.connectionId, (DockAsk)msg.What, msg.Number, at))
            {
                BroadcastTeam();
            }
        }

        private void BroadcastTeam()
        {
            foreach (var conn in NetworkServer.connections.Values.ToList())
            {
                if (_serverMembers.ContainsKey(conn.connectionId))
                {
                    SendTeam(conn);
                }
            }
        }

        private void SendTeam(NetworkConnectionToClient conn)
        {
            var view = _serverTeam.For(conn.connectionId);
            conn.Send(new Msg.TeamState
            {
                LadderIds = view.Ladders.Select(l => l.Id).ToArray(),
                LadderPoints = view.Ladders.SelectMany(l => new[] { l.At.Foot, l.At.Top, l.At.Landing, l.At.Front }).ToArray(),
                Made = view.Made, Top = view.Top, Money = view.Money,
                Bought = view.Bought.Select(item => (int)item).ToArray(), Returned = view.Returned,
            });
        }

        private void BroadcastRoomState()
        {
            // 방장(로컬 연결 = 0번)을 맨 앞에 둔다.
            var ordered = _serverMembers.OrderBy(p => p.Key).ToList();
            var state = new Msg.RoomState
            {
                Ids = ordered.Select(p => p.Key).ToArray(),
                Nicknames = ordered.Select(p => p.Value.Nickname).ToArray(),
                Ready = ordered.Select(p => p.Value.Ready).ToArray(),
                IsHost = ordered.Select(p => p.Key == 0).ToArray(),
                Looks = ordered.Select(p => p.Value.Look.Pack()).ToArray(),
                Started = _serverStarted,
            };
            // 받는 사람마다 자기 번호가 달라서 한 명씩 보낸다. 보내다 끊기면 목록이 바뀌므로 복사해서 돈다.
            foreach (var conn in NetworkServer.connections.Values.ToList())
            {
                state.You = conn.connectionId;
                conn.Send(state);
            }
        }

        // ---- 모두 (방장 포함) ----

        private void OnClientRoomState(Msg.RoomState msg)
        {
            var count = msg.Nicknames?.Length ?? 0;
            var members = new List<RoomMember>(count);
            for (var i = 0; i < count; i++)
            {
                members.Add(new RoomMember(msg.Ids?[i] ?? i, msg.Nicknames[i], msg.Ready?[i] ?? false, msg.IsHost?[i] ?? false, CharacterLook.Unpack(msg.Looks?[i])));
            }

            _members = members;
            MyId = msg.You;
            // 나간 사람의 자리는 지운다.
            foreach (var id in _poses.Keys.Where(id => members.All(m => m.Id != id)).ToList())
            {
                _poses.Remove(id);
            }

            GameStarted = msg.Started;
            RoomStateChanged?.Invoke();
        }

        private void OnClientPose(Msg.PoseOf msg)
        {
            if (!_poses.TryGetValue(msg.Id, out var known) || msg.Pose.Order > known.Order)
            {
                _poses[msg.Id] = msg.Pose;
            }
        }

        private void OnClientTeam(Msg.TeamState msg)
        {
            var points = msg.LadderPoints ?? Array.Empty<Vector3>();
            var ladders = new DockTeamLadder[Mathf.Min(msg.LadderIds?.Length ?? 0, points.Length / 4)];
            for (var i = 0; i < ladders.Length; i++)
            {
                ladders[i] = new DockTeamLadder(msg.LadderIds[i], new LadderAnchor
                {
                    Foot = points[i * 4], Top = points[i * 4 + 1], Landing = points[i * 4 + 2], Front = points[i * 4 + 3],
                });
            }

            var bought = (msg.Bought ?? Array.Empty<int>()).Select(item => (ResourceType)item).ToArray();
            Team = new DockTeamView(true, ladders, msg.Made, msg.Top, msg.Money, bought, msg.Returned);
        }

        private void OnClientMap(Msg.MyMap msg) =>
            MapReceived?.Invoke(new WaitingMap((WaitingMap.Kind)msg.State, msg.Seed, msg.GenVersion, msg.Revealed));

        private void ResetState(string nickname)
        {
            _nickname = nickname ?? "";
            _ticket = "";
            _helloSent = false;
            _serverMembers.Clear();
            _poses.Clear();
            _poseRelayedAt.Clear();
            _poseOrder = 0;
            _serverTeam = new DockTeam();
            Team = DockTeamView.Unknown;
            MyId = -1;
            _serverStarted = false;
            _members = Array.Empty<RoomMember>();
            GameStarted = false;
        }

        private NetworkManager Manager()
        {
            if (_manager != null)
            {
                return _manager;
            }

            _manager = NetworkManager.singleton;
            if (_manager != null)
            {
                return _manager;
            }

            // 비활성으로 만들고 설정을 다 넣은 뒤 켜야 NetworkManager.Awake가 Transport를 제대로 찾는다.
            var go = new GameObject("OutgameNetworkManager");
            go.SetActive(false);
            var transport = go.AddComponent<KcpTransport>();
            _manager = go.AddComponent<NetworkManager>();
            _manager.transport = transport;
            _manager.autoCreatePlayer = false; // 플레이어 프리팹은 인게임이 정해지면 붙인다
            _manager.maxConnections = MaxConnections;
            go.SetActive(true);
            _created = true;
            return _manager;
        }

        // 실패한 시작을 정리한다. 반쯤 켜진 서버·클라이언트가 남지 않게 둘 다 끈다.
        private static void StopQuietly(NetworkManager manager)
        {
            try
            {
                if (NetworkServer.active || NetworkClient.active)
                {
                    manager.StopHost();
                }

                if (NetworkClient.active)
                {
                    manager.StopClient();
                }

                if (NetworkServer.active)
                {
                    manager.StopServer();
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Outgame] 연결 정리 중 오류(무시): {e.Message}");
            }
        }

        private static void SetPort(NetworkManager manager, ushort port)
        {
            if (manager.transport is PortTransport portTransport)
            {
                portTransport.Port = port;
            }
            else
            {
                Debug.LogWarning($"[Outgame] {manager.transport?.GetType().Name}는 포트를 바꿀 수 없어 기본 포트를 씁니다.");
            }
        }

        // 같은 공유기 안에서 접속할 수 있는 이 PC의 사설 IPv4 주소. 못 찾으면 127.0.0.1 (같은 PC에서만 접속 가능)
        // 공유기 밖(인터넷)에서 접속하려면 포트 포워딩이나 릴레이가 필요하다. (릴레이는 보류 중)
        //
        // 첫 번째 사설 IP를 고르면 WSL·Docker·Hyper-V·VirtualBox·VMware 같은 가상 어댑터(172.x, 192.168.56.x 등)가
        // 먼저 잡혀서, 방은 목록에 뜨는데 아무도 접속하지 못할 수 있다. 그래서 점수를 매겨 고른다.
        //   1순위: 기본 게이트웨이가 있는 실제 어댑터 (공유기에 붙은 Wi-Fi·유선)
        //   2순위: 게이트웨이는 없지만 가상 어댑터가 아닌 것
        //   3순위: 그 밖의 사설 IP
        private static string FindLanAddress()
        {
            try
            {
                var candidates = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .SelectMany(n =>
                    {
                        var props = n.GetIPProperties();
                        var hasGateway = props.GatewayAddresses.Any(g =>
                            g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(System.Net.IPAddress.Any));
                        var isVirtual = LooksVirtual(n);
                        return props.UnicastAddresses
                            .Select(a => a.Address)
                            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && IsPrivate(a.GetAddressBytes()))
                            .Select(a => (Address: a.ToString(), Name: n.Name, Score: (hasGateway && !isVirtual ? 2 : 0) + (isVirtual ? 0 : 1)));
                    })
                    .OrderByDescending(c => c.Score)
                    .ToList();

                if (candidates.Count == 0)
                {
                    Debug.LogWarning("[Outgame] 사설 IPv4 주소를 찾지 못해 127.0.0.1로 방을 엽니다. (같은 PC에서만 접속 가능)");
                    return "127.0.0.1";
                }

                // 고른 주소와 후보를 남겨서, 접속이 안 될 때 어떤 어댑터가 잡혔는지 바로 볼 수 있게 한다.
                Debug.Log($"[Outgame] 방 주소: {candidates[0].Address} ({candidates[0].Name})" +
                    (candidates.Count > 1 ? $"  후보: {string.Join(", ", candidates.Select(c => $"{c.Address}({c.Name})"))}" : ""));
                return candidates[0].Address;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Outgame] 네트워크 어댑터를 읽지 못해 127.0.0.1로 방을 엽니다: {e.Message}");
                return "127.0.0.1";
            }
        }

        private static readonly string[] VirtualAdapterWords =
        {
            "virtual", "vmware", "virtualbox", "hyper-v", "vethernet", "wsl", "docker", "vpn", "tap-", "tailscale", "zerotier", "hamachi", "loopback",
        };

        private static bool LooksVirtual(NetworkInterface n)
        {
            var text = (n.Name + " " + n.Description).ToLowerInvariant();
            return VirtualAdapterWords.Any(text.Contains);
        }

        private static bool IsPrivate(byte[] b) =>
            b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
    }
}
