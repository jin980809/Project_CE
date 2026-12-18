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

        private IReadOnlyList<RoomMember> _members = Array.Empty<RoomMember>();

        public bool IsHosting => NetworkServer.active;
        public int PlayerCount => NetworkServer.active ? Mathf.Clamp(NetworkServer.connections.Count, 1, MaxConnections) : 0;
        public string LocalAddress { get; private set; } = FindLanAddress();
        public IReadOnlyList<RoomMember> Members => _members;
        public bool GameStarted { get; private set; }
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
            NetworkClient.ReplaceHandler<Msg.RoomState>(OnClientRoomState);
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
                foreach (var id in _serverMembers.Keys.Where(id => !NetworkServer.connections.ContainsKey(id)).ToList())
                {
                    _serverMembers.Remove(id);
                }

                BroadcastRoomState();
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

        private void BroadcastRoomState()
        {
            // 방장(로컬 연결 = 0번)을 맨 앞에 둔다.
            var ordered = _serverMembers.OrderBy(p => p.Key).ToList();
            NetworkServer.SendToAll(new Msg.RoomState
            {
                Nicknames = ordered.Select(p => p.Value.Nickname).ToArray(),
                Ready = ordered.Select(p => p.Value.Ready).ToArray(),
                IsHost = ordered.Select(p => p.Key == 0).ToArray(),
                Looks = ordered.Select(p => p.Value.Look.Pack()).ToArray(),
                Started = _serverStarted,
            });
        }

        // ---- 모두 (방장 포함) ----

        private void OnClientRoomState(Msg.RoomState msg)
        {
            var count = msg.Nicknames?.Length ?? 0;
            var members = new List<RoomMember>(count);
            for (var i = 0; i < count; i++)
            {
                members.Add(new RoomMember(msg.Nicknames[i], msg.Ready?[i] ?? false, msg.IsHost?[i] ?? false, CharacterLook.Unpack(msg.Looks?[i])));
            }

            _members = members;
            GameStarted = msg.Started;
            RoomStateChanged?.Invoke();
        }

        private void OnClientMap(Msg.MyMap msg) =>
            MapReceived?.Invoke(new WaitingMap((WaitingMap.Kind)msg.State, msg.Seed, msg.GenVersion, msg.Revealed));

        private void ResetState(string nickname)
        {
            _nickname = nickname ?? "";
            _ticket = "";
            _helloSent = false;
            _serverMembers.Clear();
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
