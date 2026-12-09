using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEngine;
using Msg = ProjectCE.Features.HostAuthority.HostAuthorityMessages;

namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 방장 PC: 참가자 요청을 받아 판정하고 결과를 돌려준다.
    /// 판정 자체는 Rules의 순수 함수가 하고, 여기서는 메시지를 풀고·적용하고·답하는 일만 한다.
    /// </summary>
    public static class HostAuthorityServer
    {
        /// <summary>버린 물건이 날아갈 수 있는 최대 속도(m/s). 지금 버리기는 약 3m/s.</summary>
        private const float MaxDropSpeed = 10f;

        internal static void Register()
        {
            NetworkServer.ReplaceHandler<Msg.BagReport>(OnBagReport);
            NetworkServer.ReplaceHandler<Msg.DropRequest>(OnDropRequest);
        }

        private static void OnBagReport(NetworkConnectionToClient conn, Msg.BagReport msg)
        {
            var player = HostPlayers.GetOrCreate(conn.connectionId);
            if (player == null) return; // 섬이 아직 안 열려 가방 규칙을 모른다. 참가자가 다음 변화 때 다시 보낸다.
            Unexplained.Clear();
            if (!player.AcceptReport(msg.AppliedRequest, msg.Types, msg.Counts, Time.unscaledTime, Unexplained))
            {
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 가방 보고를 받지 않음 (적용한 요청 {msg.AppliedRequest} < 방장이 답한 요청 {player.LastAnswered}, 또는 칸 수·개수가 맞지 않음)");
                return;
            }
            // 지금은 관찰만: 아직 방장 허락으로 안 바꾼 길(채집·제작·물 뜨기 등)도 여기 잡힌다. 막는 건 길을 다 바꾼 뒤.
            foreach (var (type, amount) in Unexplained)
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 방장이 모르는 증가: {type} +{amount}");
        }

        private static readonly List<(ResourceType Type, int Amount)> Unexplained = new List<(ResourceType Type, int Amount)>();

        /// <summary>
        /// 다른 동기화(줍기·상자·장작 등)가 쓰는 거리 판정. 그 접속의 아바타와 target 사이가 reach 안이면 true.
        /// 아바타가 아직 없으면(접속 직후) 보지 않고 허락한다. 거절이면 이유를 남긴다.
        /// </summary>
        public static bool InReach(NetworkConnectionToClient conn, Vector3 target, float reach, string what)
        {
            if (conn == null || conn.identity == null) return true;
            float distance = Vector3.Distance(conn.identity.transform.position, target);
            var verdict = ReachRule.Check(distance, reach);
            if (!verdict.Ok)
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} {what} 거절: {verdict.Reason} ({distance:0.0}m > {reach}m)");
            return verdict.Ok;
        }

        /// <summary>방장이 허락해서 그 사람 가방에 들어갈 것을 장부에 적는다. 다음 가방 보고에서 이만큼의 증가는 정상으로 본다.</summary>
        public static void Granted(NetworkConnectionToClient conn, ResourceType type, int amount)
        {
            if (conn == null || amount <= 0) return;
            HostPlayers.GetOrCreate(conn.connectionId)?.Grant(type, amount, Time.unscaledTime);
        }

        private static void OnDropRequest(NetworkConnectionToClient conn, Msg.DropRequest msg)
        {
            var player = HostPlayers.GetOrCreate(conn.connectionId);
            // 같은 요청을 두 번 받으면(재전송·조작) 무시한다. 처음 받은 것에는 이미 답했다.
            if (player != null && !player.TryBegin(msg.RequestId)) return;

            var verdict = CheckDrop(conn, player, msg);
            var result = new Msg.DropResult { RequestId = msg.RequestId, Accepted = verdict.Ok, Reason = verdict.Reason, Slot = msg.Slot };
            if (verdict.Ok)
            {
                var type = player.Bag.TypeAt(msg.Slot);
                int taken = DropRule.Apply(player, msg.Slot, msg.Amount);
                // 방장이 만든다. 팀장님 동기화(GroundItem.Spawned → ItemSpawned)가 모두에게 퍼뜨린다.
                GroundItem.Spawn(type, taken, msg.Position, msg.Velocity);
                result.Type = (int)type;
                result.Amount = taken;
            }
            else
            {
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 버리기 거절: {verdict.Reason} (칸 {msg.Slot}, {msg.Amount}개)");
            }
            conn.Send(result);
        }

        private static Verdict CheckDrop(NetworkConnectionToClient conn, HostPlayer player, Msg.DropRequest msg)
        {
            if (!Finite(msg.Position) || !Finite(msg.Velocity) || msg.Velocity.magnitude > MaxDropSpeed)
                return Verdict.Deny(RejectReasons.BadValue);
            // 방장이 아는 그 사람 위치 = 그 접속의 아바타. 아바타가 없으면(접속 직후) 거리는 보지 않는다.
            float distance = conn.identity != null ? Vector3.Distance(msg.Position, conn.identity.transform.position) : 0f;
            return DropRule.Check(player, msg.Slot, msg.Amount, distance);
        }

        private static bool Finite(Vector3 v) =>
            !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));
    }
}
