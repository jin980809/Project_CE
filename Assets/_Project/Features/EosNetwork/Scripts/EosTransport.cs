using System;
using System.Collections.Generic;
using Epic.OnlineServices;
using Epic.OnlineServices.P2P;
using Mirror;
using UnityEngine;

namespace ProjectCE.Features.EosNetwork
{
    /// <summary>
    /// Mirror 연결 층(Transport)을 EOS P2P 위에서 돌린다. 인터넷 너머의 방장에게 포트포워딩 없이 접속한다.
    /// EOS가 먼저 직접 연결(NAT 뚫기)을 시도하고, 안 되면 Epic 릴레이를 거친다(비용 없음).
    ///
    /// - 주소: 방장의 ProductUserId 문자열(<see cref="EosPlatform.LocalAddress"/>). IP·포트가 아니다.
    /// - 채널: Mirror Reliable → EOS ReliableOrdered(0번), Unreliable → UnreliableUnordered(1번).
    /// - EOS 패킷은 1170바이트까지라, 큰 Reliable 메시지는 잘라 보내고 받는 쪽에서 다시 붙인다(맨 앞 1바이트 = 마지막 조각인지).
    ///   ReliableOrdered라 순서가 보장되어 조각 번호가 필요 없다. Unreliable은 한 패킷에 들어가는 것만 보낸다.
    /// - 같은 GameObject의 <see cref="EosPlatform"/>이 없으면 만든다. 로그인 전에는 <see cref="Available"/> = false.
    /// </summary>
    public sealed class EosTransport : Transport
    {
        private const string SocketName = "CastEmber";
        private const byte ReliableChannel = 0;
        private const byte UnreliableChannel = 1;
        private const int PacketSize = P2PInterface.MAX_PACKET_SIZE;
        private const int Payload = PacketSize - 1;
        private const byte MoreFragments = 0;
        private const byte LastFragment = 1;

        [Tooltip("Reliable 메시지 하나의 최대 크기(바이트). 세이브 같은 큰 메시지가 이보다 크면 끊는다.")]
        [SerializeField, Min(PacketSize)] private int _maxReliableBytes = 4 * 1024 * 1024;

        [Tooltip("접속 시도 제한 시간(초). 이 안에 방장과 연결되지 않으면 실패.")]
        [SerializeField, Min(1f)] private float _connectTimeoutSeconds = 15f;

        private readonly byte[] _sendBuffer = new byte[PacketSize];
        private readonly byte[] _receiveBuffer = new byte[PacketSize];
        private SocketId _socket = new SocketId { SocketName = SocketName };

        // 알림 등록 번호(끝낼 때 풀어야 함)
        private ulong _requestNotify, _establishedNotify, _closedNotify;

        // 서버(방장) 쪽: 접속한 사람 ↔ Mirror 연결 번호. 0번은 방장 자신(Mirror가 씀)이라 1부터.
        private bool _serverActive;
        private int _nextConnectionId = 1;
        private readonly Dictionary<string, int> _connectionByUser = new Dictionary<string, int>();
        private readonly Dictionary<int, ProductUserId> _userByConnection = new Dictionary<int, ProductUserId>();

        // 클라이언트(참가자) 쪽
        private ProductUserId _host;
        private bool _clientConnecting;
        private bool _clientConnected;
        private float _connectDeadline;

        // 조각 다시 붙이기(보낸 사람별)
        private readonly Dictionary<string, List<byte>> _partial = new Dictionary<string, List<byte>>();

        private static P2PInterface P2P => EosPlatform.Instance != null ? EosPlatform.Instance.Platform?.GetP2PInterface() : null;
        private static ProductUserId Me => EosPlatform.Instance != null ? EosPlatform.Instance.LocalUserId : null;

        private void Awake()
        {
            EosPlatform.Ensure();
        }

        public override bool Available() => EosPlatform.Instance != null && EosPlatform.Instance.IsLoggedIn;

        public override int GetMaxPacketSize(int channelId = Channels.Reliable) =>
            channelId == Channels.Reliable ? _maxReliableBytes : Payload;

        // Mirror가 작은 메시지를 묶어 보내는 크기. 한 EOS 패킷에 들어가게 해서 평소에는 조각내지 않는다.
        public override int GetBatchThreshold(int channelId = Channels.Reliable) => Payload;

        // ================= 클라이언트(참가자) =================

        public override bool ClientConnected() => _clientConnected;

