using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.Farming;
using ProjectCE.Features.HostAuthority;
using ProjectCE.Features.Hunting;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 농사·목축 동기화(12-29). 밭·들작물·먹이통은 방장만 바꾸고, 바뀐 것을 통째로 모두에게 보낸다.
    /// 자란 정도는 시계로 각자 셈하므로 물 주기·심기처럼 바뀔 때만 보내면 된다.
    /// 가축의 위치는 다른 동물처럼 LocalWildlifeSync가 보내고, 여기서는 가축인지와 크기만 보낸다.
    /// </summary>
    public sealed class LocalFarmSync : MonoBehaviour
    {
        // 동물이 아직 안 만들어진 참가자는 이 간격(초)으로 이만큼 다시 붙여 본다.
        private const float RetryEvery = .5f;
        private const int Retries = 60;

        private struct Waiting
        {
            public Msg.LivestockChanged State;
            public int Tries;
        }

        public static LocalFarmSync Instance { get; private set; }

        private readonly List<Waiting> _waiting = new List<Waiting>();
        private IslandField _field;
        private bool _host;
        private float _nextRetry;

        private void Awake()
        {
            Instance = this;
            _host = NetworkServer.active;
            _field = FindFirstObjectByType<IslandField>(FindObjectsInactive.Include);
            if (_host)
            {
                FarmField.Changed += SendChanged;
                FarmField.Removed += SendGone;
                FarmField.Worked += SendMyWork;
                if (_field != null) _field.LivestockChanged += SendLivestock;
                return;
            }
            FarmField.RemoteGate = SendAsk;
            // 방장 것을 받기 전에 이 PC가 스스로 둔 들작물이 있으면 치운다.
            for (int i = FarmThing.All.Count - 1; i >= 0; i--) FarmField.Hide(FarmThing.All[i].Id);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            FarmField.Changed -= SendChanged;
            FarmField.Removed -= SendGone;
            FarmField.Worked -= SendMyWork;
            if (_field != null) _field.LivestockChanged -= SendLivestock;
            if (!_host) FarmField.RemoteGate = null;
        }

        private void Update()
        {
            if (_waiting.Count == 0 || Time.unscaledTime < _nextRetry) return;
            _nextRetry = Time.unscaledTime + RetryEvery;
            for (int i = 0; i < _waiting.Count; i++)
            {
                var w = _waiting[i];
                if (Attach(w.State) || ++w.Tries >= Retries) _waiting.RemoveAt(i--);
                else _waiting[i] = w;
            }
        }

        private bool Attach(Msg.LivestockChanged msg) => _field != null && _field.ApplyLivestock(msg.Id, msg.Size, msg.Tame);

        // ================= 방장 =================

        private static Msg.FarmChanged Message(FarmState s) => new Msg.FarmChanged
        {
            Id = s.Id, Kind = (byte)s.Kind, Position = s.Position, Yaw = s.Yaw,
            Item = s.Item.HasValue ? (int)s.Item.Value : -1,
            Grown = s.Grown, Since = s.Since, WetUntil = s.WetUntil, Pure = s.Pure, Count = s.Count,
        };

        private static void SendChanged(FarmState state) => NetworkServer.SendToReady(Message(state));

        private static void SendGone(long id) => NetworkServer.SendToReady(new Msg.FarmGone { Id = id });

        private static void SendMyWork(FarmOp op, Vector3 at) => SendWork(op, at, null);

        // 한 사람(worker)은 자기 화면에서 이미 보았으므로 빼고 보낸다. 방장 자신도 마찬가지다.
        private static void SendWork(FarmOp op, Vector3 at, NetworkConnectionToClient worker)
        {
            foreach (var conn in NetworkServer.connections.Values)
                if (conn != worker && conn != NetworkServer.localConnection && conn.isReady) conn.Send(new Msg.FarmWorked { Op = (byte)op, Position = at });
        }

        private static void SendLivestock(long id, float size, bool tame) =>
            NetworkServer.SendToReady(new Msg.LivestockChanged { Id = id, Size = size, Tame = tame });

        /// <summary>방장: 늦게 들어온 사람에게 지금 있는 것을 모두 보낸다.</summary>
        public void SendSnapshot(NetworkConnectionToClient conn)
        {
            foreach (var thing in FarmThing.All) conn.Send(Message(thing.State));
            if (_field != null) _field.CollectLivestock((id, size, tame) => conn.Send(new Msg.LivestockChanged { Id = id, Size = size, Tame = tame }));
        }

        public static void RegisterServerHandlers() => NetworkServer.ReplaceHandler<Msg.FarmAsk>(OnAsk);

        private static void OnAsk(NetworkConnectionToClient conn, Msg.FarmAsk msg)
        {
            var request = new FarmRequest { Op = (FarmOp)msg.Op, Id = msg.Id, Item = (ResourceType)msg.Item, Position = msg.Position, Yaw = msg.Yaw };
            if (request.Op == FarmOp.PlaceTrough) request.Item = ResourceType.TroughKit;
            // 아이템이 진짜 빠지지 않았으면 돌려줄 것도 없다.
            if (request.Spends && !HostAuthorityServer.AllowSpend(conn, request.Item, 1, "농사"))
            {
                Deny(conn, request, false, null);
                return;
            }
            if (request.Id != 0 && FarmThing.Find(request.Id) is FarmThing thing) request.Position = thing.Position;
            string reason = float.IsNaN(request.Yaw) || float.IsInfinity(request.Yaw) || !HostAuthorityServer.AllowPlace(conn, request.Position, "농사") ? "너무 멀어요"
                : request.Op is FarmOp.Till or FarmOp.Untill && !HostAuthorityServer.HasItem(conn, ResourceType.Hoe) ? "괭이가 필요해요"
                : request.Op == FarmOp.Catch && !HostAuthorityServer.HasItem(conn, ResourceType.Lasso) ? "올가미가 필요해요"
                : FarmField.Do(request);
            if (reason != null)
            {
                Deny(conn, request, true, reason);
                return;
            }
            if (!FarmField.HasEffect(request.Op)) return;
            FarmField.ShowEffect(request.Op, request.Position);
            SendWork(request.Op, request.Position, conn);
        }

        private static void Deny(NetworkConnectionToClient conn, FarmRequest request, bool refund, string reason)
        {
            // 돌려받아 가방에 늘어나는 것은 정상이라고 장부에 적는다.
            if (refund && request.Spends) HostAuthorityServer.Granted(conn, request.Item, 1);
            conn.Send(new Msg.FarmDenied { Op = (byte)request.Op, Item = (int)request.Item, Refund = refund, Reason = reason });
        }

        // ================= 참가자 =================

        private static void SendAsk(FarmRequest request)
        {
            if (!NetworkClient.isConnected)
            {
                FarmField.Refund(request, FarmHands.Mine, null);
                return;
            }
            // 아이템을 뺀 가방을 부탁보다 먼저 보고한다(방장이 진짜 빠졌는지 본다).
            HostAuthorityClient.FlushReport();
            NetworkClient.Send(new Msg.FarmAsk
            {
                Op = (byte)request.Op, Id = request.Id, Item = (int)request.Item, Position = request.Position, Yaw = request.Yaw,
            });
        }

        public static void RegisterClientHandlers()
        {
            // 방장 자신에게도 오지만 방장은 이미 바꿔 두었다.
            NetworkClient.ReplaceHandler<Msg.FarmChanged>(msg =>
            {
                if (Instance == null || Instance._host) return;
                FarmField.Show(new FarmState
                {
                    Id = msg.Id, Kind = (FarmKind)msg.Kind, Position = msg.Position, Yaw = msg.Yaw,
                    Item = msg.Item < 0 ? (ResourceType?)null : (ResourceType)msg.Item,
                    Grown = msg.Grown, Since = msg.Since, WetUntil = msg.WetUntil, Pure = msg.Pure, Count = msg.Count,
                });
            });
            NetworkClient.ReplaceHandler<Msg.FarmGone>(msg =>
            {
                if (Instance != null && !Instance._host) FarmField.Hide(msg.Id);
            });
            NetworkClient.ReplaceHandler<Msg.LivestockChanged>(msg =>
            {
                if (Instance == null || Instance._host) return;
                Instance._waiting.RemoveAll(w => w.State.Id == msg.Id);
                if (!Instance.Attach(msg)) Instance._waiting.Add(new Waiting { State = msg });
            });
            NetworkClient.ReplaceHandler<Msg.FarmWorked>(msg =>
            {
                if (Instance != null && !Instance._host) FarmField.ShowEffect((FarmOp)msg.Op, msg.Position);
            });
            NetworkClient.ReplaceHandler<Msg.FarmDenied>(msg =>
            {
                var request = new FarmRequest { Op = (FarmOp)msg.Op, Item = (ResourceType)msg.Item };
                if (msg.Refund) FarmField.Refund(request, FarmHands.Mine, msg.Reason);
                else if (!string.IsNullOrEmpty(msg.Reason)) ProjectCE.Shared.UI.GameNotice.Post(msg.Reason);
            });
        }
    }
}
