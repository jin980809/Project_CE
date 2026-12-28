using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 섬 상태 동기화 1단계: 섬 시계, 채집물 고갈, 바닥 아이템.
    ///
    /// 원칙: 섬 상태는 방장이 정하고 모두에게 보낸다. 다른 기능(인벤토리 등)은 네트워크를 모르고,
    /// 자기 일(캤다, 아이템이 생겼다)을 정적 이벤트로 알리기만 한다. 이 컴포넌트가 그 소식을 메시지로 바꿔 주고받는다.
    /// - 채집물: 누가 캐면 모두의 화면에서 숨는다. 다시 나타나는 시간은 각 PC가 같은 규칙으로 센다.
    /// - 바닥 아이템: 생긴 PC가 번호를 붙여 알리고 모두 같은 자리에 만든다. 줍기는 방장에게 먼저 물어서 한 사람만 가져간다.
    /// - 시계: 방장 시간을 1초마다 보내 맞춘다.
    /// 늦게 들어온 사람에게는 방장이 지금 상태를 한꺼번에 보낸다(<see cref="SendSnapshot"/>).
    ///
    /// 섬 씬에서 <see cref="LocalIslandBootstrap"/>가 붙인다. 메시지 처리기는 접속할 때 미리 등록해 두고(<see cref="RegisterHandlers"/>),
    /// 이 컴포넌트가 없을 때 온 메시지는 버린다(늦게 들어온 사람은 스냅숏으로 따라잡음).
    /// </summary>
    public sealed class LocalWorldSync : MonoBehaviour
    {
        private const float ClockInterval = 1f;
        private const float PruneInterval = 10f;

        public static LocalWorldSync Instance { get; private set; }

        private readonly Dictionary<int, ResourceNode> _nodes = new Dictionary<int, ResourceNode>();
        private readonly Dictionary<ResourceNode, int> _nodeIds = new Dictionary<ResourceNode, int>();
        private readonly Dictionary<long, GroundItem> _items = new Dictionary<long, GroundItem>();
        // 방장만 씀: 이미 누가 가져간 아이템 번호.
        private readonly HashSet<long> _claimed = new HashSet<long>();
        // 방장만 씀: 버린 사람이 도로 주우려 할 때 옆 사람에게 양보하느라 미뤄 둔 줍기(아이템 번호 → 누구, 언제까지).
        private readonly Dictionary<long, (NetworkConnectionToClient Conn, float Until)> _yielding = new Dictionary<long, (NetworkConnectionToClient Conn, float Until)>();
        private readonly List<long> _due = new List<long>();
        // 양보하는 시간(초, 옆 사람의 자동 줍기 부탁이 오고도 남는 시간)과 옆에 있다고 보는 거리(아이템에서 m).
        private const float YieldSeconds = 1f, YieldRange = 3f;
        private readonly List<long> _stale = new List<long>();
        private long _nextItem;
        private float _nextClock, _nextPrune;

        private void Awake()
        {
            Instance = this;
            // 다시 들어온 같은 자리 번호와 겹치지 않게 시작 번호를 섞는다.
            _nextItem = (long)Random.Range(0, 1 << 20) << 16;
            ResourceNode.Harvested += OnLocalHarvest;
            ResourceNode.Worked += OnLocalWorked;
            GroundItem.Spawned += OnLocalSpawn;
            GroundItem.PickupGate = AllowPickup;
            GroundItem.CrackGate = AllowCrack;
            ResourceNode.BananaGate = AllowBananas;
            TerrainDig.RequestGate = RequestDig;
            GroundItem.BuryGate = BuryItem;
            GroundItem.SpoiledByHost = true;
            WorldMorning.Came += SpoilItems;
        }

        private void Start()
        {
            IndexNodes();
        }

        private void OnDestroy()
        {
            ResourceNode.Harvested -= OnLocalHarvest;
            ResourceNode.Worked -= OnLocalWorked;
            GroundItem.Spawned -= OnLocalSpawn;
            GroundItem.SpoiledByHost = false;
            WorldMorning.Came -= SpoilItems;
            if (GroundItem.PickupGate == (System.Func<GroundItem, bool>)AllowPickup) GroundItem.PickupGate = null;
            if (GroundItem.CrackGate == (System.Func<GroundItem, bool>)AllowCrack) GroundItem.CrackGate = null;
            if (ResourceNode.BananaGate == (System.Func<ResourceNode, bool>)AllowBananas) ResourceNode.BananaGate = null;
            if (TerrainDig.RequestGate == (System.Func<DigSpot, bool>)RequestDig) TerrainDig.RequestGate = null;
            if (GroundItem.BuryGate == (System.Func<GroundItem, bool>)BuryItem) GroundItem.BuryGate = null;
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (NetworkServer.active && Time.unscaledTime >= _nextClock)
            {
                _nextClock = Time.unscaledTime + ClockInterval;
                NetworkServer.SendToReady(new Msg.ClockSync { Day = WorldClock.Day, Time = WorldClock.Time }, Channels.Unreliable);
            }
            if (_yielding.Count > 0) GrantYielded();
            if (Time.unscaledTime >= _nextPrune)
            {
                _nextPrune = Time.unscaledTime + PruneInterval;
                Prune();
            }
        }

        // ---- 채집물 번호 ----

        // 같은 시드면 모든 PC에서 채집물 자리가 같으므로, 10cm 단위로 반올림한 위치로 번호를 만든다.
        // 같은 번호가 나오면(거의 없음) 생긴 순서대로 1씩 더한다. 생긴 순서도 PC마다 같다.
        private void IndexNodes()
        {
            _nodes.Clear();
            _nodeIds.Clear();
            foreach (var node in ResourceNode.All)
            {
                var p = node.transform.position;
                int id = unchecked(Mathf.RoundToInt(p.x * 10f) * 73856093 ^ Mathf.RoundToInt(p.z * 10f) * 19349663 ^ Mathf.RoundToInt(p.y * 10f) * 83492791);
                while (_nodes.ContainsKey(id)) id = unchecked(id + 1);
                _nodes[id] = node;
                _nodeIds[node] = id;
            }
        }

        private ResourceNode FindNode(int id)
        {
            if (_nodes.Count == 0) IndexNodes();
            return _nodes.TryGetValue(id, out var node) && node != null ? node : null;
        }

        // ---- 이 PC에서 생긴 일 → 보내기 ----

        private void OnLocalHarvest(ResourceNode node)
        {
            if (!NetworkClient.isConnected) return;
            if (_nodeIds.Count == 0) IndexNodes();
            if (_nodeIds.TryGetValue(node, out int id)) NetworkClient.Send(new Msg.NodeHarvested { NodeId = id });
        }

        // 12-15: 서 있는 나무 한 번·쓰러뜨림·통나무 한 토막·바위 한 번. 바뀐 상태를 통째로 보낸다(방장이 판정해 모두에게).
        private void OnLocalWorked(ResourceNode node)
        {
            if (!NetworkClient.isConnected) return;
            if (_nodeIds.Count == 0) IndexNodes();
            if (_nodeIds.TryGetValue(node, out int id)) NetworkClient.Send(StateOf(id, node));
        }

        private static Msg.NodeWorked StateOf(int id, ResourceNode node) => new Msg.NodeWorked
        {
            NodeId = id, Standing = node.Available, Pieces = node.SharedPieces, Yaw = node.StateYaw, From = -1,
        };

        private void OnLocalSpawn(GroundItem item, Vector3 velocity)
        {
            if (!NetworkClient.isConnected) return;
            long id = ((long)(LocalSession.Slot + 1) << 40) | (++_nextItem & 0xFF_FFFF_FFFFL);
            item.NetId = id;
            _items[id] = item;
            NetworkClient.Send(new Msg.ItemSpawned
            {
                Id = id, Type = (int)item.Type, Amount = item.Amount, Position = item.transform.position, Velocity = velocity,
                Durability = item.Durability, Life = item.RemainingLife,
            });
        }

        // 바닥 아이템이 흙에 덮였다(12-22): 방장 화면에서 덮였으면 모두에게서 지운다. 참가자는 방장 답을 기다린다.
        private bool BuryItem(GroundItem item)
        {
            if (!NetworkClient.isConnected || item.NetId == 0) return false;
            // 이미 누가 주웠으면(_claimed) 그 사람에게 날아가게 둔다.
            if (NetworkServer.active && _claimed.Add(item.NetId))
            {
                _yielding.Remove(item.NetId);
                NetworkServer.SendToReady(new Msg.ItemTaken { Id = item.NetId, By = -1 });
            }
            return true;
        }

        // 땅 파기(12-10): 접속 중이면 내 화면에서 먼저 파지 않고 방장에게 묻는다(방장 포함). 허락되면 DigApplied로 모두 같이 판다.
        private static bool RequestDig(DigSpot spot)
        {
            if (!NetworkClient.isConnected) return false;
            // 흙을 뺀 가방을 부탁보다 먼저 보고한다(방장이 흙이 진짜 빠졌는지 본다).
            if (spot.Fill) HostAuthority.HostAuthorityClient.FlushReport();
            NetworkClient.Send(new Msg.DigRequest { X = spot.x, Z = spot.y, Fill = spot.Fill });
            return true;
        }

        private bool AllowPickup(GroundItem item)
        {
            // 번호가 없는 것(이 PC에만 있음)이나 접속이 끊긴 상태면 바로 줍는다.
            if (item.NetId == 0 || !NetworkClient.isConnected) return true;
            NetworkClient.Send(new Msg.ItemClaim { Id = item.NetId });
            return false;
        }

        // 코코넛 깨기: 방장이 허락하면 ItemCracked로 모두 같이 바뀐다.
        private bool AllowCrack(GroundItem item)
        {
            if (item.NetId == 0 || !NetworkClient.isConnected) return true;
            NetworkClient.Send(new Msg.ItemCrack { Id = item.NetId });
            return false;
        }

        // 바나나 따기(12-28): 방장은 바로, 참가자는 방장이 허락하면(OnBananaPick) 딴다.
        private bool AllowBananas(ResourceNode node)
        {
            if (!NetworkClient.isConnected || NetworkServer.active) return true;
            if (_nodeIds.Count == 0) IndexNodes();
            if (_nodeIds.TryGetValue(node, out int id)) NetworkClient.Send(new Msg.BananaPick { NodeId = id });
            return false;
        }

        private static void OnServerBananaPick(NetworkConnectionToClient conn, Msg.BananaPick msg)
        {
            var node = Instance?.FindNode(msg.NodeId);
            if (!HostAuthority.HostAuthorityServer.AllowBananas(conn, node)) return;
            // 딴 것은 GimmickStates로 모두에게 알려진다.
            node.MarkBananasPicked();
            conn.Send(msg);
        }

        private static void OnBananaPick(Msg.BananaPick msg)
        {
            var node = Instance?.FindNode(msg.NodeId);
            var survivor = LocalIslandBootstrap.LocalSurvivor;
            if (node != null && survivor != null && survivor.TryGetComponent<ResourceGatherer>(out var gatherer)) gatherer.TakeBananas(node);
        }

        // ---- 늦게 들어온 사람 ----

        /// <summary>방장: 막 준비된 참가자에게 지금 섬 상태를 보낸다.</summary>
        public void SendSnapshot(NetworkConnectionToClient conn)
        {
            conn.Send(new Msg.ClockSync { Day = WorldClock.Day, Time = WorldClock.Time });

            if (_nodeIds.Count == 0) IndexNodes();
            var nodeIds = new List<int>();
            var remaining = new List<float>();
            var standing = new List<bool>();
            var pieces = new List<int>();
            var yaws = new List<float>();
            foreach (var pair in _nodeIds)
            {
                if (pair.Key == null || !pair.Key.Changed) continue;
                nodeIds.Add(pair.Value);
                remaining.Add(pair.Key.RespawnRemaining);
                standing.Add(pair.Key.Available);
                pieces.Add(pair.Key.SharedPieces);
                yaws.Add(pair.Key.StateYaw);
            }
            conn.Send(new Msg.NodeSnapshot
            {
                NodeIds = nodeIds.ToArray(), Remaining = remaining.ToArray(),
                Standing = standing.ToArray(), Pieces = pieces.ToArray(), Yaws = yaws.ToArray(),
            });

            var ids = new List<long>();
            var types = new List<int>();
            var amounts = new List<int>();
            var positions = new List<Vector3>();
            var remainingLife = new List<float>();
            var durabilities = new List<int>();
            foreach (var item in GroundItem.All)
            {
                if (item == null || item.NetId == 0 || item.Flying || _claimed.Contains(item.NetId)) continue;
                ids.Add(item.NetId);
                types.Add((int)item.Type);
                amounts.Add(item.Amount);
                positions.Add(item.transform.position);
                remainingLife.Add(item.RemainingLife);
                durabilities.Add(item.Durability);
            }
            conn.Send(new Msg.ItemSnapshot
            {
                Ids = ids.ToArray(), Types = types.ToArray(), Amounts = amounts.ToArray(), Positions = positions.ToArray(),
                Remaining = remainingLife.ToArray(), Durabilities = durabilities.ToArray(),
            });

            // 파거나 쌓은 땅: 처음 섬에 같은 순서로 다시 하면 같은 땅이 된다.
            var digs = TerrainDig.Current?.Digs;
            if (digs != null && digs.Count > 0)
            {
                var xs = new float[digs.Count];
                var zs = new float[digs.Count];
                var fills = new bool[digs.Count];
                for (int i = 0; i < digs.Count; i++)
                {
                    xs[i] = digs[i].x;
                    zs[i] = digs[i].y;
                    fills[i] = digs[i].Fill;
                }
                conn.Send(new Msg.DigSnapshot { Xs = xs, Zs = zs, Fills = fills });
            }
        }

        private void Prune()
        {
            _stale.Clear();
            foreach (var pair in _items)
                if (pair.Value == null) _stale.Add(pair.Key);
            foreach (var id in _stale)
            {
                _items.Remove(id);
                _claimed.Remove(id);
            }
        }

        // ================= 메시지 처리기 =================

        /// <summary>방장: 참가자가 보내는 메시지 처리기. 서버가 켜질 때 부른다.</summary>
        public static void RegisterServerHandlers()
        {
            NetworkServer.ReplaceHandler<Msg.NodeHarvested>(OnServerHarvest);
            NetworkServer.ReplaceHandler<Msg.NodeWorked>(OnServerWorked);
            NetworkServer.ReplaceHandler<Msg.ItemSpawned>(OnServerItemSpawned);
            NetworkServer.ReplaceHandler<Msg.ItemClaim>(OnServerItemClaim);
            NetworkServer.ReplaceHandler<Msg.ItemCrack>(OnServerItemCrack);
            NetworkServer.ReplaceHandler<Msg.DigRequest>(OnServerDig);
            NetworkServer.ReplaceHandler<Msg.BananaPick>(OnServerBananaPick);
        }

        /// <summary>모두(방장 포함): 방장이 보내는 메시지 처리기. 클라이언트가 켜질 때 부른다.</summary>
        public static void RegisterClientHandlers()
        {
            NetworkClient.ReplaceHandler<Msg.ClockSync>(OnClock);
            NetworkClient.ReplaceHandler<Msg.NodeHarvested>(OnHarvest);
            NetworkClient.ReplaceHandler<Msg.NodeWorked>(OnWorked);
            NetworkClient.ReplaceHandler<Msg.NodeSnapshot>(OnNodeSnapshot);
            NetworkClient.ReplaceHandler<Msg.NodeRestored>(OnNodeRestored);
            NetworkClient.ReplaceHandler<Msg.ItemSpawned>(OnItemSpawned);
            NetworkClient.ReplaceHandler<Msg.ItemTaken>(OnItemTaken);
            NetworkClient.ReplaceHandler<Msg.ItemCracked>(OnItemCracked);
            NetworkClient.ReplaceHandler<Msg.ItemSnapshot>(OnItemSnapshot);
            NetworkClient.ReplaceHandler<Msg.ItemsSpoiled>(OnItemsSpoiled);
            NetworkClient.ReplaceHandler<Msg.BananaPick>(OnBananaPick);
            NetworkClient.ReplaceHandler<Msg.DigApplied>(OnDigApplied);
            NetworkClient.ReplaceHandler<Msg.DigSnapshot>(OnDigSnapshot);
            NetworkClient.ReplaceHandler<Msg.FillRefused>(OnFillRefused);
            NetworkClient.ReplaceHandler<Msg.RequestDenied>(OnRequestDenied);
        }

        internal static int SlotOf(NetworkConnectionToClient conn) => conn?.authenticationData is LocalPlayerInfo info ? info.Slot : -1;

        // ---- 거절 알리기 (다른 동기화도 같이 씀) ----

        /// <summary>방장: 부탁을 거절했다고 그 사람에게 알린다.</summary>
        internal static void Deny(NetworkConnectionToClient conn, Msg.DenyReason reason)
        {
            if (conn != null) conn.Send(new Msg.RequestDenied { Reason = (byte)reason });
        }

        private static void OnRequestDenied(Msg.RequestDenied msg)
        {
            var reason = (Msg.DenyReason)msg.Reason;
            Debug.Log($"[LocalMulti] 방장이 거절함: {reason}");
            // 거리는 방장이 아는 내 위치로 잰다. 접속이 느리면 조금 늦게 따라오므로 잠시 뒤 다시 하면 된다.
            string text = reason switch
            {
                Msg.DenyReason.PickupTooFar => "아직 주울 수 없어요. 가까이에서 잠시 기다려 주세요",
                Msg.DenyReason.FuelTooFar => "방장과 위치가 맞지 않아요. 잠시 뒤 다시 해 주세요",
                Msg.DenyReason.ReviveTooFar => "동료와 거리가 맞지 않아요. 가까이에서 다시 깨워 주세요",
                Msg.DenyReason.ReviveTooShort => "연결이 느려 깨우지 못했어요. 다시 깨워 주세요",
                _ => null,
            };
            // key를 주어 자동 줍기가 되풀이해 거절돼도 한 줄만 뜬다.
            ProjectCE.Shared.UI.GameNotice.Post(text, key: "request-denied");
        }

        // ---- 방장 ----

        private static void OnServerHarvest(NetworkConnectionToClient conn, Msg.NodeHarvested msg)
        {
            // 방장 판정(C1): 방장 섬에 그 채집물이 남아 있고 손이 닿는지. 아니면 퍼뜨리지 않고,
            // 그 채집에서 튀어나올 바닥 아이템도 막는다(아래 OnServerItemSpawned).
            var node = Instance?.FindNode(msg.NodeId);
            if (!HostAuthority.HostAuthorityServer.AllowHarvest(conn, node))
            {
                // 캔 사람 PC에서는 이미 숨겼다. 방장 섬에 남아 있으면 그 사람 화면에도 되돌린다(이미 캔 것이면 그대로 둠).
                if (node != null && node.Available) conn.Send(new Msg.NodeRestored { NodeId = msg.NodeId });
                return;
            }
            msg.From = SlotOf(conn);
            NetworkServer.SendToReady(msg);
        }

        private static void OnServerWorked(NetworkConnectionToClient conn, Msg.NodeWorked msg)
        {
            // 방장 판정: 방장 섬의 그 채집물에서 한 번 찍어 될 수 있는 상태이고 손이 닿는지. 아니면 방장 섬의 상태로 되돌려 준다.
            var node = Instance?.FindNode(msg.NodeId);
            if (!HostAuthority.HostAuthorityServer.AllowWork(conn, node, msg.Standing, msg.Pieces))
            {
                if (node != null) conn.Send(StateOf(msg.NodeId, node));
                return;
            }
            msg.From = SlotOf(conn);
            // 12-18: 방장 섬에도 바로 적용한다. 전에는 방장 PC가 모두에게 보낸 이 소식을 다음 프레임에 받아서야 바뀌어서,
            // 그 사이 같은 채집물의 다음 소식이 오면 옛 상태로 판정해 거절하고 옛 상태를 되돌려 보냈다(통나무 마지막 토막이 다시 생김).
            // 방장 자신이 찍은 것은 이미 바뀌었고, 아래 소식을 방장 PC가 다시 받아도 같은 상태라 아무것도 바뀌지 않는다.
            if (node != null && !(conn is LocalConnectionToClient)) node.ApplyRemoteState(msg.Standing, msg.Pieces, msg.Yaw, animate: true);
            NetworkServer.SendToReady(msg);
        }

        private static void OnServerItemSpawned(NetworkConnectionToClient conn, Msg.ItemSpawned msg)
        {
            // 방장 판정: 거절한 채집에서 나온 것은 만들지 않고, 만든 사람 화면에서도 지운다.
            if (msg.Amount <= 0 || !System.Enum.IsDefined(typeof(ResourceType), msg.Type)
                || !HostAuthority.HostAuthorityServer.AllowSpawn(conn, (ResourceType)msg.Type, msg.Amount))
            {
                conn.Send(new Msg.ItemTaken { Id = msg.Id, By = -1 });
                return;
            }
            msg.From = SlotOf(conn);
            // 이상한 수명은 기본으로(0). 가장 긴 것은 기절해 쏟은 5분이다.
            if (!(msg.Life > 0f && msg.Life <= MaxItemLife)) msg.Life = 0f;
            NetworkServer.SendToReady(msg);
        }

        private const float MaxItemLife = 600f;

        private static void OnServerItemClaim(NetworkConnectionToClient conn, Msg.ItemClaim msg)
        {
            var sync = Instance;
            if (sync == null || sync._claimed.Contains(msg.Id)) return; // 이미 누가 가져감
            // 방장 판정(B5): 손 닿는 거리인지 보고, 허락한 만큼 그 사람 장부에 적는다.
            // 방장이 모르는 아이템(막은 것, 번호 조작)은 주지 않는다.
            if (!sync._items.TryGetValue(msg.Id, out var item) || item == null)
            {
                // 방장 PC에서 이미 사라진 것이 대부분이다. 답을 안 하면 참가자는 1.5초마다 계속 다시 줍으려 해서,
                // 그 사람 화면에서도 지우라고 알려 준다(By -1 = 아무도 안 가져감).
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 줍기 거절: 방장이 모르는 아이템 {msg.Id}");
                conn.Send(new Msg.ItemTaken { Id = msg.Id, By = -1 });
                return;
            }
            // 버린 사람이 도로 주우려는데 옆에 다른 사람이 있으면 그 사람이 먼저다(12-21 사용자). 잠깐 기다려도 아무도 안 주우면 버린 사람에게 준다.
            if (item.DroppedBy == conn.connectionId && SomeoneElseNear(conn, item.transform.position))
            {
                if (!sync._yielding.ContainsKey(msg.Id)) sync._yielding[msg.Id] = (conn, Time.unscaledTime + YieldSeconds);
                return;
            }
            sync.Grant(conn, msg.Id, item);
        }

        private void Grant(NetworkConnectionToClient conn, long id, GroundItem item)
        {
            if (!HostAuthority.HostAuthorityServer.InReach(conn, item.transform.position, HostAuthority.ReachRule.Pickup, "줍기"))
            {
                Deny(conn, Msg.DenyReason.PickupTooFar);
                return;
            }
            _claimed.Add(id);
            _yielding.Remove(id);
            HostAuthority.HostAuthorityServer.Granted(conn, item.Type, item.Amount, item.Durability);
            NetworkServer.SendToReady(new Msg.ItemTaken { Id = id, By = SlotOf(conn) });
        }

        private void GrantYielded()
        {
            _due.Clear();
            foreach (var pair in _yielding)
                if (Time.unscaledTime >= pair.Value.Until) _due.Add(pair.Key);
            foreach (long id in _due)
            {
                var conn = _yielding[id].Conn;
                _yielding.Remove(id);
                if (_claimed.Contains(id) || conn == null || !conn.isReady) continue;
                if (_items.TryGetValue(id, out var item) && item != null) Grant(conn, id, item);
            }
        }

        private static bool SomeoneElseNear(NetworkConnectionToClient conn, Vector3 at)
        {
            foreach (var survivor in NetworkSurvivor.All)
                if (survivor != null && survivor.connectionToClient != conn && !survivor.Down
                    && (survivor.transform.position - at).sqrMagnitude <= YieldRange * YieldRange) return true;
            return false;
        }

        private static void OnServerItemCrack(NetworkConnectionToClient conn, Msg.ItemCrack msg)
        {
            var sync = Instance;
            if (sync == null || sync._claimed.Contains(msg.Id)) return; // 이미 누가 줍거나 깼다
            if (!sync._items.TryGetValue(msg.Id, out var item) || item == null)
            {
                conn.Send(new Msg.ItemTaken { Id = msg.Id, By = -1 }); // 방장에게 없는 것(OnServerItemClaim과 같음)
                return;
            }
            if (item.Type != ResourceType.Coconut || !HostAuthority.HostAuthorityServer.AllowCrack(conn, item.transform.position)) return;
            int left = item.Amount - 1;
            // 같은 프레임에 온 다음 부탁이 옛 개수로 판정되지 않게 방장 것은 바로 바꾼다.
            if (left > 0) item.SetAmount(left);
            else sync._claimed.Add(msg.Id);
            NetworkServer.SendToReady(new Msg.ItemCracked { Id = msg.Id, Left = left, By = SlotOf(conn) });
        }

        private static void OnServerDig(NetworkConnectionToClient conn, Msg.DigRequest msg)
        {
            // 방장 판정: 삽을 가졌고(쌓기는 흙이 빠졌고) 손이 닿는지, 방장 섬에서 거기를 바꿀 수 있는지(물가·깊이·건물). 허락한 순서가 곧 모두가 바꾸는 순서.
            var center = new Vector3(msg.X, 0f, msg.Z);
            if (msg.Fill)
            {
                // 없는 흙으로 부탁했으면(조작) 쌓지도 돌려주지도 않는다.
                if (!HostAuthority.HostAuthorityServer.AllowSpend(conn, ResourceType.Soil, TerrainDig.SoilPerDig, "흙 쌓기")) return;
                if (!HostAuthority.HostAuthorityServer.AllowFill(conn, center))
                {
                    HostAuthority.HostAuthorityServer.Granted(conn, ResourceType.Soil, TerrainDig.SoilPerDig);
                    conn.Send(new Msg.FillRefused());
                    return;
                }
            }
            else if (!HostAuthority.HostAuthorityServer.AllowDig(conn, center)) return;
            NetworkServer.SendToReady(new Msg.DigApplied { X = msg.X, Z = msg.Z, Fill = msg.Fill });
        }

        // ---- 모두 ----

        private static void OnDigApplied(Msg.DigApplied msg) => TerrainDig.ApplyRemote(new DigSpot(msg.X, msg.Z, msg.Fill));

        private static void OnFillRefused(Msg.FillRefused msg) => TerrainDig.NotifyFillRefused();

        private static void OnDigSnapshot(Msg.DigSnapshot msg)
        {
            if (NetworkServer.active || msg.Xs == null || msg.Zs == null || msg.Fills == null) return; // 방장 땅이 기준
            var digs = new DigSpot[Mathf.Min(msg.Xs.Length, msg.Zs.Length, msg.Fills.Length)];
            for (int i = 0; i < digs.Length; i++) digs[i] = new DigSpot(msg.Xs[i], msg.Zs[i], msg.Fills[i]);
            TerrainDig.ReplaceAllRemote(digs);
        }

        private static void OnClock(Msg.ClockSync msg)
        {
            if (NetworkServer.active) return; // 방장 시계가 기준
            // 밤을 넘긴 직후 늦게 온 옛 시각을 받으면 밤으로 되돌아갔다가 아침이 두 번 온다(옷 내구도가 두 번 닳음).
            if (msg.Day < WorldClock.Day && Time.unscaledTime - NightSleep.DawnAt < 3f) return;
            WorldClock.Day = msg.Day;
            WorldClock.Time = msg.Time;
        }

        private static void OnHarvest(Msg.NodeHarvested msg)
        {
            var sync = Instance;
            if (sync == null || msg.From == LocalSession.Slot) return; // 내가 캔 것은 이미 숨겼다
            sync.FindNode(msg.NodeId)?.ApplyRemoteHarvest();
        }

        private static void OnWorked(Msg.NodeWorked msg)
        {
            var sync = Instance;
            if (sync == null || msg.From == LocalSession.Slot) return; // 내가 찍은 것은 이미 바뀌었다
            // 거절로 되돌려 받은 것(From -1)은 바로 그 자세로, 다른 사람이 찍은 것은 넘어가는 모습을 보인다.
            sync.FindNode(msg.NodeId)?.ApplyRemoteState(msg.Standing, msg.Pieces, msg.Yaw, animate: msg.From >= 0);
        }

        // 방장이 내 채집을 거절했다. 내 PC에서만 숨긴 채집물을 다시 보이게 한다.
        private static void OnNodeRestored(Msg.NodeRestored msg)
        {
            if (NetworkServer.active) return;
            Instance?.FindNode(msg.NodeId)?.ApplyRemoteRestore();
        }

        private static void OnNodeSnapshot(Msg.NodeSnapshot msg)
        {
            var sync = Instance;
            if (sync == null || msg.NodeIds == null) return;
            for (int i = 0; i < msg.NodeIds.Length; i++)
            {
                var node = sync.FindNode(msg.NodeIds[i]);
                if (node == null) continue;
                float remaining = msg.Remaining != null && i < msg.Remaining.Length ? msg.Remaining[i] : -1f;
                bool standing = msg.Standing != null && i < msg.Standing.Length && msg.Standing[i];
                int pieces = msg.Pieces != null && i < msg.Pieces.Length ? msg.Pieces[i] : 0;
                float yaw = msg.Yaws != null && i < msg.Yaws.Length ? msg.Yaws[i] : 0f;
                node.ApplyRemoteState(standing, pieces, yaw, standing ? -1f : remaining);
            }
        }

        private static void OnItemSpawned(Msg.ItemSpawned msg)
        {
            var sync = Instance;
            if (sync == null || msg.From == LocalSession.Slot || sync._items.ContainsKey(msg.Id)) return;
            sync._items[msg.Id] = GroundItem.SpawnRemote(msg.Id, (ResourceType)msg.Type, msg.Amount, msg.Position, msg.Velocity, msg.Life, msg.Durability);
        }

        private static void OnItemTaken(Msg.ItemTaken msg)
        {
            var sync = Instance;
            if (sync == null || !sync._items.TryGetValue(msg.Id, out var item) || item == null) return;
            if (msg.By == LocalSession.Slot)
            {
                item.GrantPickup(LocalIslandBootstrap.LocalSurvivor);
                return;
            }
            sync._items.Remove(msg.Id);
            Destroy(item.gameObject);
        }

        private static void OnItemCracked(Msg.ItemCracked msg)
        {
            var sync = Instance;
            if (sync == null) return;
            var survivor = LocalIslandBootstrap.LocalSurvivor;
            var at = survivor != null ? survivor.position : Vector3.zero;
            if (sync._items.TryGetValue(msg.Id, out var item) && item != null)
            {
                at = item.transform.position;
                item.SetAmount(msg.Left);
            }
            if (msg.Left <= 0) sync._items.Remove(msg.Id);
            // 이 PC에서는 그사이 사라졌어도 방장이 허락한 것은 받는다.
            if (msg.By == LocalSession.Slot && survivor != null && survivor.TryGetComponent<ResourceGatherer>(out var gatherer)) gatherer.TakeCracked(at);
        }

        // 방장: 아침에 바닥의 날고기·날생선이 상한다. 이미 누가 집어 간 것(날아가는 중)은 집은 사람 것이라 그대로 둔다.
        private void SpoilItems()
        {
            if (!NetworkServer.active) return;
            var ids = new List<long>();
            foreach (var pair in _items)
                if (pair.Value != null && !_claimed.Contains(pair.Key) && pair.Value.Spoil()) ids.Add(pair.Key);
            if (ids.Count > 0) NetworkServer.SendToReady(new Msg.ItemsSpoiled { Ids = ids.ToArray() });
        }

        private static void OnItemsSpoiled(Msg.ItemsSpoiled msg)
        {
            var sync = Instance;
            if (sync == null || msg.Ids == null || NetworkServer.active) return;
            foreach (long id in msg.Ids)
                if (sync._items.TryGetValue(id, out var item) && item != null) item.Spoil();
        }

        private static void OnItemSnapshot(Msg.ItemSnapshot msg)
        {
            var sync = Instance;
            if (sync == null || msg.Ids == null) return;
            for (int i = 0; i < msg.Ids.Length; i++)
            {
                if (sync._items.ContainsKey(msg.Ids[i])) continue;
                // 이미 땅에 있는 것이라 속도 없이 그 자리에 둔다(살짝 떨어져 바닥에 닿음).
                float life = msg.Remaining != null && i < msg.Remaining.Length ? msg.Remaining[i] : 0;
                sync._items[msg.Ids[i]] = GroundItem.SpawnRemote(msg.Ids[i], (ResourceType)msg.Types[i], msg.Amounts[i], msg.Positions[i] + Vector3.up * .05f, Vector3.zero, life,
                    msg.Durabilities != null && i < msg.Durabilities.Length ? msg.Durabilities[i] : 0);
            }
        }
    }
}