        public override void ClientConnect(string address)
        {
            if (!Available())
            {
                OnClientError?.Invoke(TransportError.Unexpected, "EOS 로그인 전이라 접속할 수 없습니다.");
                OnClientDisconnected?.Invoke();
                return;
            }

            // 방 목록의 주소는 "eos:" + ID. 시험 화면에서는 ID만 붙여 넣어도 된다.
            var id = address?.Trim() ?? "";
            if (id.StartsWith(ProjectCE.Core.OnlineSession.AddressPrefix, StringComparison.OrdinalIgnoreCase))
            {
                id = id.Substring(ProjectCE.Core.OnlineSession.AddressPrefix.Length);
            }

            _host = ProductUserId.FromString(id);
            if (_host == null || !_host.IsValid())
            {
                OnClientError?.Invoke(TransportError.DnsResolve, $"방장 주소가 올바르지 않습니다: {address}");
                OnClientDisconnected?.Invoke();
                return;
            }

            Subscribe();
            _clientConnecting = true;
            _clientConnected = false;
            _connectDeadline = Time.unscaledTime + _connectTimeoutSeconds;
            // 방장에게 연결을 연다. 받는 쪽이 수락하면 "연결됨" 알림이 온다.
            // 우리 쪽에서도 방장 패킷을 받도록 수락해 둔다.
            var accept = new AcceptConnectionOptions { LocalUserId = Me, RemoteUserId = _host, SocketId = _socket };
            P2P.AcceptConnection(ref accept);
            SendRaw(_host, new ArraySegment<byte>(Array.Empty<byte>()), Channels.Reliable);
        }

        public override void ClientSend(ArraySegment<byte> segment, int channelId = Channels.Reliable)
        {
            if (!_clientConnected)
            {
                return;
            }

            if (SendRaw(_host, segment, channelId))
            {
                OnClientDataSent?.Invoke(segment, channelId);
            }
        }

        public override void ClientDisconnect()
        {
            if (_host == null)
            {
                return;
            }

            CloseWith(_host);
            var wasConnected = _clientConnected || _clientConnecting;
            ResetClient();
            if (!_serverActive)
            {
                Unsubscribe();
            }

            if (wasConnected)
            {
                OnClientDisconnected?.Invoke();
            }
        }

        public override void ClientEarlyUpdate()
        {
            if (_host == null)
            {
                return;
            }

            if (_clientConnecting && Time.unscaledTime > _connectDeadline)
            {
                OnClientError?.Invoke(TransportError.Timeout, "방장과 연결하지 못했습니다(시간 초과).");
                ClientDisconnect();
                return;
            }

            Pump();
        }

        // ================= 서버(방장) =================

        public override bool ServerActive() => _serverActive;

        public override Uri ServerUri()
        {
            var builder = new UriBuilder { Scheme = "eos", Host = EosPlatform.Instance != null ? EosPlatform.Instance.LocalAddress : "" };
            return builder.Uri;
        }

        public override void ServerStart()
        {
            // LAN과 같이 쓸 때(SessionTransport)는 EOS가 아직 안 돼도 LAN 방은 열려야 하므로 에러가 아니라 경고만.
            if (!Available())
            {
                Debug.LogWarning("[EOS] 로그인 전이라 인터넷 연결은 받지 않습니다(같은 공유기 연결만).");
                return;
            }

            Subscribe();
            _serverActive = true;
            Debug.Log($"[EOS] 방을 열었습니다. 참가자가 접속할 주소: {EosPlatform.Instance.LocalAddress}");
        }

        public override void ServerSend(int connectionId, ArraySegment<byte> segment, int channelId = Channels.Reliable)
        {
            if (_userByConnection.TryGetValue(connectionId, out var user) && SendRaw(user, segment, channelId))
            {
                OnServerDataSent?.Invoke(connectionId, segment, channelId);
            }
        }

        public override void ServerDisconnect(int connectionId)
        {
            if (!_userByConnection.TryGetValue(connectionId, out var user))
            {
                return;
            }

            CloseWith(user);
            RemoveConnection(connectionId);
        }

        public override string ServerGetClientAddress(int connectionId) =>
            _userByConnection.TryGetValue(connectionId, out var user) ? user.ToString() : "";

        public override void ServerStop()
        {
            if (!_serverActive)
            {
                return;
            }

            foreach (var connectionId in new List<int>(_userByConnection.Keys))
            {
                ServerDisconnect(connectionId);
            }

            _serverActive = false;
            _nextConnectionId = 1;
            if (_host == null)
            {
                Unsubscribe();
            }
        }

        public override void ServerEarlyUpdate()
        {
            if (_serverActive)
            {
                Pump();
            }
        }

        // 대기실용 NetworkManager처럼 중간에 없어지면 EOS 알림을 풀어 둔다(다음 NetworkManager가 새로 등록).
        private void OnDestroy()
        {
            Shutdown();
        }

        public override void Shutdown()
        {
            ClientDisconnect();
            ServerStop();
            Unsubscribe();
        }

        // ================= EOS 알림 =================

