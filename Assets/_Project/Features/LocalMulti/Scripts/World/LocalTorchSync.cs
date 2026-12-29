using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 땅에 세운 횃불(PlacedTorch) 동기화(12-14). 사다리(LocalBuildSync)와 같은 방식이다.
    /// 0.2초마다 목록을 훑어 번호 없는 새것은 세운 것으로, 사라진 것은 뽑은 것으로 알린다. 다 타서 사라진 것은 각 PC가 스스로 치우므로 알리지 않는다.
    /// 남은 시간은 세울 때와 늦게 들어올 때 한 번 보내고, 그 뒤로는 각 PC가 센다.
    /// </summary>
    public sealed class LocalTorchSync : MonoBehaviour
    {
        private const float PollInterval = .2f;

        public static LocalTorchSync Instance { get; private set; }

        private readonly Dictionary<long, PlacedTorch> _torches = new Dictionary<long, PlacedTorch>();
        private readonly HashSet<long> _removedRemotely = new HashSet<long>();
        private readonly List<long> _gone = new List<long>();
        private long _nextId;
        private float _nextPoll;

        private void Awake()
        {
            Instance = this;
            _nextId = (long)Random.Range(0, 1 << 20) << 16;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + PollInterval;
            Poll();
        }

        private void Poll()
        {
            bool online = NetworkClient.isConnected;
            foreach (var torch in PlacedTorch.All)
            {
                if (torch == null || torch.NetId != 0) continue;
                torch.NetId = ((long)(LocalSession.Slot + 1) << 40) | (++_nextId & 0xFF_FFFF_FFFFL);
                _torches[torch.NetId] = torch;
                if (online) NetworkClient.Send(BuiltMessage(torch));
            }
            _gone.Clear();
            foreach (var pair in _torches)
                if (pair.Value == null) _gone.Add(pair.Key);
            foreach (var id in _gone)
            {
                // Unity 오브젝트는 없어졌어도 BurnedOut 값은 남아 있다.
                bool burned = _torches[id].BurnedOut;
                _torches.Remove(id);
                if (!_removedRemotely.Remove(id) && !burned && online) NetworkClient.Send(new Msg.TorchRemoved { Id = id });
            }
        }

        private static Msg.TorchBuilt BuiltMessage(PlacedTorch torch) => new Msg.TorchBuilt
        {
            Id = torch.NetId,
            Position = torch.transform.position,
            Rotation = torch.transform.rotation,
            Left = torch.Left,
        };

        private void ApplyBuilt(Msg.TorchBuilt msg)
        {
            if (_torches.ContainsKey(msg.Id)) return;
            var torch = PlacedTorch.Build(msg.Position, msg.Rotation, msg.Left);
            torch.NetId = msg.Id;
            _torches[msg.Id] = torch;
        }

        private void ApplyRemoved(long id)
        {
            if (!_torches.TryGetValue(id, out var torch) || torch == null) return;
            _removedRemotely.Add(id);
            torch.Remove();
        }

        /// <summary>방장: 늦게 들어온 사람에게 지금 서 있는 횃불을 보낸다.</summary>
        public void SendSnapshot(NetworkConnectionToClient conn)
        {
            Poll();
            foreach (var pair in _torches)
                if (pair.Value != null) conn.Send(BuiltMessage(pair.Value));
        }

        public static void RegisterServerHandlers()
        {
            NetworkServer.ReplaceHandler<Msg.TorchBuilt>((conn, msg) =>
            {
                if (float.IsNaN(msg.Left) || !HostAuthority.HostAuthorityServer.AllowPlace(conn, msg.Position, "횃불 세우기"))
                {
                    conn.Send(new Msg.TorchRemoved { Id = msg.Id, From = -1 });
                    return;
                }
                msg.From = LocalWorldSync.SlotOf(conn);
                NetworkServer.SendToReady(msg);
            });
            NetworkServer.ReplaceHandler<Msg.TorchRemoved>((conn, msg) =>
            {
                var torch = Instance != null && Instance._torches.TryGetValue(msg.Id, out var t) ? t : null;
                // 방장 섬에 이미 없으면(다 탔거나 다른 사람이 먼저 뽑음) 퍼뜨릴 것이 없다. 방장 자신이 뽑은 것은 이미 없는 것이 맞다.
                if (!(conn is LocalConnectionToClient))
                {
                    if (torch == null || !HostAuthority.HostAuthorityServer.InReach(conn, torch.transform.position, HostAuthority.ReachRule.Remove, "횃불 뽑기")) return;
                    // 뽑은 사람 가방에 횃불이 늘어나는 것은 정상이다.
                    // 남은 시간은 PC마다 따로 세어 조금 다를 수 있어 넉넉하게 적는다.
                    HostAuthority.HostAuthorityServer.Granted(conn, ResourceType.Torch, 1, Mathf.CeilToInt(torch.Left) + 3);
                }
                msg.From = LocalWorldSync.SlotOf(conn);
                NetworkServer.SendToReady(msg);
            });
        }

        public static void RegisterClientHandlers()
        {
            NetworkClient.ReplaceHandler<Msg.TorchBuilt>(msg => { if (msg.From != LocalSession.Slot) Instance?.ApplyBuilt(msg); });
            NetworkClient.ReplaceHandler<Msg.TorchRemoved>(msg => { if (msg.From != LocalSession.Slot) Instance?.ApplyRemoved(msg.Id); });
        }
    }
}
