using System.Collections.Generic;
using Mirror;
using ProjectCE.Features.Hunting;
using ProjectCE.Features.Inventory;
using ProjectCE.Core;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;

namespace ProjectCE.Features.LocalMulti
{
    public sealed partial class LocalBuildSync
    {
        readonly Dictionary<long, FieldRaft> _rafts = new Dictionary<long, FieldRaft>();
        readonly HashSet<long> _drivenRafts = new HashSet<long>();
        readonly Dictionary<long, Vector3> _pendingSails = new Dictionary<long, Vector3>();
        IslandField _waterField;
        IslandField WaterField => _waterField != null ? _waterField : _waterField = FindFirstObjectByType<IslandField>();

        void PollRafts()
        {
            foreach (var raft in FieldRaft.All)
            {
                if (raft == null) continue;
                if (raft.NetId == 0)
                {
                    raft.NetId = NewId();
                    _rafts[raft.NetId] = raft;
                    if (Online) NetworkClient.Send(RaftMessage(raft));
                }

                if (Online && raft.IsControlledLocally)
                {
                    _drivenRafts.Add(raft.NetId);
                    NetworkClient.Send(RaftPose(raft, true));
                }
                else if (Online && _drivenRafts.Remove(raft.NetId))
                    NetworkClient.Send(RaftPose(raft, false));
            }
            _gone.Clear();
            foreach (var pair in _rafts)
            {
                if (pair.Value == null || !pair.Value.gameObject.activeInHierarchy)
                {
                    _gone.Add(pair.Key);
                    continue;
                }
                var raft = pair.Value;
                if (NetworkServer.active && raft.Driver >= 0 && !DriverConnected(raft.Driver))
                {
                    raft.Driver = -1;
                    NetworkServer.SendToReady(RaftPose(raft, false));
                }
            }
            foreach (var id in _gone)
            {
                _rafts.Remove(id);
                _drivenRafts.Remove(id);
                if (NetworkServer.active) NetworkServer.SendToReady(new Msg.RaftRemoved { Id = id });
            }
        }

        static bool DriverConnected(int slot)
        {
            foreach (var conn in NetworkServer.connections.Values)
                if (LocalWorldSync.SlotOf(conn) == slot) return true;
            return false;
        }

        static Msg.RaftBuilt RaftMessage(FieldRaft raft) => new Msg.RaftBuilt
        {
            Id = raft.NetId, Position = raft.NetPose.position, Rotation = raft.NetPose.rotation, Driver = raft.Driver, HasSail = raft.HasSail,
        };

        static Msg.RaftMotion RaftPose(FieldRaft raft, bool driving) => new Msg.RaftMotion
        {
            Id = raft.NetId, Driver = raft.Driver, Position = raft.NetPose.position,
            Yaw = raft.NetPose.rotation.eulerAngles.y, Driving = driving,
        };

        void SendRaftSnapshot(NetworkConnectionToClient conn)
        {
            foreach (var raft in _rafts.Values)
                if (raft != null) conn.Send(RaftMessage(raft));
        }

        void ApplyRaftBuilt(Msg.RaftBuilt message)
        {
            if (_rafts.ContainsKey(message.Id)) return;
            var raft = FieldRaft.Build(message.Position, message.Rotation, message.HasSail);
            raft.NetId = message.Id;
            raft.Driver = message.Driver;
            _rafts.Add(message.Id, raft);
        }

        void ApplyRaftMotion(Msg.RaftMotion message)
        {
            if (!_rafts.TryGetValue(message.Id, out var raft) || raft == null) return;
            raft.Driver = message.Driver;
            // 내가 몬 자리는 내 화면이 더 새것이다. 막 내린 뒤 늦게 온 옛 자리로도 되돌리지 않는다.
            if (message.Driver == LocalSession.Slot) return;
            if (message.Driver != LocalSession.Slot && message.Driving) raft.IsControlledLocally = false;
            // 방장 PC의 자리는 요청을 받을 때(RegisterRaftServerHandlers) 이미 정했다.
            if (!NetworkServer.active) raft.Follow(message.Position, Quaternion.Euler(0f, message.Yaw, 0f));
        }

        void RemoveRaft(long id)
        {
            if (_rafts.TryGetValue(id, out var raft) && raft != null) raft.Clear();
            _rafts.Remove(id);
            _drivenRafts.Remove(id);
        }