        private void Subscribe()
        {
            var p2p = P2P;
            if (p2p == null || _requestNotify != 0)
            {
                return;
            }

            var request = new AddNotifyPeerConnectionRequestOptions { LocalUserId = Me, SocketId = _socket };
            _requestNotify = p2p.AddNotifyPeerConnectionRequest(ref request, null, OnConnectionRequest);
            var established = new AddNotifyPeerConnectionEstablishedOptions { LocalUserId = Me, SocketId = _socket };
            _establishedNotify = p2p.AddNotifyPeerConnectionEstablished(ref established, null, OnConnectionEstablished);
            var closed = new AddNotifyPeerConnectionClosedOptions { LocalUserId = Me, SocketId = _socket };
            _closedNotify = p2p.AddNotifyPeerConnectionClosed(ref closed, null, OnConnectionClosed);
        }

        private void Unsubscribe()
        {
            var p2p = P2P;
            if (p2p != null)
            {
                if (_requestNotify != 0) p2p.RemoveNotifyPeerConnectionRequest(_requestNotify);
                if (_establishedNotify != 0) p2p.RemoveNotifyPeerConnectionEstablished(_establishedNotify);
                if (_closedNotify != 0) p2p.RemoveNotifyPeerConnectionClosed(_closedNotify);
            }

            _requestNotify = _establishedNotify = _closedNotify = 0;
            _partial.Clear();
        }

        // 누군가 연결을 열려고 한다. 방을 연 동안에만 받는다(방장 외의 사람이 참가자에게 붙는 것은 막음).
        private void OnConnectionRequest(ref OnIncomingConnectionRequestInfo info)
        {
            var fromHost = _host != null && info.RemoteUserId.ToString() == _host.ToString();
            if (!_serverActive && !fromHost)
            {
                return;
            }

            if (_serverActive && _userByConnection.Count >= P2PInterface.MAX_CONNECTIONS)
            {
                return;
            }

            var accept = new AcceptConnectionOptions { LocalUserId = Me, RemoteUserId = info.RemoteUserId, SocketId = _socket };
            P2P.AcceptConnection(ref accept);
        }

        private void OnConnectionEstablished(ref OnPeerConnectionEstablishedInfo info)
        {
            Establish(info.RemoteUserId, info.NetworkType.ToString());
        }

        // 연결이 열렸다. "연결됨" 알림이 패킷보다 늦게 올 수도 있어서, 처음 받은 패킷에서도 부른다(두 번 불려도 한 번만 처리).
        private void Establish(ProductUserId remote, string how)
        {
            var key = remote.ToString();
            if (_host != null && key == _host.ToString())
            {
                if (_clientConnecting)
                {
                    _clientConnecting = false;
                    _clientConnected = true;
                    Debug.Log($"[EOS] 방장과 연결됨 ({how})");
                    OnClientConnected?.Invoke();
                }

                return;
            }

            if (!_serverActive || _connectionByUser.ContainsKey(key))
            {
                return;
            }

            var connectionId = _nextConnectionId++;
            _connectionByUser[key] = connectionId;
            _userByConnection[connectionId] = remote;
            Debug.Log($"[EOS] 참가자 연결됨 #{connectionId} ({how})");
            OnServerConnectedWithAddress?.Invoke(connectionId, key);
        }

        private void OnConnectionClosed(ref OnRemoteConnectionClosedInfo info)
        {
            var key = info.RemoteUserId.ToString();
            _partial.Remove(key);
            if (_host != null && key == _host.ToString())
            {
                var wasActive = _clientConnected || _clientConnecting;
                if (_clientConnecting)
                {
                    OnClientError?.Invoke(TransportError.ConnectionClosed, $"방장과 연결하지 못했습니다({info.Reason}).");
                }

                ResetClient();
                if (wasActive)
                {
                    OnClientDisconnected?.Invoke();
                }

                return;
            }

            if (_connectionByUser.TryGetValue(key, out var connectionId))
            {
                Debug.Log($"[EOS] 참가자 연결 끊김 #{connectionId} ({info.Reason})");
                RemoveConnection(connectionId);
            }
        }

        // ================= 보내기·받기 =================

        private bool SendRaw(ProductUserId to, ArraySegment<byte> segment, int channelId)
        {
            var p2p = P2P;
            if (p2p == null || to == null)
            {
                return false;
            }

            var reliable = channelId == Channels.Reliable;
            if (!reliable && segment.Count > Payload)
            {
                Debug.LogWarning($"[EOS] Unreliable 메시지가 너무 커서 버림: {segment.Count}바이트");
                return false;
            }

            var offset = 0;
            do
            {
                var length = Math.Min(Payload, segment.Count - offset);
                var last = offset + length >= segment.Count;
                _sendBuffer[0] = last ? LastFragment : MoreFragments;
                if (length > 0)
                {
                    Buffer.BlockCopy(segment.Array, segment.Offset + offset, _sendBuffer, 1, length);
                }

                var options = new SendPacketOptions
                {
                    LocalUserId = Me,
                    RemoteUserId = to,
                    SocketId = _socket,
                    Channel = reliable ? ReliableChannel : UnreliableChannel,
                    Data = new ArraySegment<byte>(_sendBuffer, 0, length + 1),
                    AllowDelayedDelivery = true,
                    Reliability = reliable ? PacketReliability.ReliableOrdered : PacketReliability.UnreliableUnordered,
                };
                var result = p2p.SendPacket(ref options);
                if (result != Result.Success)
                {
                    Debug.LogWarning($"[EOS] 보내기 실패: {result}");
                    return false;
                }

                offset += length;
            }
            while (offset < segment.Count);

            return true;
        }

