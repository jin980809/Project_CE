using System.Collections;
using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Core.Api;
using ProjectCE.Features.HostAuthority;
using ProjectCE.Features.WorldGen;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;
using TableMsg = ProjectCE.Features.LocalMulti.LocalTableMessages;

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

        // 참가표를 로비 API에 물어보는 중인 접속. 같은 요청을 두 번 보내도 한 번만 확인한다.
        private readonly HashSet<int> _verifying = new HashSet<int>();

        // 표 버전을 맞추는 단계가 생긴 빌드끼리만 접속하게 접속 규칙 버전에 더한다.
        // 예전 빌드는 이 단계를 몰라서, 더하지 않으면 이유 없이 끊긴다. 더하면 "게임 버전이 달라요"로 안내된다.
        private const int TableStepVersion = 1000;

        private static int Protocol => LocalSession.ProtocolVersion + TableStepVersion;

        // 방장: 내 표와 같은 버전을 쓴다고 알려 온 접속.
        private readonly HashSet<NetworkConnectionToClient> _tablesReady = new HashSet<NetworkConnectionToClient>();

        // 방장: 사람마다 마지막으로 쓴 이름표 색. 나갔다 들어와도 비어 있으면 같은 색을 준다.
        private readonly Dictionary<string, int> _lastColors = new Dictionary<string, int>();

        // ---- 방장 ----

        public override void OnStartServer()
        {
            _lastColors.Clear();
            NetworkServer.RegisterHandler<Msg.JoinRequest>(OnJoinRequest, false);
            NetworkServer.RegisterHandler<TableMsg.TablesReady>(OnTablesReady, false);
        }

        public override void OnStopServer()
        {
            NetworkServer.UnregisterHandler<Msg.JoinRequest>();
            NetworkServer.UnregisterHandler<TableMsg.TablesReady>();
            _tablesReady.Clear();
        }

        private void OnTablesReady(NetworkConnectionToClient conn, TableMsg.TablesReady msg)
        {
            if (!conn.isAuthenticated && msg.Version == GameTables.Version) _tablesReady.Add(conn);
        }

        private void OnJoinRequest(NetworkConnectionToClient conn, Msg.JoinRequest msg)
        {
            if (conn.isAuthenticated || _verifying.Contains(conn.connectionId)) return;

            // 방장이 섬을 여러 프레임에 나눠 만드는 동안(12-18)에는 섬 상태를 보낼 수 없다. 거절하면 참가자가 끊겼다 다시 붙어야 해서
            // (예전에는 방장 게임이 멈춰 있어 접속이 그냥 기다렸다) 요청을 붙잡아 두었다가 섬이 다 되면 이어서 처리한다.
            if (!(conn is LocalConnectionToClient) && ProjectCE.Core.IslandLoadProgress.Building)
            {
                _verifying.Add(conn.connectionId);
                StartCoroutine(JoinWhenIslandBuilt(conn, msg));
                return;
            }

            // 로비 서버를 거쳐 연 방이면 참가자는 참가표를 내야 한다. 방장 자신의 접속은 확인할 필요가 없다.
            // 같은 공유기 방(LobbyRoomId 0)은 로비를 거치지 않아서 손님(계정 0)으로 받는다.
            bool needsTicket = LocalSession.LobbyRoomId != 0 && !(conn is LocalConnectionToClient);

            // 참가표를 내는 사람은 인원을 여기서 보지 않는다. 방이 가득 차 있어도 같은 계정의 옛 접속일 수 있어서,
            // 참가표로 계정을 확인하고 옛 접속을 끊은 뒤에 인원을 본다(VerifyThenAccept).
            string reason = BasicReason(msg, checkFull: !needsTicket);
            if (reason != null)
            {
                Reject(conn, reason);
                return;
            }

            // 표가 다르면 같은 섬에서 사람마다 숫자가 달라진다. 방장 버전을 알려 주고, 맞춘 뒤 다시 요청하게 한다.
            // 참가표 확인보다 먼저 한다(로비 서버에 두 번 묻지 않게).
            if (!(conn is LocalConnectionToClient) && !_tablesReady.Contains(conn))
            {
                conn.Send(new TableMsg.UseTables { Version = GameTables.Version });
                return;
            }

            if (needsTicket)
            {
                VerifyThenAccept(conn, msg);
                return;
            }

            Accept(conn, msg.Nickname, 0);
        }

        private static string BasicReason(Msg.JoinRequest msg, bool checkFull = true)
        {
            if (msg.Protocol != Protocol || msg.GenVersion != IslandMapGenerator.GenVersion)
                return "게임 버전이 달라요. 같은 빌드로 접속해 주세요.";
            if (LocalSession.Seed == 0)
                return "방이 아직 준비 중이에요. 잠시 뒤 다시 참가해 주세요.";
            if (checkFull && CountPlayers() >= LocalSession.MaxPlayers)
                return "방이 가득 찼어요.";
            return null;
        }

        // 참가표가 이 방, 이 계정 것인지 로비 API에 묻는다. 닉네임도 참가자가 보낸 값 대신 서버가 아는 값을 쓴다.
        private async void VerifyThenAccept(NetworkConnectionToClient conn, Msg.JoinRequest msg)
        {
            if (string.IsNullOrEmpty(msg.Ticket))
            {
                Reject(conn, "로비에서 방에 참가한 뒤 접속해 주세요.");
                return;
            }

            int id = conn.connectionId;
            long roomId = LocalSession.LobbyRoomId;
            _verifying.Add(id);
            JoinTicketOwner owner = null;
            string reason = null;
            try
            {
                owner = await LobbyApi.Current.VerifyJoinTicketAsync(roomId, msg.Ticket);
            }
            catch (ApiException e)
            {
                reason = e.Code == ApiErrorCodes.RoomTicketInvalid
                    ? "참가표가 맞지 않아요. 로비에서 다시 참가해 주세요."
                    : "로비 서버에 확인하지 못했어요. 잠시 뒤 다시 참가해 주세요.";
                Debug.LogWarning($"[LocalAuthenticator] 참가표 확인 실패 ({e.Code}): 접속 {id}");
            }
            catch (System.Exception e)
            {
                reason = "로비 서버에 확인하지 못했어요. 잠시 뒤 다시 참가해 주세요.";
                Debug.LogException(e);
            }
            finally
            {
                _verifying.Remove(id);
            }

            // 기다리는 동안 나갔거나 방이 닫혔으면 아무것도 하지 않는다.
            if (this == null || !NetworkServer.active || !NetworkServer.connections.TryGetValue(id, out var current) || current != conn)
                return;
            if (LocalSession.LobbyRoomId != roomId) return;

            // 같은 계정이 이미 들어와 있으면: 튕긴 뒤 다시 들어오는 경우가 대부분이다(옛 접속은 30초 동안 신호가 없어야 끊긴다).
            // 옛 접속을 끊고 이번 요청은 거절한다. 참가자는 잠시 뒤 다시 시도해 들어온다(LocalOutgameLaunch).
            // 바로 받지 않는 이유: 옛 접속이 정리되며 마지막 상태를 남긴 뒤에 들어와야 가방·수치를 그대로 돌려받는다.
            // 방장 자신의 계정은 끊지 않는다(방장이 나가면 섬이 닫힘).
            if (reason == null && owner != null && FindAccount(owner.AccountId) is { } old)
            {
                if (old is LocalConnectionToClient)
                    reason = "이 계정은 이미 섬에 접속해 있어요.";
                else
                {
                    Debug.Log($"[LocalMulti] 계정 {owner.AccountId}이(가) 다시 접속해 옛 접속 {old.connectionId}을 끊습니다.");
                    old.Disconnect();
                    reason = "이전 접속을 정리하고 있어요. 잠시 뒤 다시 들어가요.";
                }
            }

            // 기다리는 사이에 다른 사람이 들어왔을 수 있어서 인원 등을 다시 본다.
            reason ??= BasicReason(msg);
            if (reason == null && owner == null)
                reason = "참가표가 맞지 않아요. 로비에서 다시 참가해 주세요.";
            if (reason != null)
            {
                Reject(conn, reason);
                return;
            }

            Accept(conn, owner.Nickname, owner.AccountId);
        }

        // 이 계정으로 이미 인증을 마친 접속. 손님(계정 0)은 찾지 않는다.
        private static NetworkConnectionToClient FindAccount(long accountId)
        {
            if (accountId == 0) return null;
            foreach (var conn in NetworkServer.connections.Values)
                if (conn.authenticationData is LocalPlayerInfo info && info.AccountId == accountId) return conn;
            return null;
        }

        private void Reject(NetworkConnectionToClient conn, string reason)
        {
            _tablesReady.Remove(conn);
            // 참가자 화면에만 뜨던 거절 이유를 방장 로그에도 남긴다(테스트 때 왜 못 들어왔는지 알 수 있게).
            Debug.Log($"[LocalMulti] 접속 {conn.connectionId} 거절: {reason}");
            conn.Send(new Msg.JoinReply { Accepted = false, Reason = reason });
            conn.isAuthenticated = false;
            StartCoroutine(DisconnectLater(conn));
        }

        private void Accept(NetworkConnectionToClient conn, string nickname, long accountId)
        {
            var info = new LocalPlayerInfo { Nickname = UniqueNickname(nickname), Slot = FreeSlot(), AccountId = accountId };
            info.Color = PickColor(info);
            conn.authenticationData = info;
            _tablesReady.Remove(conn);
            // 섬 세이브의 플레이어 칸 이름. 월드는 방장 계정 것이라 방장은 늘 "owner", 참가자는 참가표로 확인한 계정. 손님은 저장하지 않는다.
            HostPlayers.SetSaveKey(conn.connectionId, conn is LocalConnectionToClient ? HostPlayers.OwnerKey : HostPlayers.AccountKey(accountId));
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

        private IEnumerator JoinWhenIslandBuilt(NetworkConnectionToClient conn, Msg.JoinRequest msg)
        {
            while (ProjectCE.Core.IslandLoadProgress.Building) yield return null;
            _verifying.Remove(conn.connectionId);
            // 기다리는 동안 참가자가 나갔으면 할 일이 없다.
            if (!NetworkServer.active || !NetworkServer.connections.ContainsKey(conn.connectionId)) yield break;
            OnJoinRequest(conn, msg);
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

        // 쓰던 색이 비어 있으면 그 색, 아니면 앞에서부터 남은 색. 로비 계정이 없는 손님은 닉네임으로 알아본다.
        private int PickColor(LocalPlayerInfo info)
        {
            var used = new HashSet<int>();
            foreach (var p in Players()) used.Add(p.Color);
            string key = info.AccountId != 0 ? "#" + info.AccountId : info.Nickname;
            if (!_lastColors.TryGetValue(key, out int color) || used.Contains(color))
            {
                color = 0;
                while (used.Contains(color)) color++;
            }
            _lastColors[key] = color;
            return color;
        }

        // ---- 참가자 (방장 자신의 로컬 접속도 이 길로 온다) ----

        public override void OnStartClient()
        {
            NetworkClient.RegisterHandler<Msg.JoinReply>(OnJoinReply, false);
            NetworkClient.RegisterHandler<TableMsg.UseTables>(OnUseTables, false);
        }

        public override void OnStopClient()
        {
            NetworkClient.UnregisterHandler<Msg.JoinReply>();
            NetworkClient.UnregisterHandler<TableMsg.UseTables>();
        }

        public override void OnClientAuthenticate() => SendJoinRequest();

        private static void SendJoinRequest()
        {
            NetworkClient.Send(new Msg.JoinRequest
            {
                Nickname = LocalSession.Nickname,
                Protocol = Protocol,
                GenVersion = IslandMapGenerator.GenVersion,
                Ticket = LocalSession.JoinTicket,
            });
        }

        // 방장과 같은 표를 받아 다시 요청한다. 섬 씬이 열리기 전이라 섬의 모든 기능이 처음부터 방장과 같은 숫자를 읽는다.
        private async void OnUseTables(TableMsg.UseTables msg)
        {
            var connection = NetworkClient.connection;
            string problem = null;
            try
            {
                await GameTableSync.UseVersionAsync(LobbyApi.Current, msg.Version);
            }
            catch (System.Exception e)
            {
                problem = e.Message;
            }

            // 받는 동안 접속이 끊겼거나 다른 접속으로 바뀌었으면 아무것도 하지 않는다.
            if (this == null || !NetworkClient.isConnected || NetworkClient.connection != connection) return;
            if (problem != null)
            {
                Debug.LogWarning($"[LocalMulti] 방장의 수치표(버전 {msg.Version})를 쓰지 못했습니다: {problem}");
                LocalSession.LastMessage = "방장과 같은 수치표를 받지 못했어요. 잠시 뒤 다시 참가해 주세요.";
                ClientReject();
                return;
            }

            NetworkClient.Send(new TableMsg.TablesReady { Version = GameTables.Version });
            SendJoinRequest();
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
