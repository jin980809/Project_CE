using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using ProjectCE.Features.Inventory;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 모닥불 꼬치(고기 굽기)와 그릇(물 끓이기·증류)을 방장 기준으로 맞춘다(12-08). 모닥불 설치·연료는 LocalBuildSync.
    ///
    /// 올리기: 재료를 가방에서 먼저 빼고 방장에게 부탁한다 → 방장이 자리가 있으면 올리고, 없으면 재료를 돌려보낸다.
    /// 꺼내기: 방장에게 부탁한다 → 방장이 다 익은 것이 아직 있으면 빼서 부탁한 사람 가방에 보낸다. 누가 올린 것이든 아무나 꺼낼 수 있다.
    /// 방장은 바뀔 때마다, 그리고 1초마다 꼬치·그릇 상태를 모두에게 보낸다(그 사이 익는 것은 각자 화면에서 계속 익음).
    /// 방장도 같은 길(자기 자신에게 부탁)로 올리고 꺼내서 두 사람이 동시에 꺼내도 한 사람만 가져간다(보관 상자와 같은 방식).
    /// 모닥불 번호는 LocalBuildSync의 것을 쓴다.
    /// </summary>
    public sealed class LocalCampSync : MonoBehaviour, ICampCookingNet
    {
        private const float StateInterval = 1f;
        private const byte Put = 0, StartPot = 1, TakeMeat = 2, TakePot = 3;

        public static LocalCampSync Instance { get; private set; }

        private IslandField _field;
        private float _nextState;
        private readonly HashSet<Camp> _dirty = new HashSet<Camp>();

        private void Awake()
        {
            Instance = this;
            Camp.Net = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (ReferenceEquals(Camp.Net, this)) Camp.Net = null;
        }

        private IslandField Field => _field != null ? _field : _field = FindFirstObjectByType<IslandField>();

        private void Update()
        {
            if (!NetworkServer.active || Field == null) return;
            if (Time.unscaledTime >= _nextState)
            {
                _nextState = Time.unscaledTime + StateInterval;
                foreach (var camp in Field.Camps) _dirty.Add(camp);
            }
            if (_dirty.Count == 0) return;
            foreach (var camp in _dirty)
            {
                long id = IdOf(camp);
                if (id != 0) NetworkServer.SendToReady(StateMessage(id, camp));
            }
            _dirty.Clear();
        }

        // ================= 이 PC → 방장 =================

        public void RequestPut(Camp camp, Camp.Item from) =>
            Send(camp, Put, from == Camp.Item.Fish ? (byte)2 : from == Camp.Item.SmallMeat ? (byte)1 : (byte)0,
                () => camp.Refund(from == Camp.Item.Fish ? ResourceType.Fish : from == Camp.Item.SmallMeat ? ResourceType.SmallMeat : ResourceType.Meat, 1));

        public void RequestPot(Camp camp, byte kind) =>
            Send(camp, StartPot, kind, () =>
            {
                if (Camp.TryPotInput(kind, out var input)) camp.Refund(input.Type, input.Amount);
            });

        public void RequestTakeMeat(Camp camp, int slot) => Send(camp, TakeMeat, (byte)slot, null);

        public void RequestTakePot(Camp camp) => Send(camp, TakePot, 0, null);

        // 아직 번호가 없는 모닥불(놓은 지 0.2초 안)이거나 연결이 끊겼으면 부탁하지 못한다. 뺀 재료는 돌려준다.
        private void Send(Camp camp, byte action, byte arg, System.Action undo)
        {
            long id = IdOf(camp);
            if (id == 0 || !NetworkClient.isConnected)
            {
                undo?.Invoke();
                return;
            }
            // 재료를 뺀 가방을 부탁보다 먼저 보고한다(방장이 재료가 진짜 빠졌는지 본다).
            HostAuthority.HostAuthorityClient.FlushReport();
            NetworkClient.Send(new Msg.CampRequest { Id = id, Action = action, Arg = arg });
        }

        private static long IdOf(Camp camp) =>
            camp != null && LocalBuildSync.Instance != null ? LocalBuildSync.Instance.FireId(camp.Source) : 0;

        private static Camp Find(long id)
        {
            var sync = Instance;
            if (sync == null || sync.Field == null || LocalBuildSync.Instance == null) return null;
            var fire = LocalBuildSync.Instance.FindFire(id);
            if (fire == null) return null;
            foreach (var camp in sync.Field.Camps)
                if (camp.Source == fire) return camp;
            return null;
        }

        private static Msg.CampCook StateMessage(long id, Camp camp) => new Msg.CampCook
        {
            Id = id,
            Kind0 = camp.SpitKind(0), Kind1 = camp.SpitKind(1), Kind2 = camp.SpitKind(2),
            Heat0 = camp.SpitHeat(0), Heat1 = camp.SpitHeat(1), Heat2 = camp.SpitHeat(2),
            Pot = camp.PotKind, PotHeat = camp.PotHeat,
        };

        // ================= 방장 =================

        public static void RegisterServerHandlers()
        {
            NetworkServer.ReplaceHandler<Msg.CampRequest>(OnServerRequest);
        }

        private static void OnServerRequest(NetworkConnectionToClient conn, Msg.CampRequest msg)
        {
            var camp = Find(msg.Id);
            // 방장 판정: 모닥불에 손이 닿는지. 멀면 올리려던 재료는 돌려보내고, 꺼내기는 하지 않는다.
            bool near = camp == null || HostAuthority.HostAuthorityServer.AllowCamp(conn, camp.Fire);
            switch (msg.Action)
            {
                case Put:
                    if (msg.Arg > 2) break;
                    var raw = msg.Arg == 2 ? Camp.Item.Fish : msg.Arg == 1 ? Camp.Item.SmallMeat : Camp.Item.Meat;
                    // 없는 재료로 부탁했으면(조작) 올리지도 돌려주지도 않는다.
                    if (!HostAuthority.HostAuthorityServer.AllowSpend(conn, msg.Arg == 2 ? ResourceType.Fish : msg.Arg == 1 ? ResourceType.SmallMeat : ResourceType.Meat, 1, "모닥불에 올리기")) return;
                    if (near && camp != null && camp.HostPut(raw)) break;
                    Give(conn, new Msg.CampGive { Id = msg.Id, Action = Put, Type = (int)(msg.Arg == 2 ? ResourceType.Fish : msg.Arg == 1 ? ResourceType.SmallMeat : ResourceType.Meat), Amount = 1 });
                    return;
                case StartPot:
                    if (!Camp.TryPotInput(msg.Arg, out var water)) return;
                    if (!HostAuthority.HostAuthorityServer.AllowSpend(conn, water.Type, water.Amount, "그릇 올리기")) return;
                    if (near && camp != null && camp.HostStartPot(msg.Arg)) break;
                    Give(conn, new Msg.CampGive { Id = msg.Id, Action = StartPot, Type = (int)water.Type, Amount = water.Amount });
                    return;
                case TakeMeat:
                    if (!near || camp == null || !camp.HostTakeMeat(msg.Arg, out var got)) return;
                    Give(conn, new Msg.CampGive { Id = msg.Id, Action = TakeMeat, Type = (int)got, Amount = 1 });
                    break;
                case TakePot:
                    byte kind = near && camp != null ? camp.HostTakePot() : (byte)0;
                    if (kind == 0) return;
                    Give(conn, new Msg.CampGive { Id = msg.Id, Action = TakePot, Arg = kind });
                    break;
                default:
                    return;
            }
            // 바뀐 꼬치·그릇을 바로 모두에게.
            NetworkServer.SendToReady(StateMessage(msg.Id, camp));
        }

        // 그 사람에게 보내고, 가방에 들어갈 것을 방장 장부에 적는다(방장이 모르는 증가로 찍히지 않게).
        private static void Give(NetworkConnectionToClient conn, Msg.CampGive give)
        {
            if (give.Action == TakePot)
            {
                if (give.Arg == 1) HostAuthority.HostAuthorityServer.Granted(conn, ResourceType.BoiledWater, 1);
                else if (give.Arg == 3) HostAuthority.HostAuthorityServer.Granted(conn, ResourceType.ShellBoiledWater, 1);
                else if (give.Arg == 4) HostAuthority.HostAuthorityServer.Granted(conn, ResourceType.BottleBoiledWater, 1);
                else
                {
                    HostAuthority.HostAuthorityServer.Granted(conn, ResourceType.PureWater, 1);
                    HostAuthority.HostAuthorityServer.Granted(conn, ResourceType.Bowl, 1);
                    HostAuthority.HostAuthorityServer.Granted(conn, ResourceType.Salt, 1);
                }
            }
            else HostAuthority.HostAuthorityServer.Granted(conn, (ResourceType)give.Type, give.Amount);
            conn.Send(give);
        }

        // ================= 모두 =================

        public static void RegisterClientHandlers()
        {
            NetworkClient.ReplaceHandler<Msg.CampCook>(msg =>
            {
                // 방장 모닥불은 이미 그 상태다.
                if (NetworkServer.active) return;
                var camp = Find(msg.Id);
                if (camp == null) return;
                camp.ApplySpit(0, msg.Kind0, msg.Heat0);
                camp.ApplySpit(1, msg.Kind1, msg.Heat1);
                camp.ApplySpit(2, msg.Kind2, msg.Heat2);
                camp.ApplyPot(msg.Pot, msg.PotHeat);
            });
            // 방장도 자기 몫은 이 메시지로 받는다.
            NetworkClient.ReplaceHandler<Msg.CampGive>(msg =>
            {
                var camp = Find(msg.Id);
                if (camp == null)
                {
                    // 그사이 모닥불이 사라졌으면 받을 것만 가방에 넣는다(물건이 사라지지 않게).
                    if (msg.Action != TakePot) StorageChest.GiveToLocal((ResourceType)msg.Type, msg.Amount);
                    return;
                }
                switch (msg.Action)
                {
                    case TakeMeat: camp.GiveMeat((ResourceType)msg.Type); break;
                    case TakePot: camp.GivePot(msg.Arg); break;
                    default: camp.Refund((ResourceType)msg.Type, msg.Amount); break;
                }
            });
        }
    }
}