        static void RegisterRaftServerHandlers()
        {
            NetworkServer.ReplaceHandler<Msg.RaftBuilt>((conn, message) =>
            {
                var sync = Instance;
                bool local = conn is LocalConnectionToClient;
                if (sync == null || !CanPlace(conn, message.Position, "뗏목 놓기")
                    || (!local && (sync.WaterField == null
                        || !sync.WaterField.CheckRaftWater(message.Position, message.Rotation, null, out _))))
                {
                    conn.Send(new Msg.RaftRemoved { Id = message.Id });
                    return;
                }
                message.From = LocalWorldSync.SlotOf(conn);
                message.Driver = -1;
                message.HasSail = false;
                Instance.ApplyRaftBuilt(message);
                NetworkServer.SendToReady(message);
            });
            NetworkServer.ReplaceHandler<Msg.RaftSail>((conn, message) =>
            {
                message.Requester = LocalWorldSync.SlotOf(conn);
                message.Accepted = false;
                if (Instance != null && Instance._rafts.TryGetValue(message.Id, out var raft) && raft != null
                    && !raft.HasSail && !raft.Occupied && CanPlace(conn, raft.MastPosition, "뗏목 돛 설치"))
                {
                    raft.ApplySail();
                    message.Accepted = true;
                    NetworkServer.SendToReady(message);
                }
                else conn.Send(message);
            });
            NetworkServer.ReplaceHandler<Msg.RaftMotion>((conn, message) =>
            {
                if (Instance == null || !Instance._rafts.TryGetValue(message.Id, out var raft) || raft == null) return;
                int slot = LocalWorldSync.SlotOf(conn);
                if (slot < 0 || float.IsNaN(message.Yaw) || float.IsInfinity(message.Yaw)) return;
                if (raft.Driver >= 0 && raft.Driver != slot)
                {
                    conn.Send(RaftPose(raft, true));
                    return;
                }
                if (!message.Driving && raft.Driver != slot) return;
                Vector3 delta = message.Position - raft.NetPose.position;
                float distance = delta.sqrMagnitude;
                if (!(distance <= 4f)) return;
                if (raft.Driver < 0 && !(conn is LocalConnectionToClient))
                {
                    var rider = HostAuthority.HostAuthorityServer.PositionOf(conn);
                    if (!rider.HasValue || (rider.Value - raft.Seat).sqrMagnitude > 16f) return;
                }
                if (!(conn is LocalConnectionToClient) && Instance.WaterField != null
                    && !Instance.WaterField.CheckRaftWater(message.Position, Quaternion.Euler(0f, message.Yaw, 0f), raft, out _))
                {
                    if (!message.Driving) raft.Driver = -1;
                    var state = RaftPose(raft, raft.Driver >= 0);
                    state.Driver = -1;
                    conn.Send(state);
                    return;
                }
                raft.Driver = message.Driving ? slot : -1;
                // 방장이 직접 모는 뗏목은 이미 제자리에 있다. 이 소식은 한 프레임 늦게 돌아오므로 적용하면
                // .2초마다 뒤로 당겨져 덜덜 떨렸다(12-15 사용자).
                if (!(conn is LocalConnectionToClient)) raft.Follow(message.Position, Quaternion.Euler(0f, message.Yaw, 0f));
                message.Driver = raft.Driver;
                NetworkServer.SendToReady(message);
            });
        }

        void ApplySailResult(Msg.RaftSail message)
        {
            _rafts.TryGetValue(message.Id, out var raft);
            if (message.Accepted && raft != null) raft.ApplySail();
            if (!Mine(message.Requester) || !_pendingSails.TryGetValue(message.Id, out var at)) return;
            _pendingSails.Remove(message.Id);
            if (raft != null) raft.SailPending = false;
            if (message.Accepted) return;
            var bag = HostAuthority.HostAuthorityClient.Bag;
            if (bag == null || bag.Add(ResourceType.RaftSailKit, 1) < 1)
                GroundItem.Spawn(ResourceType.RaftSailKit, 1, at + Vector3.up * .1f, Vector3.zero);
        }

        static void RegisterRaftClientHandlers()
        {
            FieldRaft.RequestNetworkSail = raft =>
            {
                if (!Online || Instance == null || raft.NetId == 0) return false;
                if (Instance._pendingSails.ContainsKey(raft.NetId)) return true;
                Instance._pendingSails.Add(raft.NetId, raft.MastPosition);
                raft.SailPending = true;
                NetworkClient.Send(new Msg.RaftSail { Id = raft.NetId });
                return true;
            };
            NetworkClient.ReplaceHandler<Msg.RaftSail>(message => Instance?.ApplySailResult(message));
            NetworkClient.ReplaceHandler<Msg.RaftBuilt>(message =>
            {
                if (!Mine(message.From)) Instance?.ApplyRaftBuilt(message);
            });
            NetworkClient.ReplaceHandler<Msg.RaftMotion>(message => Instance?.ApplyRaftMotion(message));
            NetworkClient.ReplaceHandler<Msg.RaftRemoved>(message => Instance?.RemoveRaft(message.Id));
        }
    }
}
