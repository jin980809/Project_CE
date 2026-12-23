using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using ProjectCE.Shared.UI;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalBedMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 침대를 모두에게 맞추고, 모두 자면 방장이 아침으로 넘긴다(12-23 사용자 "멀티때는 모두가 자면 넘어가게").
    /// - 설치·철거: 증류기(LocalStationSync)와 같은 방식. 놓은 PC가 번호를 붙이고 방장이 거리를 본 뒤 퍼뜨린다.
    /// - 눕기: 한 침대에 한 명. 거의 동시에 누우면 방장이 먼저 받은 사람만 두고 나머지는 일으킨다.
    /// - 밤 넘기기: 기절한 사람은 빼고, 남은 사람이 모두 누운 채 NightSleep.SkipSeconds가 지나면 다음 날 아침이 된다.
    ///   각 PC는 시각이 아침으로 바뀐 것을 보고 스스로 회복하고 일어난다(IslandField.Bed). 방장은 잔 사람의 출혈·중독이 한 번에 사라진 것을 인정한다.
    /// </summary>
    public sealed class LocalBedSync : MonoBehaviour
    {
        private const float PollInterval = .2f;

        public static LocalBedSync Instance { get; private set; }

        private readonly Dictionary<long, Bed> _beds = new Dictionary<long, Bed>();
        private readonly HashSet<long> _removedRemotely = new HashSet<long>();
        private readonly List<long> _gone = new List<long>();
        // 방장만: 침대 번호 → 누운 사람(접속 번호).
        private readonly Dictionary<long, int> _users = new Dictionary<long, int>();
        private long _nextId, _lyingOn;
        private float _nextPoll, _everyoneSince = -1f;
        private int _sentAsleep, _sentNeeded;
        private bool _wasNight;

        private static bool Online => NetworkClient.isConnected;

        private void Awake()
        {
            Instance = this;
            NightSleep.Shared = true;
            _nextId = (long)Random.Range(0, 1 << 20) << 16;
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            NightSleep.Shared = false;
        }

        private long NewId() => ((long)(LocalSession.Slot + 1) << 40) | (++_nextId & 0xFF_FFFF_FFFFL);

        private void Update()
        {
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + PollInterval;
            PollBeds();
            ReportLying();
            if (NetworkServer.active) WatchNight();
        }

        // ================= 설치·철거 =================

        private void PollBeds()
        {
            foreach (var bed in Bed.All)
            {
                if (bed == null || bed.NetId != 0) continue;
                bed.NetId = NewId();
                _beds[bed.NetId] = bed;
                if (Online) NetworkClient.Send(new Msg.BedBuilt { Id = bed.NetId, Position = bed.transform.position, Rotation = bed.transform.rotation });
            }
            _gone.Clear();
            foreach (var pair in _beds)
                if (pair.Value == null) _gone.Add(pair.Key);
            foreach (long id in _gone)
            {
                _beds.Remove(id);
                _users.Remove(id);
                if (!_removedRemotely.Remove(id) && Online) NetworkClient.Send(new Msg.BedRemoved { Id = id });
            }
        }

        private void ApplyBuilt(Msg.BedBuilt msg)
        {
            if (_beds.ContainsKey(msg.Id)) return;
            var bed = Bed.Build(msg.Position, msg.Rotation);
            bed.NetId = msg.Id;
            _beds[msg.Id] = bed;
        }

        private void ApplyRemoved(long id)
        {
            if (!_beds.TryGetValue(id, out var bed) || bed == null) return;
            _removedRemotely.Add(id);
            bed.RemoveSilently();
        }

        // ================= 눕기 =================

        private void ReportLying()
        {
            var bed = LieSpot.Mine != null ? LieSpot.Mine.GetComponent<Bed>() : null;
            long id = bed != null ? bed.NetId : 0;
            if (id == _lyingOn || !Online) return;
            if (_lyingOn != 0) NetworkClient.Send(new Msg.BedUse { Id = _lyingOn, On = false });
            if (id != 0) NetworkClient.Send(new Msg.BedUse { Id = id, On = true });
            _lyingOn = id;
        }

        private LieSpot SpotOf(long id) => _beds.TryGetValue(id, out var bed) && bed != null ? bed.Spot : null;

        private static void OnServerUse(NetworkConnectionToClient conn, Msg.BedUse msg)
        {
            var sync = Instance;
            if (sync == null) return;
            int who = conn.connectionId;
            bool held = sync._users.TryGetValue(msg.Id, out int user);
            if (!msg.On)
            {
                if (held && user == who) sync.Free(msg.Id);
                return;
            }
            var spot = sync.SpotOf(msg.Id);
            if (spot == null || held && user != who
                || !HostAuthority.HostAuthorityServer.InReach(conn, spot.transform.position, HostAuthority.ReachRule.Remove, "침대 눕기"))
            {
                conn.Send(new Msg.BedDenied { Id = msg.Id });
                return;
            }
            sync._users[msg.Id] = who;
            NetworkServer.SendToReady(new Msg.BedTaken { Id = msg.Id, Slot = LocalWorldSync.SlotOf(conn) });
        }

        private void Free(long id)
        {
            _users.Remove(id);
            NetworkServer.SendToReady(new Msg.BedTaken { Id = id, Slot = -1 });
        }

        // ================= 방장: 밤 넘기기 =================

        private void WatchNight()
        {
            // 누운 채 나간 사람의 침대를 비운다.
            _gone.Clear();
            foreach (var pair in _users)
                if (!NetworkServer.connections.ContainsKey(pair.Value)) _gone.Add(pair.Key);
            foreach (long id in _gone) Free(id);

            bool night = WorldClock.Running && WorldClock.IsNight;
            int asleep = 0, needed = 0;
            foreach (var avatar in NetworkSurvivor.All)
            {
                if (avatar == null || avatar.Down || avatar.connectionToClient == null) continue;
                needed++;
                if (night && _users.ContainsValue(avatar.connectionToClient.connectionId)) asleep++;
            }

            bool everyone = asleep > 0 && asleep >= needed;
            if (!everyone) _everyoneSince = -1f;
            else if (_everyoneSince < 0f) _everyoneSince = Time.unscaledTime;
            else if (Time.unscaledTime - _everyoneSince >= NightSleep.SkipSeconds)
            {
                _everyoneSince = -1f;
                night = false;
                asleep = 0;
                NightSleep.Dawn();
                Debug.Log($"[LocalMulti] 모두 자서 {WorldClock.Day}일째 아침이 되었습니다.");
                NetworkServer.SendToReady(new Msg.NightSkipped { Day = WorldClock.Day });
            }
            // 모두 자지 않아도 누운 채 해가 뜨면 잔 것으로 친다.
            if (_wasNight && !night)
                foreach (int who in _users.Values)
                    if (NetworkServer.connections.TryGetValue(who, out var conn)) HostAuthority.HostAuthorityServer.NoteSlept(conn);
            _wasNight = night;

            if (asleep == _sentAsleep && needed == _sentNeeded) return;
            _sentAsleep = asleep;
            _sentNeeded = needed;
            NetworkServer.SendToReady(new Msg.SleepCount { Asleep = asleep, Needed = needed });
        }

        public static void RegisterServerHandlers()
        {
            NetworkServer.ReplaceHandler<Msg.BedBuilt>((conn, msg) =>
            {
                if (!HostAuthority.HostAuthorityServer.AllowPlace(conn, msg.Position, "침대 놓기")) { conn.Send(new Msg.BedRemoved { Id = msg.Id, From = -1 }); return; }
                msg.From = LocalWorldSync.SlotOf(conn);
                NetworkServer.SendToReady(msg);
            });
            // 손이 닿지 않는 곳의 침대를 지웠다고 하면(멀리서 남의 것을 지우는 조작) 퍼뜨리지 않는다(증류기와 같음).
            NetworkServer.ReplaceHandler<Msg.BedRemoved>((conn, msg) =>
            {
                var spot = Instance != null ? Instance.SpotOf(msg.Id) : null;
                if (!(conn is LocalConnectionToClient) && spot != null
                    && !HostAuthority.HostAuthorityServer.InReach(conn, spot.transform.position, HostAuthority.ReachRule.Remove, "침대 철거"))
                    return;
                msg.From = LocalWorldSync.SlotOf(conn);
                NetworkServer.SendToReady(msg);
            });
            NetworkServer.ReplaceHandler<Msg.BedUse>(OnServerUse);
        }

        /// <summary>방장: 늦게 들어온 사람에게 침대와 누운 사람을 보낸다.</summary>
        public void SendSnapshot(NetworkConnectionToClient conn)
        {
            PollBeds();
            foreach (var pair in _beds)
                if (pair.Value != null)
                    conn.Send(new Msg.BedBuilt { Id = pair.Key, Position = pair.Value.transform.position, Rotation = pair.Value.transform.rotation, From = -1 });
            foreach (var pair in _users)
                if (NetworkServer.connections.TryGetValue(pair.Value, out var user))
                    conn.Send(new Msg.BedTaken { Id = pair.Key, Slot = LocalWorldSync.SlotOf(user) });
            conn.Send(new Msg.SleepCount { Asleep = _sentAsleep, Needed = _sentNeeded });
        }

        // ================= 모두 =================

        public static void RegisterClientHandlers()
        {
            NetworkClient.ReplaceHandler<Msg.BedBuilt>(msg => { if (msg.From == LocalSession.Slot) return; Instance?.ApplyBuilt(msg); });
            NetworkClient.ReplaceHandler<Msg.BedRemoved>(msg => { if (msg.From == LocalSession.Slot) return; Instance?.ApplyRemoved(msg.Id); });
            NetworkClient.ReplaceHandler<Msg.BedTaken>(msg =>
            {
                var spot = Instance != null ? Instance.SpotOf(msg.Id) : null;
                if (spot != null) spot.Taken = msg.Slot >= 0 && msg.Slot != LocalSession.Slot;
            });
            NetworkClient.ReplaceHandler<Msg.BedDenied>(msg =>
            {
                var spot = Instance != null ? Instance.SpotOf(msg.Id) : null;
                if (spot != null && spot == LieSpot.Mine) spot.Evicted = true;
            });
            NetworkClient.ReplaceHandler<Msg.SleepCount>(OnSleepCount);
            NetworkClient.ReplaceHandler<Msg.NightSkipped>(msg => { if (!NetworkServer.active) NightSleep.Dawn(msg.Day); });
        }

        private static void OnSleepCount(Msg.SleepCount msg)
        {
            // 깨어 있는 사람에게는 누가 자기 시작했을 때 알린다. 자는 사람은 화면 가운데 글(SleepHud)로 본다.
            if (msg.Asleep > NightSleep.Asleep && msg.Asleep < msg.Needed && !NightSleep.Mine)
                GameNotice.Post($"{msg.Needed}명 중 {msg.Asleep}명이 자고 있어요. 모두 누우면 아침이 와요", 4f, "sleep");
            NightSleep.Asleep = msg.Asleep;
            NightSleep.Needed = msg.Needed;
        }
    }
}
