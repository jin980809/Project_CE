using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.Construction;
using ProjectCE.Features.Hunting;
using ProjectCE.Features.Inventory;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 섬 상태 동기화 2단계: 건축 현장, 작업대, 모닥불, 사다리.
    ///
    /// 건축·작업대·모닥불 기능은 네트워크를 모른다. 이 컴포넌트가 0.2초마다 목록(ConstructionSite.All, Workbench.All, FireSource.All)을 훑어서
    /// - 번호 없는 새것 = 이 PC에서 지은 것 → 번호를 붙여 알림
    /// - 진행이 앞서 나간 현장 = 이 PC에서 망치질한 것 → 진행 상태를 알림
    /// - 사라진 것 = 이 PC에서 철거한 것 → 철거를 알림
    /// - 연료가 갑자기 늘어난 모닥불 = 이 PC에서 장작을 넣은 것 → 방장에게 알림
    /// 을 찾는다. 다른 PC 소식은 각 기능의 공개 메서드(PlaceRemote, Workbench.Build, Facilities 모닥불 짓기, SetFuel)로 적용한다.
    /// 모닥불 연료는 방장 값이 기준이라 2초마다 모두에게 보낸다(장작을 넣은 순간은 각자 바로 보이고, 2초 안에 맞춰짐).
    /// </summary>
    public sealed partial class LocalBuildSync : MonoBehaviour
    {
        private const float PollInterval = .2f;
        private const float FuelInterval = 2f;
        // 거절한 장작 넣기에서 돌려줄 최대 개수(한 번에 넣을 수 있는 양보다 넉넉히). 값 조작으로 장작을 불리지 못하게 막는다.
        private const int MaxReturnedWood = 10;
        // 망치질 진행은 이만큼 늘 때마다 보낸다(단계·재료 냄이 바뀌면 바로).
        private const float ProgressStep = .1f;

        public static LocalBuildSync Instance { get; private set; }

        private sealed class SiteEntry
        {
            public ConstructionSite Site;
            public float SentKey;
            public bool RemovedRemotely;
        }

        private readonly Dictionary<long, SiteEntry> _sites = new Dictionary<long, SiteEntry>();
        private readonly Dictionary<long, Workbench> _benches = new Dictionary<long, Workbench>();
        private readonly HashSet<long> _benchesRemovedRemotely = new HashSet<long>();
        private readonly Dictionary<long, StorageChest> _chests = new Dictionary<long, StorageChest>();
        private readonly HashSet<long> _chestsRemovedRemotely = new HashSet<long>();
        private readonly Dictionary<long, FireSource> _fires = new Dictionary<long, FireSource>();
        private readonly Dictionary<FireSource, long> _fireIds = new Dictionary<FireSource, long>();
        private readonly Dictionary<FireSource, float> _fireFuel = new Dictionary<FireSource, float>();
        private readonly Dictionary<long, FieldLadder> _ladders = new Dictionary<long, FieldLadder>();
        private readonly HashSet<long> _laddersRemovedRemotely = new HashSet<long>();
        private readonly Dictionary<long, PlacedBoard> _boards = new Dictionary<long, PlacedBoard>();
        private readonly HashSet<long> _boardsRemovedRemotely = new HashSet<long>();
        // 문(12-10): 마지막으로 알거나 받은 여닫힘 상태. 달라지면 내가 여닫은 것이라 알린다.
        private readonly Dictionary<long, int> _doorStates = new Dictionary<long, int>();
        private readonly List<long> _gone = new List<long>();
        private ConstructionController _controller;
        private long _nextId;
        private float _nextPoll, _nextFuel;

        private void Awake()
        {
            Instance = this;
            PlacedCampfire.Reclaimed += OnFireReclaimed;
            _nextId = (long)Random.Range(0, 1 << 20) << 16;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            PlacedCampfire.Reclaimed -= OnFireReclaimed;
        }

        private ConstructionController Controller => _controller != null ? _controller : _controller = FindFirstObjectByType<ConstructionController>();

        private long NewId() => ((long)(LocalSession.Slot + 1) << 40) | (++_nextId & 0xFF_FFFF_FFFFL);

        private static bool Online => NetworkClient.isConnected;

        private void Update()
        {
            if (Time.unscaledTime >= _nextPoll)
            {
                _nextPoll = Time.unscaledTime + PollInterval;
                PollSites();
                PollBenches();
                PollChests();
                PollFires();
                PollLadders();
                PollRafts();
                PollBoards();
            }
            if (NetworkServer.active && Time.unscaledTime >= _nextFuel)
            {
                _nextFuel = Time.unscaledTime + FuelInterval;
                NetworkServer.SendToReady(FuelMessage(), Channels.Unreliable);
            }
        }

        // ================= 건축 현장 =================

        private void PollSites()
        {
            var controller = Controller;
            // 새로 착공한 것(이 PC). 지지대·목책이 먼저 알려지도록 생긴 순서대로 본다.
            foreach (var site in ConstructionSite.All)
            {
                if (site == null || site.NetId != 0 || controller == null) continue;
                int index = System.Array.IndexOf(controller.Blueprints, site.Blueprint);
                if (index < 0) continue;
                site.NetId = NewId();
                _sites[site.NetId] = new SiteEntry { Site = site, SentKey = site.StateKey };
                if (Online) NetworkClient.Send(PlacedMessage(site, index));
            }

            _gone.Clear();
            foreach (var pair in _sites)
            {
                var entry = pair.Value;
                if (entry.Site == null)
                {
                    // 이 PC에서 철거했다(다른 PC가 철거한 것은 RemovedRemotely).
                    if (!entry.RemovedRemotely && Online) NetworkClient.Send(new Msg.SiteRemoved { Id = pair.Key });
                    _gone.Add(pair.Key);
                    continue;
                }
                float key = entry.Site.StateKey;
                if (key <= entry.SentKey + 1e-4f) continue;
                // 단계·재료 냄이 바뀌었거나 망치질이 충분히 나갔을 때만 보낸다.
                bool stepChanged = Mathf.Floor(key * 2f) != Mathf.Floor(entry.SentKey * 2f);
                if (!stepChanged && key - entry.SentKey < ProgressStep * .49f && !entry.Site.IsComplete) continue;
                entry.SentKey = key;
                if (Online) NetworkClient.Send(StateMessage(pair.Key, entry.Site));
            }
            foreach (var id in _gone) _sites.Remove(id);
        }

        private static Msg.SitePlaced PlacedMessage(ConstructionSite site, int blueprint) => new Msg.SitePlaced
        {
            Id = site.NetId,
            Blueprint = blueprint,
            Position = site.transform.position,
            Rotation = site.transform.rotation,
            Span = site.SpanLength,
            Skirt = site.FoundationSkirt,
            SupportId = site.Support != null ? site.Support.NetId : 0,
            PlankAId = site.PlankA != null ? site.PlankA.NetId : 0,
            PlankBId = site.PlankB != null ? site.PlankB.NetId : 0,
            Stage = site.IsComplete ? site.StageCount : site.StageIndex,
            Paid = site.StagePaid,
            Progress = site.StageProgress,
        };

        private static Msg.SiteState StateMessage(long id, ConstructionSite site) => new Msg.SiteState
        {
            Id = id,
            Stage = site.IsComplete ? site.StageCount : site.StageIndex,
            Paid = site.StagePaid,
            Progress = site.StageProgress,
        };

        private ConstructionSite FindSite(long id) => id != 0 && _sites.TryGetValue(id, out var entry) ? entry.Site : null;

        private void ApplyPlaced(Msg.SitePlaced msg)
        {
            if (_sites.ContainsKey(msg.Id) || Controller == null) return;
            var site = Controller.PlaceRemote(msg.Blueprint, msg.Position, msg.Rotation, msg.Span, msg.Skirt,
                FindSite(msg.SupportId), FindSite(msg.PlankAId), FindSite(msg.PlankBId));
            if (site == null) return;
            site.NetId = msg.Id;
            site.ApplyRemoteState(msg.Stage, msg.Paid, msg.Progress);
            _sites[msg.Id] = new SiteEntry { Site = site, SentKey = site.StateKey };
        }

        private void ApplyState(Msg.SiteState msg)
        {
            if (!_sites.TryGetValue(msg.Id, out var entry) || entry.Site == null) return;
            entry.Site.ApplyRemoteState(msg.Stage, msg.Paid, msg.Progress);
            // 받은 상태는 다시 보내지 않는다.
            entry.SentKey = Mathf.Max(entry.SentKey, entry.Site.StateKey);
        }

        private void ApplyRemoved(long id)
        {
            if (!_sites.TryGetValue(id, out var entry)) return;
            entry.RemovedRemotely = true;
            if (entry.Site != null) Controller?.RemoveRemote(entry.Site);
        }

        // ================= 작업대 =================

        private void PollBenches()
        {
            foreach (var bench in Workbench.All)
            {
                if (bench == null || bench.NetId != 0) continue;
                bench.NetId = NewId();
                _benches[bench.NetId] = bench;
                if (Online)
                    NetworkClient.Send(new Msg.BenchBuilt { Id = bench.NetId, Position = bench.transform.position, Rotation = bench.transform.rotation });
            }
            _gone.Clear();
            foreach (var pair in _benches)
                if (pair.Value == null) _gone.Add(pair.Key);
            foreach (var id in _gone)
            {
                _benches.Remove(id);
                if (!_benchesRemovedRemotely.Remove(id) && Online) NetworkClient.Send(new Msg.BenchRemoved { Id = id });
            }
        }

        private void ApplyBenchBuilt(Msg.BenchBuilt msg)
        {
            if (_benches.ContainsKey(msg.Id)) return;
            var bench = Workbench.Build(msg.Position, msg.Rotation);
            bench.NetId = msg.Id;
            _benches[msg.Id] = bench;
        }

        private void ApplyBenchRemoved(long id)
        {
            if (!_benches.TryGetValue(id, out var bench) || bench == null) return;
            _benchesRemovedRemotely.Add(id);
            bench.Demolish(); // 재료는 돌려받지 않는다(돌려받는 것은 Demolish를 부른 쪽이 가방에 넣을 때)
        }

        // ================= 보관 상자 =================
        // 작업대와 같다. 다른 PC가 철거하면 물건을 쏟지 않고 없앤다(쏟은 물건은 철거한 PC의 바닥 아이템으로 온다).
        // 안의 물건은 LocalStorageSync가 방장 기준으로 맞춘다.

        private void PollChests()
        {
            foreach (var chest in StorageChest.All)
            {
                if (chest == null || chest.NetId != 0) continue;
                chest.NetId = NewId();
                _chests[chest.NetId] = chest;
                if (Online)
                    NetworkClient.Send(new Msg.ChestBuilt { Id = chest.NetId, Position = chest.transform.position, Rotation = chest.transform.rotation });
            }
            _gone.Clear();
            foreach (var pair in _chests)
                if (pair.Value == null) _gone.Add(pair.Key);
            foreach (var id in _gone)
            {
                _chests.Remove(id);
                if (!_chestsRemovedRemotely.Remove(id) && Online) NetworkClient.Send(new Msg.ChestRemoved { Id = id });
            }
        }

        private static void OnServerChestBuilt(NetworkConnectionToClient conn, Msg.ChestBuilt msg)
        {
            if (!CanPlace(conn, msg.Position, "상자 놓기")) { conn.Send(new Msg.ChestRemoved { Id = msg.Id, From = -1 }); return; }
            msg.From = LocalWorldSync.SlotOf(conn);
            NetworkServer.SendToReady(msg);
            // 방장이 저장본으로 되살린 상자는 처음부터 물건이 들어 있다(아침 되감기). 상자를 알린 뒤 내용도 알린다.
            var chest = Instance != null ? Instance.FindChest(msg.Id) : null;
            if (chest != null && chest.UsedSlots > 0) NetworkServer.SendToReady(LocalStorageSync.ContentsMessage(chest));
        }

        private void ApplyChestBuilt(Msg.ChestBuilt msg)
        {
            if (_chests.ContainsKey(msg.Id)) return;
            var chest = StorageChest.Build(msg.Position, msg.Rotation);
            chest.NetId = msg.Id;
            _chests[msg.Id] = chest;
        }

        private void ApplyChestRemoved(long id)
        {
            if (!_chests.TryGetValue(id, out var chest) || chest == null) return;
            _chestsRemovedRemotely.Add(id);
            chest.RemoveSilently();
        }

        /// <summary>번호로 상자 찾기(LocalStorageSync).</summary>
        public StorageChest FindChest(long id) => id != 0 && _chests.TryGetValue(id, out var chest) ? chest : null;

        /// <summary>모닥불 번호(모든 PC에서 같음). 아직 번호가 없으면 0. 요리 동기화(LocalCampSync)가 쓴다.</summary>
        public long FireId(FireSource fire) => fire != null && _fireIds.TryGetValue(fire, out long id) ? id : 0;

        public FireSource FindFire(long id) => id != 0 && _fires.TryGetValue(id, out var fire) ? fire : null;

        // ================= 모닥불 =================

        // 본진 모닥불(불씨로 남는 것)은 모든 PC가 같은 자리에 처음부터 만든다 → 자리로 번호를 정한다.
        // 그 밖의 장작을 넣을 수 있는 불은 누가 모닥불 세트로 피운 것 → 피운 PC가 번호를 붙여 알린다.
        // 횃불(장작을 넣지 않음)은 들고 다니는 불이라 맞추지 않는다.
        private void PollFires()
        {
            foreach (var fire in FireSource.All)
            {
                if (fire == null || !fire.Feedable) continue;
                if (!_fireIds.TryGetValue(fire, out long id))
                {
                    id = fire.KeepsEmber ? PositionId(fire.Position) : NewId();
                    Track(id, fire);
                    if (!fire.KeepsEmber && Online)
                        NetworkClient.Send(new Msg.FireBuilt { Id = id, Position = fire.Position, Rotation = Quaternion.identity });
                    continue;
                }
                // 연료는 타면서 줄기만 하므로, 늘었으면 이 PC에서 장작을 넣은 것.
                float last = _fireFuel[fire];
                if (fire.Fuel > last + 1f && Online && !NetworkServer.active)
                    NetworkClient.Send(new Msg.FireFed { Id = id, Seconds = fire.Fuel - last });
                _fireFuel[fire] = fire.Fuel;
            }
        }

        private void Track(long id, FireSource fire)
        {
            _fires[id] = fire;
            _fireIds[fire] = id;
            _fireFuel[fire] = fire.Fuel;
        }

        private static long PositionId(Vector3 p) =>
            -1L - (uint)unchecked(Mathf.RoundToInt(p.x * 2f) * 73856093 ^ Mathf.RoundToInt(p.z * 2f) * 19349663);

        private void ApplyFireBuilt(Msg.FireBuilt msg)
        {
            if (_fires.ContainsKey(msg.Id) || !Facilities.TryGet(FacilityKind.Campfire, out var builder)) return;
            // 짓기 전에 있던 불을 기억해 두고, 새로 생긴 불에 받은 번호를 붙인다.
            var before = new HashSet<FireSource>(FireSource.All);
            builder.Build(msg.Position, msg.Rotation);
            foreach (var fire in FireSource.All)
                if (!before.Contains(fire) && fire.Feedable)
                {
                    Track(msg.Id, fire);
                    return;
                }
        }

        // 방장 PC에서 모닥불이 회수됐다(방장이 했거나 참가자 부탁을 들어줌). 참가자에게 치우라고 알린다.
        private void OnFireReclaimed(FireSource fire)
        {
            if (!_fireIds.TryGetValue(fire, out long id)) return;
            _fires.Remove(id);
            _fireIds.Remove(fire);
            _fireFuel.Remove(fire);
            if (NetworkServer.active) NetworkServer.SendToReady(new Msg.FireRemoved { Id = id });
        }

        // 방장이 내가 피운 모닥불을 거절했거나, 누가 회수했다. 재료 없이 치운다(재료는 방장이 떨어뜨림).
        private void ApplyFireRemoved(long id)
        {
            if (!_fires.TryGetValue(id, out var fire)) return;
            _fires.Remove(id);
            if (fire == null) return;
            _fireIds.Remove(fire);
            _fireFuel.Remove(fire);
            var field = FindFirstObjectByType<IslandField>();
            if (field == null || !field.RemoveCampfire(fire))
                Debug.LogWarning($"[LocalMulti] 없어진 모닥불 {id}을 치우지 못했어요.");
        }

        private Msg.FireFuel FuelMessage()
        {
            var ids = new long[_fires.Count];
            var fuel = new float[_fires.Count];
            int i = 0;
            foreach (var pair in _fires)
            {
                ids[i] = pair.Key;
                fuel[i] = pair.Value != null ? pair.Value.Fuel : 0f;
                i++;
            }
            return new Msg.FireFuel { Ids = ids, Fuel = fuel };
        }

        private void ApplyFuel(Msg.FireFuel msg)
        {
            if (msg.Ids == null) return;
            for (int i = 0; i < msg.Ids.Length; i++)
            {
                if (!_fires.TryGetValue(msg.Ids[i], out var fire) || fire == null) continue;
                fire.SetFuel(msg.Fuel[i]);
                _fireFuel[fire] = fire.Fuel;
            }
        }

        // ================= 사다리 =================
        // 작업대와 같다. 새로 생긴(번호 없는) 사다리를 알리고, 다른 PC 소식은 같은 길이·기울기·꼭대기 자리로 세운다.
        // 회수(우클릭 길게)로 없어지면 알리고, 다른 PC가 회수하면 아무것도 받지 않고 치운다.

        private void PollLadders()
        {
            foreach (var ladder in FieldLadder.All)
            {
                if (ladder == null || ladder.NetId != 0) continue;
                ladder.NetId = NewId();
                _ladders[ladder.NetId] = ladder;
                if (Online) NetworkClient.Send(LadderMessage(ladder.NetId, ladder));
            }
            _gone.Clear();
            foreach (var pair in _ladders)
                if (pair.Value == null) _gone.Add(pair.Key);
            foreach (var id in _gone)
            {
                _ladders.Remove(id);
                if (!_laddersRemovedRemotely.Remove(id) && Online) NetworkClient.Send(new Msg.LadderRemoved { Id = id });
            }
        }

        private static Msg.LadderBuilt LadderMessage(long id, FieldLadder ladder) => new Msg.LadderBuilt
        {
            Id = id,
            Position = ladder.transform.position,
            Rotation = ladder.transform.rotation,
            Length = ladder.Length,
            Lean = ladder.Lean,
            Landing = ladder.Landing,
            Lookout = ladder.IsLookout,
        };

        private void ApplyLadderBuilt(Msg.LadderBuilt msg)
        {
            if (_ladders.ContainsKey(msg.Id)) return;
            var ladder = FieldLadder.Build(msg.Position, msg.Rotation, msg.Length, msg.Lean, msg.Landing, msg.Lookout);
            ladder.NetId = msg.Id;
            _ladders[msg.Id] = ladder;
        }

        private void ApplyLadderRemoved(long id)
        {
            if (!_ladders.TryGetValue(id, out var ladder) || ladder == null) return;
            _laddersRemovedRemotely.Add(id);
            ladder.Demolish(); // 사다리는 회수한 PC가 받는다
        }

        // ---- 판자(12-10): 사다리와 같은 방식. 자리·회전만 보낸다(회전에 눕힘·세움이 들어 있음).

        private void PollBoards()
        {
            foreach (var board in PlacedBoard.All)
            {
                if (board == null || board.NetId != 0) continue;
                board.NetId = NewId();
                _boards[board.NetId] = board;
                if (Online) NetworkClient.Send(BoardMessage(board.NetId, board));
            }
            _gone.Clear();
            foreach (var pair in _boards)
                if (pair.Value == null) _gone.Add(pair.Key);
            foreach (var id in _gone)
            {
                _boards.Remove(id);
                _doorStates.Remove(id);
                if (!_boardsRemovedRemotely.Remove(id) && Online) NetworkClient.Send(new Msg.BoardRemoved { Id = id });
            }
            foreach (var pair in _boards)
            {
                var door = pair.Value != null ? pair.Value.Door : null;
                if (door == null) continue;
                if (_doorStates.TryGetValue(pair.Key, out int last) && last == door.State) continue;
                bool known = _doorStates.ContainsKey(pair.Key);
                _doorStates[pair.Key] = door.State;
                // 새로 생긴 문은 BoardBuilt에 상태가 들어가므로 따로 보내지 않는다.
                if (known && Online) NetworkClient.Send(new Msg.BoardDoorChanged { Id = pair.Key, State = door.State });
            }
        }

        private static Msg.BoardBuilt BoardMessage(long id, PlacedBoard board) => new Msg.BoardBuilt
        {
            Id = id,
            Position = board.transform.position,
            Rotation = board.transform.rotation,
            Door = board.IsDoor,
            DoorState = board.IsDoor ? board.Door.State : 0,
            Fit = board.Fit,
        };

        private void ApplyBoardBuilt(Msg.BoardBuilt msg)
        {
            if (_boards.ContainsKey(msg.Id)) return;
            var board = PlacedBoard.Build(msg.Position, msg.Rotation, msg.Door, msg.Fit);
            board.NetId = msg.Id;
            _boards[msg.Id] = board;
            if (board.IsDoor)
            {
                board.Door.SnapState(msg.DoorState);
                _doorStates[msg.Id] = board.Door.State;
            }
        }

        private void ApplyDoorChanged(Msg.BoardDoorChanged msg)
        {
            if (!_boards.TryGetValue(msg.Id, out var board) || board == null || !board.IsDoor) return;
            board.Door.SetState(msg.State);
            _doorStates[msg.Id] = board.Door.State;
        }

        private void ApplyBoardRemoved(long id)
        {
            if (!_boards.TryGetValue(id, out var board) || board == null) return;
            _boardsRemovedRemotely.Add(id);
            board.Demolish(); // 판자는 회수한 PC가 받는다
        }

        // ================= 늦게 들어온 사람 =================

        /// <summary>방장: 지금 있는 현장(생긴 순서대로)·작업대·모닥불·연료를 보낸다.</summary>
        public void SendSnapshot(NetworkConnectionToClient conn)
        {
            PollSites();
            PollBenches();
            PollChests();
            PollFires();
            PollLadders();
            PollRafts();
            PollBoards();
            var controller = Controller;
            foreach (var site in ConstructionSite.All)
            {
                if (site == null || site.NetId == 0 || controller == null) continue;
                int index = System.Array.IndexOf(controller.Blueprints, site.Blueprint);
                if (index >= 0) conn.Send(PlacedMessage(site, index));
            }
            foreach (var pair in _benches)
                if (pair.Value != null)
                    conn.Send(new Msg.BenchBuilt { Id = pair.Key, Position = pair.Value.transform.position, Rotation = pair.Value.transform.rotation });
            foreach (var pair in _chests)
                if (pair.Value != null)
                {
                    conn.Send(new Msg.ChestBuilt { Id = pair.Key, Position = pair.Value.transform.position, Rotation = pair.Value.transform.rotation });
                    conn.Send(LocalStorageSync.ContentsMessage(pair.Value));
                }
            foreach (var pair in _fires)
                if (pair.Value != null && !pair.Value.KeepsEmber)
                    conn.Send(new Msg.FireBuilt { Id = pair.Key, Position = pair.Value.Position, Rotation = Quaternion.identity });
            foreach (var pair in _ladders)
                if (pair.Value != null) conn.Send(LadderMessage(pair.Key, pair.Value));
            foreach (var pair in _boards)
                if (pair.Value != null) conn.Send(BoardMessage(pair.Key, pair.Value));
            SendRaftSnapshot(conn);
            conn.Send(FuelMessage());
        }

        // ================= 메시지 처리기 =================

        public static void RegisterServerHandlers()
        {
            NetworkServer.ReplaceHandler<Msg.SitePlaced>((conn, msg) => { if (!CanPlace(conn, msg.Position, "건축 현장 놓기")) { conn.Send(new Msg.SiteRemoved { Id = msg.Id, From = -1 }); return; } msg.From = LocalWorldSync.SlotOf(conn); NetworkServer.SendToReady(msg); });
            NetworkServer.ReplaceHandler<Msg.SiteState>((conn, msg) => { if (!CanWork(conn, msg.Id)) { SendHostState(conn, msg.Id); return; } msg.From = LocalWorldSync.SlotOf(conn); NetworkServer.SendToReady(msg); });
            NetworkServer.ReplaceHandler<Msg.SiteRemoved>(OnServerSiteRemoved);
            NetworkServer.ReplaceHandler<Msg.BenchBuilt>((conn, msg) => { if (!CanPlace(conn, msg.Position, "작업대 놓기")) { conn.Send(new Msg.BenchRemoved { Id = msg.Id, From = -1 }); return; } msg.From = LocalWorldSync.SlotOf(conn); NetworkServer.SendToReady(msg); });
            NetworkServer.ReplaceHandler<Msg.BenchRemoved>(OnServerBenchRemoved);
            NetworkServer.ReplaceHandler<Msg.FireBuilt>((conn, msg) => { if (!CanPlace(conn, msg.Position, "모닥불 놓기")) { conn.Send(new Msg.FireRemoved { Id = msg.Id }); return; } msg.From = LocalWorldSync.SlotOf(conn); NetworkServer.SendToReady(msg); });
            NetworkServer.ReplaceHandler<Msg.ChestBuilt>(OnServerChestBuilt);
            NetworkServer.ReplaceHandler<Msg.ChestRemoved>(OnServerChestRemoved);
            NetworkServer.ReplaceHandler<Msg.LadderBuilt>((conn, msg) => { if (!CanPlace(conn, msg.Position, "사다리 놓기")) { conn.Send(new Msg.LadderRemoved { Id = msg.Id, From = -1 }); return; } msg.From = LocalWorldSync.SlotOf(conn); NetworkServer.SendToReady(msg); });
            // 사다리 철거·문 여닫기는 각자 PC가 하고 알려 온다. 방장은 손이 닿는 곳인지만 보고, 멀면 퍼뜨리지 않는다(멀리서 남의 것을 지우는 조작 대비).
            NetworkServer.ReplaceHandler<Msg.LadderRemoved>((conn, msg) =>
            {
                var ladder = Instance != null && Instance._ladders.TryGetValue(msg.Id, out var l) ? l : null;
                if (!PeerNear(conn, ladder, HostAuthority.ReachRule.Remove + (ladder != null ? ladder.Length : 0f), "사다리 철거")) return;
                msg.From = LocalWorldSync.SlotOf(conn);
                NetworkServer.SendToReady(msg);
            });
            NetworkServer.ReplaceHandler<Msg.BoardBuilt>((conn, msg) => { if (!CanPlace(conn, msg.Position, "통나무 묶음 놓기")) { conn.Send(new Msg.BoardRemoved { Id = msg.Id, From = -1 }); return; } msg.From = LocalWorldSync.SlotOf(conn); NetworkServer.SendToReady(msg); });
            NetworkServer.ReplaceHandler<Msg.BoardRemoved>(OnServerBoardRemoved);
            NetworkServer.ReplaceHandler<Msg.BoardDoorChanged>((conn, msg) =>
            {
                var board = Instance != null && Instance._boards.TryGetValue(msg.Id, out var b) ? b : null;
                if (!PeerNear(conn, board, HostAuthority.ReachRule.Remove, "문 여닫기")) return;
                msg.From = LocalWorldSync.SlotOf(conn);
                NetworkServer.SendToReady(msg);
            });
            NetworkServer.ReplaceHandler<Msg.FireFed>(OnServerFireFed);
            RegisterRaftServerHandlers();
        }

        public static void RegisterClientHandlers()
        {
            NetworkClient.ReplaceHandler<Msg.SitePlaced>(msg => { if (Mine(msg.From)) return; Instance?.ApplyPlaced(msg); });
            NetworkClient.ReplaceHandler<Msg.SiteState>(msg => { if (Mine(msg.From)) return; Instance?.ApplyState(msg); });
            NetworkClient.ReplaceHandler<Msg.SiteRemoved>(msg => { if (Mine(msg.From)) return; Instance?.ApplyRemoved(msg.Id); });
            NetworkClient.ReplaceHandler<Msg.BenchBuilt>(msg => { if (Mine(msg.From)) return; Instance?.ApplyBenchBuilt(msg); });
            NetworkClient.ReplaceHandler<Msg.BenchRemoved>(msg => { if (Mine(msg.From)) return; Instance?.ApplyBenchRemoved(msg.Id); });
            NetworkClient.ReplaceHandler<Msg.FireBuilt>(msg => { if (Mine(msg.From)) return; Instance?.ApplyFireBuilt(msg); });
            NetworkClient.ReplaceHandler<Msg.FireRemoved>(msg => { if (NetworkServer.active) return; Instance?.ApplyFireRemoved(msg.Id); });
            NetworkClient.ReplaceHandler<Msg.ChestBuilt>(msg => { if (Mine(msg.From)) return; Instance?.ApplyChestBuilt(msg); });
            NetworkClient.ReplaceHandler<Msg.ChestRemoved>(msg => { if (Mine(msg.From)) return; Instance?.ApplyChestRemoved(msg.Id); });
            NetworkClient.ReplaceHandler<Msg.LadderBuilt>(msg => { if (Mine(msg.From)) return; Instance?.ApplyLadderBuilt(msg); });
            NetworkClient.ReplaceHandler<Msg.LadderRemoved>(msg => { if (Mine(msg.From)) return; Instance?.ApplyLadderRemoved(msg.Id); });
            NetworkClient.ReplaceHandler<Msg.BoardBuilt>(msg => { if (Mine(msg.From)) return; Instance?.ApplyBoardBuilt(msg); });
            NetworkClient.ReplaceHandler<Msg.BoardRemoved>(msg => { if (Mine(msg.From)) return; Instance?.ApplyBoardRemoved(msg.Id); });
            NetworkClient.ReplaceHandler<Msg.BoardDoorChanged>(msg => { if (Mine(msg.From)) return; Instance?.ApplyDoorChanged(msg); });
            RegisterRaftClientHandlers();
            NetworkClient.ReplaceHandler<Msg.FireFuel>(msg => { if (NetworkServer.active) return; Instance?.ApplyFuel(msg); });
        }

        // 스냅숏은 방장이 From을 비워(0) 보내는데, 0은 방장 자리라 참가자 쪽에서는 "내 것 아님"으로 처리된다.
        private static bool Mine(int from) => from == LocalSession.Slot;

        // ---- 방장 판정(C3·C4): 철거·회수는 방장이 한다 ----
        // 참가자는 회수를 방장에게 묻고(HostAuthorityClient.RequestRemove), 방장이 지운 것만 철거 소식으로 퍼진다.
        // 그래서 참가자가 직접 보낸 철거 소식은 예전 길이거나 조작이다. 퍼뜨리지 않고, 그 사람 화면에 다시 세운다.
        // 예외: 재료를 하나도 안 낸 착공 자리(그냥 취소)와, 방장 섬에 이미 없는 것(같이 지워진 판자 등)은 그대로 둔다.

        // ---- 방장 판정: 놓기·망치질 ----
        // 놓는 것은 각자 PC가 먼저 하고 알려 온다(이 동기화의 방식). 방장은 그 사람이 닿을 수 없는 곳에 놓았거나
        // 멀리서 망치질했다고 하면 다른 사람에게 퍼뜨리지 않고, 그 사람 화면도 되돌린다(놓은 것은 재료 없이 치우고, 망치질은 방장 상태로).
        // 모닥불은 FireRemoved로 그 사람 PC에서 치운다.

        private static void SendHostState(NetworkConnectionToClient conn, long id)
        {
            var site = Instance != null ? Instance.FindSite(id) : null;
            if (site == null) return;
            var state = StateMessage(id, site);
            state.From = -1;
            conn.Send(state);
        }

        private static bool CanPlace(NetworkConnectionToClient conn, Vector3 at, string what) =>
            HostAuthority.HostAuthorityServer.AllowPlace(conn, at, what);

        // 참가자가 직접 철거·여닫기한 것이 손 닿는 곳인지. 방장 자신이거나 방장 섬에 이미 없는 것은 그대로 퍼뜨린다.
        private static bool PeerNear(NetworkConnectionToClient conn, Component target, float reach, string what) =>
            conn is LocalConnectionToClient || target == null
            || HostAuthority.HostAuthorityServer.InReach(conn, target.transform.position, reach, what);

        private static bool CanWork(NetworkConnectionToClient conn, long id)
        {
            var sync = Instance;
            // 방장이 아직 모르는 현장(놓기 소식보다 먼저 옴)은 그대로 둔다.
            if (sync == null || !sync._sites.TryGetValue(id, out var entry) || entry.Site == null) return true;
            return HostAuthority.HostAuthorityServer.AllowSiteWork(conn, entry.Site);
        }

        private static void OnServerSiteRemoved(NetworkConnectionToClient conn, Msg.SiteRemoved msg)
        {
            var sync = Instance;
            var site = sync != null ? sync.FindSite(msg.Id) : null;
            bool fromPeer = !(conn is LocalConnectionToClient);
            if (fromPeer && site != null && (site.IsComplete || site.StageIndex > 0 || site.StagePaid))
            {
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 직접 철거 거절: 구조물 {msg.Id} (방장에게 회수를 물어야 함)");
                int index = sync.Controller != null ? System.Array.IndexOf(sync.Controller.Blueprints, site.Blueprint) : -1;
                if (index >= 0) conn.Send(PlacedMessage(site, index));
                return;
            }
            if (fromPeer && site == null) return;
            msg.From = LocalWorldSync.SlotOf(conn);
            NetworkServer.SendToReady(msg);
        }

        private static void OnServerBenchRemoved(NetworkConnectionToClient conn, Msg.BenchRemoved msg)
        {
            var sync = Instance;
            if (!(conn is LocalConnectionToClient))
            {
                if (sync != null && sync._benches.TryGetValue(msg.Id, out var bench) && bench != null)
                {
                    Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 직접 철거 거절: 작업대 {msg.Id}");
                    conn.Send(new Msg.BenchBuilt { Id = msg.Id, Position = bench.transform.position, Rotation = bench.transform.rotation });
                }
                return;
            }
            msg.From = LocalWorldSync.SlotOf(conn);
            NetworkServer.SendToReady(msg);
        }

        // 통나무 묶음·문도 방장이 회수한다(RemoveRequest). 참가자가 직접 지웠다고 하면 그 사람 화면에 다시 놓는다.
        private static void OnServerBoardRemoved(NetworkConnectionToClient conn, Msg.BoardRemoved msg)
        {
            var sync = Instance;
            if (!(conn is LocalConnectionToClient))
            {
                if (sync != null && sync._boards.TryGetValue(msg.Id, out var board) && board != null)
                {
                    Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 직접 철거 거절: 판자 {msg.Id}");
                    conn.Send(BoardMessage(msg.Id, board));
                }
                return;
            }
            msg.From = LocalWorldSync.SlotOf(conn);
            NetworkServer.SendToReady(msg);
        }

        private static void OnServerChestRemoved(NetworkConnectionToClient conn, Msg.ChestRemoved msg)
        {
            var sync = Instance;
            if (!(conn is LocalConnectionToClient))
            {
                if (sync != null && sync._chests.TryGetValue(msg.Id, out var chest) && chest != null)
                {
                    Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 직접 철거 거절: 보관 상자 {msg.Id}");
                    conn.Send(new Msg.ChestBuilt { Id = msg.Id, Position = chest.transform.position, Rotation = chest.transform.rotation });
                    conn.Send(LocalStorageSync.ContentsMessage(chest));
                }
                return;
            }
            msg.From = LocalWorldSync.SlotOf(conn);
            NetworkServer.SendToReady(msg);
        }

        private const int SpoiledPerWood = (int)(FireSource.WoodSeconds / FireSource.SpoiledSeconds);

        private static void ReturnFuel(NetworkConnectionToClient conn, ResourceType type, int amount)
        {
            if (amount <= 0) return;
            HostAuthority.HostAuthorityServer.Granted(conn, type, amount);
            // 시설 칸에서 돌려받을 때와 같은 메시지(받는 쪽은 가방에 넣고, 가득 차면 발밑에 놓음).
            conn.Send(new LocalStationMessages.StationReturn { Type = (int)type, Amount = amount });
        }

        private static void OnServerFireFed(NetworkConnectionToClient conn, Msg.FireFed msg)
        {
            // 방장 자신이 넣은 장작은 이미 방장 불에 들어가 있다.
            if (conn is LocalConnectionToClient) return;
            var sync = Instance;
            if (sync == null || !sync._fires.TryGetValue(msg.Id, out var fire) || fire == null) return;
            // 방장 판정(C5): 불에 손이 닿는지. 멀면 넣지 않는다(방장 연료 알림이 그 사람 불을 되돌린다). 최대치는 SetFuel이 막는다.
            if (!HostAuthority.HostAuthorityServer.InReach(conn, fire.Position, HostAuthority.ReachRule.Fire, "장작 넣기"))
            {
                // 그 사람 PC에서는 땔감이 이미 가방에서 빠졌다. 돌려주지 않으면 땔감만 잃고 불은 방장 값으로 돌아간다.
                // 늘어난 시간만 오므로 상한 음식(30초) 단위로 세고, 장작만큼 되는 것은 장작으로 본다.
                int spoiled = Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(0f, msg.Seconds) / FireSource.SpoiledSeconds), 0, MaxReturnedWood * SpoiledPerWood);
                ReturnFuel(conn, ResourceType.Wood, spoiled / SpoiledPerWood);
                ReturnFuel(conn, ResourceType.SpoiledFood, spoiled % SpoiledPerWood);
                return;
            }
            fire.SetFuel(fire.Fuel + Mathf.Max(0f, msg.Seconds));
            sync._fireFuel[fire] = fire.Fuel;
        }
    }
}
