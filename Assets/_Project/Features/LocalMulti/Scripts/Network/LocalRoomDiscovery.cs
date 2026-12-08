using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Mirror;
using Mirror.Discovery;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 같은 공유기(LAN) 안에서 열린 방을 찾는다. 로비 서버(EC2) 없이 UDP 브로드캐스트로 묻고 방장이 답한다.
    /// 방장: 방을 여는 동안 <see cref="NetworkDiscoveryBase{Request,Response}.AdvertiseServer"/>로 답할 준비.
    /// 참가자: 방 찾기 화면에 있는 동안 <see cref="NetworkDiscoveryBase{Request,Response}.StartDiscovery"/>로 몇 초마다 묻는다.
    ///
    /// 같은 PC의 두 창(ParrelSync)에서는 브로드캐스트가 자기 PC로 돌아오지 않는 경우가 있어 127.0.0.1에도 따로 묻는다.
    ///
    /// Mirror 기본 브로드캐스트(255.255.255.255)는 윈도우에서 어댑터 하나로만 나가서, VPN·가상 어댑터(Hyper-V, VirtualBox 등)가
    /// 있는 PC에서는 실제 와이파이·랜으로 안 나갈 수 있다. 그래서 켜진 어댑터마다 그 대역의 브로드캐스트 주소(예: 192.168.0.255)로도 묻는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LocalRoomDiscovery : NetworkDiscoveryBase<Msg.RoomQuery, Msg.RoomInfo>
    {
        // 다른 게임의 Mirror 방 찾기와 섞이지 않게 고정값을 쓴다. (빌드마다 달라지면 서로 못 찾는다)
        private const long Handshake = 0x43_45_4C_4F_43_41_4C_31; // "CELOCAL1"
        private const float LoopbackInterval = 2f;
        private const float AdapterInterval = 2f;

        // 방 찾기를 시작할 때 한 번 모은 어댑터별 브로드캐스트 주소.
        private readonly List<IPAddress> _subnetBroadcasts = new List<IPAddress>();

        // 윈도우 전용 소켓 설정 값. UDP로 보낸 곳에 받는 프로그램이 없으면 윈도우가 "포트 닿을 수 없음"을 돌려주고,
        // 그 뒤 받기(ReceiveAsync)가 "원격 호스트에 의해 강제로 끊겼습니다" 예외로 끝난다. 이 설정을 끄면 그 신호를 무시한다.
        private const int SioUdpConnReset = unchecked((int)0x9800000C);

        /// <summary>방을 찾았을 때(같은 방도 답할 때마다 다시 온다). 응답과 방장 주소.</summary>
        public event Action<Msg.RoomInfo, IPEndPoint> RoomFound;

        private void Awake()
        {
            secretHandshake = Handshake;
        }

        public override void Start()
        {
            base.Start();
            secretHandshake = Handshake;
        }

        /// <summary>방 찾기 시작(참가자). 브로드캐스트와 함께 같은 PC에도 묻는다.</summary>
        public void StartSearching()
        {
            StartDiscovery();
            IgnoreConnectionReset(clientUdpClient);
            CollectSubnetBroadcasts();
            InvokeRepeating(nameof(QueryLoopback), 0.1f, LoopbackInterval);
            InvokeRepeating(nameof(QuerySubnets), 0.2f, AdapterInterval);
        }

        /// <summary>방 찾기 멈춤.</summary>
        public void StopSearching()
        {
            CancelInvoke(nameof(QueryLoopback));
            CancelInvoke(nameof(QuerySubnets));
            StopDiscovery();
        }

        /// <summary>방장: 방 찾기에 답하기 시작. 같은 PC에서 이미 다른 창이 방을 열었으면 포트가 겹쳐 실패할 수 있다.</summary>
        public bool StartAdvertising()
        {
            try
            {
                AdvertiseServer();
                IgnoreConnectionReset(serverUdpClient);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LocalMulti] 방 찾기 응답을 켜지 못했습니다. 다른 PC는 IP 직접 입력으로만 들어올 수 있어요: " + e.Message);
                return false;
            }
        }

        // 같은 PC(127.0.0.1)에 방이 없을 때, 또는 답을 보낸 참가자가 이미 방 찾기를 닫았을 때 나는 SocketException(10054)을 막는다.
        private static void IgnoreConnectionReset(UdpClient udp)
        {
            if (udp == null) return;
            if (Application.platform != RuntimePlatform.WindowsEditor && Application.platform != RuntimePlatform.WindowsPlayer) return;
            try
            {
                udp.Client.IOControl((IOControlCode)SioUdpConnReset, new byte[] { 0, 0, 0, 0 }, null);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LocalMulti] 방 찾기 소켓 설정(SIO_UDP_CONNRESET)을 바꾸지 못했습니다: " + e.Message);
            }
        }

        private void QueryLoopback()
        {
            SendQuery(IPAddress.Loopback);
        }

        private void QuerySubnets()
        {
            for (int i = 0; i < _subnetBroadcasts.Count; i++) SendQuery(_subnetBroadcasts[i]);
        }

        private void SendQuery(IPAddress target)
        {
            if (clientUdpClient == null) return;
            using (var writer = NetworkWriterPool.Get())
            {
                writer.WriteLong(secretHandshake);
                writer.Write(GetRequest());
                var data = writer.ToArraySegment();
                try
                {
                    clientUdpClient.SendAsync(data.Array, data.Count, new IPEndPoint(target, serverBroadcastListenPort));
                }
                catch (Exception)
                {
                    // 같은 PC에 방이 없거나 그 어댑터로 보낼 수 없으면 그냥 넘어간다. 다른 주소로도 묻고 있다.
                }
            }
        }

        // 켜져 있는 IPv4 어댑터마다 "IP | ~서브넷 마스크" = 그 대역의 브로드캐스트 주소를 모은다.
        private void CollectSubnetBroadcasts()
        {
            _subnetBroadcasts.Clear();
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (unicast.Address.AddressFamily != AddressFamily.InterNetwork || unicast.IPv4Mask == null) continue;
                        byte[] ip = unicast.Address.GetAddressBytes();
                        byte[] mask = unicast.IPv4Mask.GetAddressBytes();
                        if (ip.Length != 4 || mask.Length != 4 || (mask[0] | mask[1] | mask[2] | mask[3]) == 0) continue;
                        if (ip[0] == 169 && ip[1] == 254) continue; // 주소를 못 받은 어댑터(APIPA)는 뺀다.
                        var broadcast = new byte[4];
                        for (int i = 0; i < 4; i++) broadcast[i] = (byte)(ip[i] | ~mask[i]);
                        var address = new IPAddress(broadcast);
                        if (!_subnetBroadcasts.Contains(address)) _subnetBroadcasts.Add(address);
                    }
                }
            }
            catch (Exception e)
            {
                // 어댑터 목록을 못 읽어도 기본 브로드캐스트와 127.0.0.1 질의는 그대로 돈다.
                Debug.LogWarning("[LocalMulti] 네트워크 어댑터 목록을 읽지 못했습니다: " + e.Message);
            }
        }

        protected override Msg.RoomQuery GetRequest() => new Msg.RoomQuery { Protocol = LocalSession.ProtocolVersion };

        // 방장 쪽. 응답이 구조체라 "답하지 않음"을 null로 못 돌려주므로 여기서 거른다.
        // 섬 시드가 정해지기 전(방장 섬 씬 로딩 중), 다 찬 방, 버전이 다른 질문에는 답하지 않는다(목록에 안 보임).
        protected override void ProcessClientRequest(Msg.RoomQuery request, IPEndPoint endpoint)
        {
            if (!NetworkServer.active || request.Protocol != LocalSession.ProtocolVersion) return;
            if (LocalSession.Seed == 0 || LocalAuthenticator.CountPlayers() >= LocalSession.MaxPlayers) return;
            base.ProcessClientRequest(request, endpoint);
        }

        protected override Msg.RoomInfo ProcessRequest(Msg.RoomQuery request, IPEndPoint endpoint)
        {
            return new Msg.RoomInfo
            {
                ServerId = ServerId,
                RoomName = LocalSession.RoomName,
                HostNickname = LocalSession.ConfirmedNickname,
                Players = LocalAuthenticator.CountPlayers(),
                MaxPlayers = LocalSession.MaxPlayers,
                Port = transport is PortTransport port ? port.Port : LocalSession.GamePort,
            };
        }

        protected override void ProcessResponse(Msg.RoomInfo response, IPEndPoint endpoint)
        {
            RoomFound?.Invoke(response, endpoint);
        }
    }
}
