using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using kcp2k;
using Mirror;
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
        private const int MaxConnections = 4;

        private NetworkManager _manager;
        private string _nickname = "";
        private bool _clientExpected;
        private bool _helloSent;

        // 방장 PC에서만 쓰는 대기실 명단: 연결 번호 → (닉네임, 준비)
        private readonly Dictionary<int, (string Nickname, bool Ready)> _serverMembers = new Dictionary<int, (string, bool)>();
        private bool _serverStarted;

        private IReadOnlyList<RoomMember> _members = Array.Empty<RoomMember>();

        public bool IsHosting => NetworkServer.active;
        public int PlayerCount => NetworkServer.active ? Mathf.Clamp(NetworkServer.connections.Count, 1, MaxConnections) : 0;
        public string LocalAddress { get; } = FindLanAddress();
        public IReadOnlyList<RoomMember> Members => _members;
        public bool GameStarted { get; private set; }
        public event Action RoomStateChanged;
        public event Action Disconnected;

        public bool StartHost(ushort port, string nickname)
        {
            ResetState(nickname);
            var manager = Manager();
            SetPort(manager, port);
            manager.StartHost();
            // 포트가 이미 쓰이는 등으로 실패하면 Mirror가 에러를 남기고 서버가 꺼진 채로 있다.
            if (!NetworkServer.active)
            {
                manager.StopHost();
                return false;
            }

            NetworkServer.ReplaceHandler<Msg.Hello>(OnServerHello);
            NetworkServer.ReplaceHandler<Msg.SetReady>(OnServerSetReady);
            NetworkClient.ReplaceHandler<Msg.RoomState>(OnClientRoomState);
            return true;
        }

        public void StartClient(string address, ushort port, string nickname)
        {
            ResetState(nickname);
            var manager = Manager();
            manager.networkAddress = address;
            SetPort(manager, port);
            manager.StartClient();
            NetworkClient.ReplaceHandler<Msg.RoomState>(OnClientRoomState);
            _clientExpected = true;
        }

        public void SetReady(bool ready)
        {
            if (NetworkClient.isConnected)
            {
                NetworkClient.Send(new Msg.SetReady { Ready = ready });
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
            if (_manager != null)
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

        public void Tick()
        {
            // 접속되면 내 닉네임을 한 번 보낸다. (방장 자신의 로컬 클라이언트도 같은 길로 명단에 들어간다)
            if (NetworkClient.isConnected && !_helloSent)
            {
                _helloSent = true;
                NetworkClient.Send(new Msg.Hello { Nickname = _nickname });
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

            _serverMembers[conn.connectionId] = (name, false);
            BroadcastRoomState();
        }

        private void OnServerSetReady(NetworkConnectionToClient conn, Msg.SetReady msg)
        {
            if (_serverMembers.TryGetValue(conn.connectionId, out var member))
            {
                _serverMembers[conn.connectionId] = (member.Nickname, msg.Ready);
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
                members.Add(new RoomMember(msg.Nicknames[i], msg.Ready?[i] ?? false, msg.IsHost?[i] ?? false));
            }

            _members = members;
            GameStarted = msg.Started;
            RoomStateChanged?.Invoke();
        }

        private void ResetState(string nickname)
        {
            _nickname = nickname ?? "";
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
            return _manager;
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
            catch (Exception)
            {
                return "127.0.0.1";
            }
        }

        private static bool IsPrivate(byte[] b) =>
            b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
    }
}
