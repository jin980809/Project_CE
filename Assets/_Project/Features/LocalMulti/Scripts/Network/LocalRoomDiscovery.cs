using System;
using System.Net;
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
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LocalRoomDiscovery : NetworkDiscoveryBase<Msg.RoomQuery, Msg.RoomInfo>
    {
        // 다른 게임의 Mirror 방 찾기와 섞이지 않게 고정값을 쓴다. (빌드마다 달라지면 서로 못 찾는다)
        private const long Handshake = 0x43_45_4C_4F_43_41_4C_31; // "CELOCAL1"
        private const float LoopbackInterval = 2f;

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
            InvokeRepeating(nameof(QueryLoopback), 0.1f, LoopbackInterval);
        }

        /// <summary>방 찾기 멈춤.</summary>
        public void StopSearching()
        {
            CancelInvoke(nameof(QueryLoopback));
            StopDiscovery();
        }

        /// <summary>방장: 방 찾기에 답하기 시작. 같은 PC에서 이미 다른 창이 방을 열었으면 포트가 겹쳐 실패할 수 있다.</summary>
        public bool StartAdvertising()
        {
            try
            {
                AdvertiseServer();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LocalMulti] 방 찾기 응답을 켜지 못했습니다. 다른 PC는 IP 직접 입력으로만 들어올 수 있어요: " + e.Message);
                return false;
            }
        }

        private void QueryLoopback()
        {
            if (clientUdpClient == null) return;
            using (var writer = NetworkWriterPool.Get())
            {
                writer.WriteLong(secretHandshake);
                writer.Write(GetRequest());
                var data = writer.ToArraySegment();
                try
                {
                    clientUdpClient.SendAsync(data.Array, data.Count, new IPEndPoint(IPAddress.Loopback, serverBroadcastListenPort));
                }
                catch (Exception)
                {
                    // 같은 PC에 방이 없으면 그냥 실패한다.
                }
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
