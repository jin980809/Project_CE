using Mirror;
using UnityEngine;

namespace ProjectCE.Features.EosNetwork
{
    /// <summary>
    /// LAN(KCP)과 인터넷(EOS)을 같이 쓰는 연결 층. Mirror의 MultiplexTransport를 그대로 쓰고, 참가자 쪽 고르는 방법만 바꿨다.
    /// - 방장: 둘 다 듣는다. 같은 공유기 사람은 IP로, 인터넷 너머 사람은 EOS로 들어온다.
    /// - 참가자: 주소가 "eos:..."면 EOS, 아니면 KCP. (Multiplex 기본은 "쓸 수 있는 첫 번째"라 주소를 보지 않는다)
    ///
    /// 씬·프리팹을 고치지 않으려고 실행 중에 붙인다(<see cref="Install"/>). 원래 있던 KCP는 그대로 두고 감싼다.
    /// </summary>
    public sealed class SessionTransport : MultiplexTransport
    {
        private Transport _lan;
        private EosTransport _eos;
        // LAN을 못 열어 EOS만 쓰는 동안 원래 목록. 서버를 끄면 되돌린다.
        private Transport[] _full;

        // Multiplex.Awake는 붙이는 순간 "하위 Transport 없음" 에러를 낸다. 실행 중에 붙인 뒤 채우므로 막는다.
        private new void Awake()
        {
        }

        // Multiplex.OnEnable도 붙이는 순간 불려서, 아직 비어 있는 목록을 돌다가 NullReferenceException을 낸다.
        // 이때는 건너뛴다. 하위 Transport는 이미 켜져 있고, 나중에 껐다 켤 때만 같이 켜면 된다.
        private void OnEnable()
        {
            if (transports == null)
            {
                return;
            }

            foreach (var transport in transports)
            {
                transport.enabled = true;
            }
        }

        /// <summary>NetworkManager의 지금 Transport(KCP)를 감싸 EOS와 같이 쓰게 한다. 이미 했으면 아무것도 하지 않는다.</summary>
        public static void Install(NetworkManager manager)
        {
            if (manager.transport is SessionTransport || manager.transport == null)
            {
                return;
            }

            var go = manager.gameObject;
            var lan = manager.transport;
            var eos = go.GetComponent<EosTransport>();
            if (eos == null)
            {
                eos = go.AddComponent<EosTransport>();
            }

            var session = go.AddComponent<SessionTransport>();
            session._lan = lan;
            session._eos = eos;
            // 0번 = LAN. 포트 설정(PortTransport)이 쓸 수 있는 첫 번째에 들어가므로 KCP가 받는다.
            session.transports = new Transport[] { lan, eos };
            manager.transport = session;
            // NetworkManager는 Awake에서 Transport.active를 정해 둔다. 실행 중에 바꿨으니 같이 바꾼다.
            if (NetworkManager.singleton == manager)
            {
                Transport.active = session;
            }
        }

        /// <summary>
        /// 방장: LAN과 EOS를 같이 연다. LAN 포트를 다른 프로그램(유니티 에디터, 다른 게임 창)이 쓰고 있으면
        /// 예전에는 SocketException으로 방 전체가 안 열렸다. 이제 EOS가 되면 EOS만으로 연다(같은 공유기 사람도 EOS로 들어온다).
        /// EOS도 안 되면 예외를 그대로 넘겨 방 열기를 실패시킨다.
        /// </summary>
        public override void ServerStart()
        {
            ProjectCE.Core.OnlineSession.ReportLanBlocked(false);
            try
            {
                base.ServerStart();
            }
            catch (System.Net.Sockets.SocketException e) when (_eos != null && _eos.Available())
            {
                Debug.LogWarning($"[EOS] 같은 공유기용 포트를 열지 못해 인터넷(EOS)으로만 방을 엽니다: {e.Message}");
                // 연결 번호는 목록 순서로 나눠지므로, 서버가 켜져 있는 동안은 EOS 하나만 둔다.
                _full = transports;
                transports = new Transport[] { _eos };
                base.ServerStart();
                ProjectCE.Core.OnlineSession.ReportLanBlocked(true);
            }
        }

        public override void ServerStop()
        {
            base.ServerStop();
            if (_full != null)
            {
                transports = _full;
                _full = null;
            }
        }

        public override void ClientConnect(string address)
        {
            var online = ProjectCE.Core.OnlineSession.IsOnlineAddress(address);
            Transport chosen = online ? _eos : _lan;
            if (online && !_eos.Available())
            {
                OnClientError?.Invoke(TransportError.Unexpected, "인터넷 연결(EOS)이 준비되지 않아 접속할 수 없습니다.");
                OnClientDisconnected?.Invoke();
                return;
            }

            // Multiplex는 목록에서 쓸 수 있는 첫 번째로 접속한다. 고른 것을 잠깐 맨 앞에 두고 접속한 뒤 되돌린다.
            // (방장 쪽 연결 번호는 목록 순서를 쓰지만, 순수 참가자일 때는 서버가 꺼져 있어 영향이 없다)
            var order = transports;
            transports = chosen == _lan ? order : new Transport[] { _eos, _lan };
            try
            {
                base.ClientConnect(address);
            }
            finally
            {
                transports = order;
            }
        }

        public override string ToString() => "LAN(KCP) + 인터넷(EOS)";
    }
}
