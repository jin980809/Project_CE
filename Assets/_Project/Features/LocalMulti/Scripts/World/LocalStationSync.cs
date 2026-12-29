using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalStationMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 모닥불·증류기 칸(ProcessStation)을 방장 기준으로 맞추고, 증류기 설치·철거를 알린다(12-11 사용자 "동기화 같이 해줘").
    ///
    /// 칸: 보관 상자(LocalStorageSync)와 같은 길. 넣기는 가방에서 먼저 빼서 방장에게 보내고, 방장이 넣을 수 있는 만큼 넣고 나머지를 돌려보낸다.
    /// 꺼내기는 방장에게 부탁하고, 방장이 칸을 비워 받을 것을 부탁한 사람에게 보낸다. 방장도 같은 길(자기 자신에게 보내기)이라 순서가 하나다.
    /// 칸 내용이 바뀌면 방장이 모두에게 보내고, 시간은 각 PC가 이어서 센다(모닥불은 불이 붙어 있을 때만, 불 연료는 LocalBuildSync가 맞춤).
    /// 조금씩 어긋나는 것을 막으려고 방장이 ResyncInterval초마다 내용이 있는 칸을 다시 보낸다.
    ///
    /// 시설 번호: 모닥불은 LocalBuildSync의 모닥불 번호를 그대로 쓰고(같은 자리 불), 증류기는 놓은 PC가 번호를 붙인다.
    /// 판정(멀리서 넣기 등)은 HostAuthorityServer.InReach만 본다. 방장 가방 사본과 맞추는 검증은 저장·검증 담당이 이어서 한다.
    /// </summary>
    public sealed class LocalStationSync : MonoBehaviour, IProcessStationNet
    {
        private const float PollInterval = .2f;
        private const float ResyncInterval = 3f;
        private const float StationReach = 5f;

        public static LocalStationSync Instance { get; private set; }

        private readonly Dictionary<long, Distiller> _distillers = new Dictionary<long, Distiller>();
        private readonly HashSet<long> _removedRemotely = new HashSet<long>();
        private readonly List<long> _gone = new List<long>();
        private long _nextId;
        private float _nextPoll, _nextResync;

        private static bool Online => NetworkClient.isConnected;

        private void Awake()
        {
            Instance = this;
            ProcessStation.Net = this;
            _nextId = (long)Random.Range(0, 1 << 20) << 16;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (ReferenceEquals(ProcessStation.Net, this)) ProcessStation.Net = null;
        }

        private long NewId() => ((long)(LocalSession.Slot + 1) << 40) | (++_nextId & 0xFF_FFFF_FFFFL);

        private void Update()
        {
            if (Time.unscaledTime >= _nextPoll)
            {
                _nextPoll = Time.unscaledTime + PollInterval;
                PollFireIds();
                PollDistillers();
            }
            if (NetworkServer.active && Time.unscaledTime >= _nextResync)
            {
                _nextResync = Time.unscaledTime + ResyncInterval;
                foreach (var station in ProcessStation.All)
                    if (station != null && station.NetId != 0 && Used(station)) NetworkServer.SendToReady(ContentsMessage(station), Channels.Unreliable);
            }
        }

        // 모닥불 칸 번호 = 같은 자리 모닥불(FireSource)의 동기화 번호.
        private void PollFireIds()
        {
            var build = LocalBuildSync.Instance;
            if (build == null) return;
            foreach (var station in ProcessStation.All)
            {
                if (station == null || station.Kind != ProcessStation.NetKind.Campfire || station.NetId != 0) continue;
                FireSource best = null;
                float bestGap = 1.5f;
                foreach (var fire in FireSource.All)
                {
                    if (fire == null || !fire.Feedable) continue;
                    var d = fire.Position - station.Position;
                    d.y = 0f;
                    if (d.magnitude < bestGap) { bestGap = d.magnitude; best = fire; }
                }
                long id = build.FireId(best);
                if (id != 0) station.NetId = id;
            }
        }

        // ================= 증류기 설치·철거 (보관 상자와 같은 방식) =================

        private void PollDistillers()
        {
            foreach (var distiller in Distiller.All)
            {
                if (distiller == null || distiller.NetId != 0) continue;
                distiller.NetId = NewId();
                _distillers[distiller.NetId] = distiller;
                if (Online)
                    NetworkClient.Send(new Msg.DistillerBuilt { Id = distiller.NetId, Position = distiller.transform.position, Rotation = distiller.transform.rotation });
            }
            _gone.Clear();
            foreach (var pair in _distillers)
                if (pair.Value == null) _gone.Add(pair.Key);
            foreach (var id in _gone)
            {
                _distillers.Remove(id);
                if (!_removedRemotely.Remove(id) && Online) NetworkClient.Send(new Msg.DistillerRemoved { Id = id });
            }
        }

        private void ApplyBuilt(Msg.DistillerBuilt msg)
        {
            if (_distillers.ContainsKey(msg.Id)) return;
            var distiller = Distiller.Build(msg.Position, msg.Rotation);
            distiller.NetId = msg.Id;
            _distillers[msg.Id] = distiller;
        }

        private void ApplyRemoved(long id)
        {
            if (!_distillers.TryGetValue(id, out var distiller) || distiller == null) return;
            _removedRemotely.Add(id);
            distiller.RemoveSilently();
        }

        // ================= 칸 넣기·꺼내기 =================

        public void RequestPut(ProcessStation station, ResourceType type, int amount)
        {
            // 아직 번호가 없거나(놓은 지 0.2초 안) 연결이 끊겼으면 넣지 않고 돌려준다.
            if (station == null || station.NetId == 0 || !Online)
            {
                StorageChest.GiveToLocal(type, amount);
                return;
            }
            // 방장이 "방금 가방에서 빠졌는지" 볼 수 있게 부탁 바로 앞에 가방을 보고한다(같은 순서로 도착).
            HostAuthority.HostAuthorityClient.FlushReport();
            NetworkClient.Send(new Msg.StationPut { Kind = (byte)station.Kind, Id = station.NetId, Type = (int)type, Amount = amount });
        }

        public void RequestTake(ProcessStation station, int slot)
        {
            if (station == null || station.NetId == 0 || !Online) return;
            NetworkClient.Send(new Msg.StationTake { Kind = (byte)station.Kind, Id = station.NetId, Slot = slot });
        }

        public void RequestPot(ProcessStation station, CookingPot.Act act, int value)
        {
            if (station == null || station.NetId == 0 || !Online)
            {
                // 가방에서 먼저 뺀 것은 돌려준다.
                if (PotInput(act, value, out var cost)) StorageChest.GiveToLocal(cost.Type, cost.Amount);
                return;
            }
            HostAuthority.HostAuthorityClient.FlushReport();
            NetworkClient.Send(new Msg.PotRequest { Kind = (byte)station.Kind, Id = station.NetId, Act = (byte)act, Value = value });
        }

        // 이 일을 부탁하기 전에 가방에서 빼는 것.
        private static bool PotInput(CookingPot.Act act, int value, out ResourceCost cost)
        {
            cost = new ResourceCost((ResourceType)value, 1);
            return act == CookingPot.Act.Install && ResourceTypeNames.IsPot((ResourceType)value) || act == CookingPot.Act.Put && CookingPot.Accepts((ResourceType)value);
        }

        private static bool Used(ProcessStation station)
        {
            if (station.Pot != null && station.Pot.Now != CookingPot.Phase.None) return true;
            for (int i = 0; i < station.SlotCount; i++)
                if (!station.GetSlot(i).Empty) return true;
            return false;
        }

        public static Msg.StationContents ContentsMessage(ProcessStation station)
        {
            int n = station.SlotCount;
            var msg = new Msg.StationContents { Kind = (byte)station.Kind, Id = station.NetId, Types = new int[n], Counts = new int[n], Elapsed = new float[n] };
            for (int i = 0; i < n; i++)
            {
                var s = station.GetSlot(i);
                msg.Types[i] = (int)s.Type;
                msg.Counts[i] = s.Count;
                msg.Elapsed[i] = s.Elapsed;
            }
            if (station.Pot != null)
            {
                var pot = station.Pot.Read();
                msg.PotInstalled = pot.Installed;
                msg.PotSide = pot.Side;
                msg.PotItems = pot.Items;
                msg.PotElapsed = pot.Elapsed;
                msg.PotLeft = pot.Left;
                msg.PotKind = (int)pot.Kind;
            }
            return msg;
        }

        private static void ApplyContents(Msg.StationContents msg)
        {
            var station = ProcessStation.Find((ProcessStation.NetKind)msg.Kind, msg.Id);
            if (station == null || msg.Types == null || msg.Counts == null || msg.Elapsed == null) return;
            int n = Mathf.Min(station.SlotCount, Mathf.Min(msg.Types.Length, Mathf.Min(msg.Counts.Length, msg.Elapsed.Length)));
            for (int i = 0; i < n; i++) station.SetSlot(i, (ResourceType)msg.Types[i], msg.Counts[i], msg.Elapsed[i], i == n - 1);
            station.Pot?.Apply(new CookingPot.State
            {
                Installed = msg.PotInstalled, Side = msg.PotSide, Items = msg.PotItems, Elapsed = msg.PotElapsed, Left = msg.PotLeft, Kind = (ResourceType)msg.PotKind,
            });
        }

        // ================= 방장 =================

        public static void RegisterServerHandlers()
        {
            NetworkServer.ReplaceHandler<Msg.StationPut>(OnServerPut);
            NetworkServer.ReplaceHandler<Msg.StationTake>(OnServerTake);
            NetworkServer.ReplaceHandler<Msg.PotRequest>(OnServerPot);
            NetworkServer.ReplaceHandler<Msg.DistillerBuilt>((conn, msg) =>
            {
                if (!HostAuthority.HostAuthorityServer.AllowPlace(conn, msg.Position, "증류기 놓기")) { conn.Send(new Msg.DistillerRemoved { Id = msg.Id, From = -1 }); return; }
                msg.From = LocalWorldSync.SlotOf(conn);
                NetworkServer.SendToReady(msg);
            });
            // 철거를 방장이 판정하는 길(HostAuthorityClient.RequestRemove)에는 아직 증류기가 없어서 그대로 퍼뜨린다(검증 담당이 이어서 함).
            // 다만 손이 닿지 않는 곳의 증류기를 지웠다고 하면(멀리서 남의 것을 지우는 조작) 퍼뜨리지 않는다.
            NetworkServer.ReplaceHandler<Msg.DistillerRemoved>((conn, msg) =>
            {
                if (!(conn is LocalConnectionToClient) && Instance != null
                    && Instance._distillers.TryGetValue(msg.Id, out var distiller) && distiller != null
                    && !HostAuthority.HostAuthorityServer.InReach(conn, distiller.transform.position, HostAuthority.ReachRule.Remove, "증류기 철거"))
                    return;
                msg.From = LocalWorldSync.SlotOf(conn);
                NetworkServer.SendToReady(msg);
            });
        }

        private static void OnServerPut(NetworkConnectionToClient conn, Msg.StationPut msg)
        {
            var station = ProcessStation.Find((ProcessStation.NetKind)msg.Kind, msg.Id);
            var type = (ResourceType)msg.Type;
            // 넣는 물건이 방금 그 사람 가방에서 빠졌는지(복사 조작 대비). 지금은 기록만 한다.
            HostAuthority.HostAuthorityServer.AllowSpend(conn, type, msg.Amount, "시설 넣기");
            bool near = station != null && HostAuthority.HostAuthorityServer.InReach(conn, station.Position, StationReach, station.Title + " 넣기");
            // 냄비가 걸린 동안은 굽는 자리가 없다.
            bool blocked = station != null && station.Pot != null && station.Pot.Installed;
            int put = near && !blocked && msg.Amount > 0 ? station.Put(type, msg.Amount) : 0;
            if (put > 0) NetworkServer.SendToReady(ContentsMessage(station));
            if (put < msg.Amount)
            {
                HostAuthority.HostAuthorityServer.Granted(conn, type, msg.Amount - put);
                conn.Send(new Msg.StationReturn { Type = msg.Type, Amount = msg.Amount - put });
            }
        }

        private static void OnServerTake(NetworkConnectionToClient conn, Msg.StationTake msg)
        {
            var station = ProcessStation.Find((ProcessStation.NetKind)msg.Kind, msg.Id);
            if (station == null || msg.Slot < 0 || msg.Slot >= station.SlotCount || station.GetSlot(msg.Slot).Empty) return;
            if (!HostAuthority.HostAuthorityServer.InReach(conn, station.Position, StationReach, station.Title + " 꺼내기")) return;
            // Take가 돌려준 목록은 다음 Take까지만 유효하니 먼저 다 보낸다.
            foreach (var got in station.Take(msg.Slot))
            {
                if (got.Amount <= 0) continue;
                HostAuthority.HostAuthorityServer.Granted(conn, got.Type, got.Amount);
                conn.Send(new Msg.StationReturn { Type = (int)got.Type, Amount = got.Amount });
            }
            NetworkServer.SendToReady(ContentsMessage(station));
        }

        // 냄비: 방장이 온 순서대로 처리한다. 두 사람이 마지막 그릇을 같이 눌러도 먼저 온 한 사람만 먹는다.
        private static void OnServerPot(NetworkConnectionToClient conn, Msg.PotRequest msg)
        {
            var station = ProcessStation.Find((ProcessStation.NetKind)msg.Kind, msg.Id);
            var act = (CookingPot.Act)msg.Act;
            bool paid = PotInput(act, msg.Value, out var cost);
            if (paid) HostAuthority.HostAuthorityServer.AllowSpend(conn, cost.Type, cost.Amount, "냄비에 넣기");
            var pot = station != null && HostAuthority.HostAuthorityServer.InReach(conn, station.Position, StationReach, station.Title + " 냄비") ? station.Pot : null;
            bool ok = false;
            if (pot != null)
                switch (act)
                {
                    case CookingPot.Act.Install: ok = paid && station.AllFree() && pot.Install(cost.Type); break;
                    case CookingPot.Act.SetAside: ok = pot.SetAside(msg.Value); break;
                    case CookingPot.Act.Rehang: ok = station.AllFree() && pot.Rehang(); break;
                    case CookingPot.Act.Remove:
                        ok = pot.Remove();
                        if (ok) Give(conn, pot.Kind, 1);
                        break;
                    case CookingPot.Act.Put:
                        ok = pot.Put((ResourceType)msg.Value, out var vessel);
                        if (ok && vessel.HasValue) Give(conn, vessel.Value, 1);
                        break;
                    case CookingPot.Act.Eat:
                        ok = pot.TakeBowl(out var bowl);
                        if (ok) HostAuthority.HostAuthorityServer.AteStew(conn, bowl.Hunger, bowl.Thirst);
                        conn.Send(new Msg.PotServed { Ok = ok, Name = bowl.Name, Hunger = bowl.Hunger, Thirst = bowl.Thirst, Heal = bowl.Heal, PoisonBerry = bowl.PoisonBerry });
                        break;
                    case CookingPot.Act.Dump:
                        var back = new List<ResourceCost>();
                        ok = pot.Dump(back);
                        foreach (var item in back) Give(conn, item.Type, item.Amount);
                        break;
                }
            else if (act == CookingPot.Act.Eat) conn.Send(new Msg.PotServed());
            if (ok) NetworkServer.SendToReady(ContentsMessage(station));
            else if (paid) Give(conn, cost.Type, cost.Amount);
        }

        private static void Give(NetworkConnectionToClient conn, ResourceType type, int amount)
        {
            HostAuthority.HostAuthorityServer.Granted(conn, type, amount);
            conn.Send(new Msg.StationReturn { Type = (int)type, Amount = amount });
        }

        /// <summary>방장: 늦게 들어온 사람에게 증류기와 칸 내용을 보낸다(모닥불은 LocalBuildSync가 먼저 보냄).</summary>
        public void SendSnapshot(NetworkConnectionToClient conn)
        {
            PollFireIds();
            PollDistillers();
            foreach (var pair in _distillers)
                if (pair.Value != null)
                    conn.Send(new Msg.DistillerBuilt { Id = pair.Key, Position = pair.Value.transform.position, Rotation = pair.Value.transform.rotation });
            foreach (var station in ProcessStation.All)
                if (station != null && station.NetId != 0 && Used(station)) conn.Send(ContentsMessage(station));
        }

        // ================= 모두 =================

        public static void RegisterClientHandlers()
        {
            NetworkClient.ReplaceHandler<Msg.StationContents>(msg =>
            {
                // 방장 칸은 이미 바뀌어 있다.
                if (NetworkServer.active) return;
                ApplyContents(msg);
            });
            // 방장도 자기 몫은 이 메시지로 받는다.
            NetworkClient.ReplaceHandler<Msg.StationReturn>(msg => StorageChest.GiveToLocal((ResourceType)msg.Type, msg.Amount));
            NetworkClient.ReplaceHandler<Msg.PotServed>(msg =>
            {
                if (msg.Ok) CookingPot.Serve(new StewBowl { Name = msg.Name, Hunger = msg.Hunger, Thirst = msg.Thirst, Heal = msg.Heal, PoisonBerry = msg.PoisonBerry });
                else ProjectCE.Shared.UI.GameNotice.Post("지금은 먹을 요리가 없어요");
            });
            NetworkClient.ReplaceHandler<Msg.DistillerBuilt>(msg => { if (msg.From == LocalSession.Slot) return; Instance?.ApplyBuilt(msg); });
            NetworkClient.ReplaceHandler<Msg.DistillerRemoved>(msg => { if (msg.From == LocalSession.Slot) return; Instance?.ApplyRemoved(msg.Id); });
        }
    }
}
