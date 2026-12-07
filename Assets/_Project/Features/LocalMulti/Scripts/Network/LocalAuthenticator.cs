using System.Collections;
using System.Collections.Generic;
using Mirror;
using ProjectCE.Features.WorldGen;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 접속 직후 한 번 주고받는 인증. 참가자는 닉네임·버전을 보내고, 방장은 섬 시드·자리 번호·최종 닉네임을 돌려준다.
    ///
    /// 왜 인증 단계에서 시드를 주나: Mirror는 인증이 끝나야 참가자에게 섬 씬을 열라고 한다.
    /// 그 전에 시드를 받아 두면 섬 씬이 열리는 순간(Awake) 바로 같은 섬을 만들 수 있어서,
    /// 사냥·생존·인벤토리처럼 Start에서 섬을 읽는 기능들이 싱글 플레이와 같은 순서로 돈다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LocalAuthenticator : NetworkAuthenticator
    {
        // 거절 답장이 도착할 시간을 주고 끊는다.
        private const float RejectDelay = 1f;

        // ---- 방장 ----

        public override void OnStartServer()
        {
            NetworkServer.RegisterHandler<Msg.JoinRequest>(OnJoinRequest, false);
        }

        public override void OnStopServer()
        {
            NetworkServer.UnregisterHandler<Msg.JoinRequest>();
        }

        private void OnJoinRequest(NetworkConnectionToClient conn, Msg.JoinRequest msg)
        {
            if (conn.isAuthenticated) return;

            string reason = null;
            if (msg.Protocol != LocalSession.ProtocolVersion || msg.GenVersion != IslandMapGenerator.GenVersion)
                reason = "게임 버전이 달라요. 같은 빌드로 접속해 주세요.";
            else if (LocalSession.Seed == 0)
                reason = "방이 아직 준비 중이에요. 잠시 뒤 다시 참가해 주세요.";
            else if (CountPlayers() >= LocalSession.MaxPlayers)
                reason = "방이 가득 찼어요.";

            if (reason != null)
            {
                conn.Send(new Msg.JoinReply { Accepted = false, Reason = reason });
                conn.isAuthenticated = false;
                StartCoroutine(DisconnectLater(conn));
                return;
            }

            var info = new LocalPlayerInfo { Nickname = UniqueNickname(msg.Nickname), Slot = FreeSlot() };
            conn.authenticationData = info;
            conn.Send(new Msg.JoinReply
            {
                Accepted = true,
                Seed = LocalSession.Seed,
                Slot = info.Slot,
                Nickname = info.Nickname,
                RoomName = LocalSession.RoomName,
            });
            ServerAccept(conn);
        }

        private IEnumerator DisconnectLater(NetworkConnectionToClient conn)
        {
            yield return new WaitForSeconds(RejectDelay);
            ServerReject(conn);
        }

        /// <summary>인증을 마친 사람 수(방장 포함).</summary>
        public static int CountPlayers()
        {
            int count = 0;
            foreach (var conn in NetworkServer.connections.Values)
                if (conn.authenticationData is LocalPlayerInfo) count++;
            return count;
        }

        private static IEnumerable<LocalPlayerInfo> Players()
        {
            foreach (var conn in NetworkServer.connections.Values)
                if (conn.authenticationData is LocalPlayerInfo info) yield return info;
        }

        // 같은 방에 같은 이름이 있으면 "이름 (2)"처럼 붙인다. (ParrelSync 두 창은 PlayerPrefs를 같이 써서 이름이 같다)
        private static string UniqueNickname(string requested)
        {
            var name = LocalSession.CleanNickname(requested);
            if (name.Length == 0) name = "생존자";
            var taken = new HashSet<string>();
            foreach (var p in Players()) taken.Add(p.Nickname);
            if (!taken.Contains(name)) return name;
            for (int i = 2; ; i++)
            {
                var candidate = name + " (" + i + ")";
                if (!taken.Contains(candidate)) return candidate;
            }
        }

        // 나간 사람 자리는 다음 사람이 쓴다. 0은 방장(가장 먼저 인증함).
        private static int FreeSlot()
        {
            var used = new HashSet<int>();
            foreach (var p in Players()) used.Add(p.Slot);
            int slot = 0;
            while (used.Contains(slot)) slot++;
            return slot;
        }

        // ---- 참가자 (방장 자신의 로컬 접속도 이 길로 온다) ----

        public override void OnStartClient()
        {
            NetworkClient.RegisterHandler<Msg.JoinReply>(OnJoinReply, false);
        }

        public override void OnStopClient()
        {
            NetworkClient.UnregisterHandler<Msg.JoinReply>();
        }

        public override void OnClientAuthenticate()
        {
            NetworkClient.Send(new Msg.JoinRequest
            {
                Nickname = LocalSession.Nickname,
                Protocol = LocalSession.ProtocolVersion,
                GenVersion = IslandMapGenerator.GenVersion,
            });
        }

        private void OnJoinReply(Msg.JoinReply msg)
        {
            if (!msg.Accepted)
            {
                LocalSession.LastMessage = string.IsNullOrEmpty(msg.Reason) ? "참가하지 못했어요." : msg.Reason;
                ClientReject();
                return;
            }

            LocalSession.Seed = msg.Seed;
            LocalSession.Slot = msg.Slot;
            LocalSession.ConfirmedNickname = msg.Nickname;
            LocalSession.RoomName = msg.RoomName ?? "";
            ClientAccept();
        }
    }
}