        // 받은 패킷을 모두 꺼내 Mirror에 넘긴다(조각은 다 모이면 넘김).
        private void Pump()
        {
            var p2p = P2P;
            var me = Me;
            if (p2p == null || me == null)
            {
                return;
            }

            var sizeOptions = new GetNextReceivedPacketSizeOptions { LocalUserId = me, RequestedChannel = null };
            while (p2p.GetNextReceivedPacketSize(ref sizeOptions, out _) == Result.Success)
            {
                var options = new ReceivePacketOptions { LocalUserId = me, MaxDataSizeBytes = PacketSize, RequestedChannel = null };
                ProductUserId peer = null;
                var socket = new SocketId { SocketName = "" };
                var result = p2p.ReceivePacket(ref options, ref peer, ref socket, out var channel, new ArraySegment<byte>(_receiveBuffer), out var size);
                if (result != Result.Success)
                {
                    break;
                }

                if (size == 0 || socket.SocketName != SocketName || peer == null)
                {
                    continue;
                }

                Receive(peer, channel, (int)size);
            }
        }

        private void Receive(ProductUserId peer, byte channel, int size)
        {
            var key = peer.ToString();
            Establish(peer, "첫 패킷");
            var channelId = channel == ReliableChannel ? Channels.Reliable : Channels.Unreliable;
            var last = _receiveBuffer[0] == LastFragment;
            var body = new ArraySegment<byte>(_receiveBuffer, 1, size - 1);

            ArraySegment<byte> message;
            if (channelId == Channels.Reliable && (!last || _partial.ContainsKey(key)))
            {
                if (!_partial.TryGetValue(key, out var buffer))
                {
                    buffer = new List<byte>();
                    _partial[key] = buffer;
                }

                for (var i = 0; i < body.Count; i++)
                {
                    buffer.Add(body.Array[body.Offset + i]);
                }

                if (buffer.Count > _maxReliableBytes)
                {
                    Debug.LogWarning($"[EOS] 너무 큰 메시지를 받아 연결을 끊습니다: {buffer.Count}바이트");
                    _partial.Remove(key);
                    Drop(peer);
                    return;
                }

                if (!last)
                {
                    return;
                }

                message = new ArraySegment<byte>(buffer.ToArray());
                _partial.Remove(key);
            }
            else
            {
                message = body;
            }

            // 빈 메시지는 연결을 여는 신호라 Mirror에 넘기지 않는다.
            if (message.Count == 0)
            {
                return;
            }

            if (_host != null && key == _host.ToString())
            {
                if (_clientConnected)
                {
                    OnClientDataReceived?.Invoke(message, channelId);
                }

                return;
            }

            if (_serverActive && _connectionByUser.TryGetValue(key, out var connectionId))
            {
                OnServerDataReceived?.Invoke(connectionId, message, channelId);
            }
        }

        private void Drop(ProductUserId peer)
        {
            var key = peer.ToString();
            if (_host != null && key == _host.ToString())
            {
                ClientDisconnect();
            }
            else if (_connectionByUser.TryGetValue(key, out var connectionId))
            {
                ServerDisconnect(connectionId);
            }
        }

        private void CloseWith(ProductUserId user)
        {
            var p2p = P2P;
            if (p2p == null || Me == null)
            {
                return;
            }

            var options = new CloseConnectionOptions { LocalUserId = Me, RemoteUserId = user, SocketId = _socket };
            p2p.CloseConnection(ref options);
        }

        private void RemoveConnection(int connectionId)
        {
            if (!_userByConnection.TryGetValue(connectionId, out var user))
            {
                return;
            }

            _userByConnection.Remove(connectionId);
            _connectionByUser.Remove(user.ToString());
            _partial.Remove(user.ToString());
            OnServerDisconnected?.Invoke(connectionId);
        }

        private void ResetClient()
        {
            if (_host != null)
            {
                _partial.Remove(_host.ToString());
            }

            _host = null;
            _clientConnecting = false;
            _clientConnected = false;
        }

        public override string ToString() => "EOS P2P";
    }
}
