using System;
using System.Collections.Generic;
using System.Linq;
using Mirror;

namespace ProjectCE.Sandbox.Backend.TempLobby
{
    /// <summary>
    /// [임시] Mirror 연결 확인용 NetworkManager. 플레이어 프리팹 없이 메시지만 주고받는다.
    /// - 접속하면 클라이언트가 자기 닉네임을 보낸다 (Hello)
    /// - 방장(서버)은 접속자 명단을 모두에게 보낸다 (Roster)
    /// - 간단한 채팅으로 양방향 통신을 확인한다 (Chat)
    /// 씬에 직접 놓지 않고 TempLobbyUI가 실행 중에 만든다. (.unity를 텍스트로 고치지 않기 위해)
    /// </summary>
    public sealed class TempNetworkManager : NetworkManager
    {
        public struct HelloMessage : NetworkMessage { public string Nickname; }
        public struct RosterMessage : NetworkMessage { public string[] Nicknames; }
        public struct ChatMessage : NetworkMessage { public string Text; }

        // 서버 쪽: 연결 → 닉네임
        private readonly Dictionary<int, string> _names = new Dictionary<int, string>();

        /// <summary>클라이언트 쪽: 지금 방에 있는 사람들 (방장이 보내 준 명단)</summary>
        public string[] Roster { get; private set; } = Array.Empty<string>();

        /// <summary>클라이언트 쪽: 받은 채팅 (최근 것이 아래)</summary>
        public readonly List<string> ChatLog = new List<string>();

        /// <summary>UI가 클라이언트에 넣어 둔 내 닉네임. 접속하면 서버로 보낸다.</summary>
        public string LocalNickname { get; set; } = "";

        /// <summary>클라이언트 연결이 끊겼을 때 (방장 종료, 접속 실패 포함)</summary>
        public event Action ClientDisconnected;

        public int ServerPlayerCount => NetworkServer.connections.Count;

        public override void OnStartServer()
        {
            base.OnStartServer();
            _names.Clear();
            NetworkServer.RegisterHandler<HelloMessage>(OnServerHello);
            NetworkServer.RegisterHandler<ChatMessage>(OnServerChat);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            Roster = Array.Empty<string>();
            ChatLog.Clear();
            NetworkClient.RegisterHandler<RosterMessage>(msg => Roster = msg.Nicknames ?? Array.Empty<string>());
            NetworkClient.RegisterHandler<ChatMessage>(msg =>
            {
                ChatLog.Add(msg.Text);
                if (ChatLog.Count > 30) ChatLog.RemoveAt(0);
            });
        }

        public override void OnClientConnect()
        {
            base.OnClientConnect();
            NetworkClient.Send(new HelloMessage { Nickname = LocalNickname });
        }

        public override void OnClientDisconnect()
        {
            base.OnClientDisconnect();
            ClientDisconnected?.Invoke();
        }

        public override void OnServerDisconnect(NetworkConnectionToClient conn)
        {
            if (_names.TryGetValue(conn.connectionId, out var name))
            {
                _names.Remove(conn.connectionId);
                NetworkServer.SendToAll(new ChatMessage { Text = $"* {name} 님이 나갔습니다" });
            }

            base.OnServerDisconnect(conn);
            BroadcastRoster();
        }

        public void SendChat(string text)
        {
            if (NetworkClient.isConnected && !string.IsNullOrWhiteSpace(text))
            {
                NetworkClient.Send(new ChatMessage { Text = text.Trim() });
            }
        }

        private void OnServerHello(NetworkConnectionToClient conn, HelloMessage msg)
        {
            var name = string.IsNullOrWhiteSpace(msg.Nickname) ? $"손님{conn.connectionId}" : msg.Nickname;
            _names[conn.connectionId] = name;
            NetworkServer.SendToAll(new ChatMessage { Text = $"* {name} 님이 들어왔습니다" });
            BroadcastRoster();
        }

        private void OnServerChat(NetworkConnectionToClient conn, ChatMessage msg)
        {
            var name = _names.TryGetValue(conn.connectionId, out var n) ? n : "?";
            var text = msg.Text ?? "";
            if (text.Length > 100) text = text.Substring(0, 100);
            NetworkServer.SendToAll(new ChatMessage { Text = $"{name}: {text}" });
        }

        private void BroadcastRoster()
        {
            NetworkServer.SendToAll(new RosterMessage { Nicknames = _names.Values.ToArray() });
        }
    }
}
