using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.Construction;
using ProjectCE.Features.Hunting;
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
            NetworkServer.ReplaceHandler<Msg.RemoveRequest>(OnRemoveRequest);
            NetworkServer.ReplaceHandler<Msg.CraftRequest>(OnCraftRequest);
            NetworkServer.ReplaceHandler<Msg.VitalsReport>(HostVitalsServer.OnVitalsReport);
            NetworkServer.ReplaceHandler<Msg.MapReport>(OnMapReport);
            NetworkServer.ReplaceHandler<Msg.RecipesReport>(OnRecipesReport);
        }

        // 밝힌 지도가 이보다 크면(다른 섬 크기의 수십 배) 잘못 온 것으로 보고 버린다.
        private const int MaxMapBytes = 64 * 1024;

        // 밝힌 지도는 판정하지 않고(누가 어디를 지나갔는지는 그 사람 PC만 안다) 섬 세이브에 쓰려고 기억만 한다.
        private static void OnMapReport(NetworkConnectionToClient conn, Msg.MapReport msg)
        {
            var player = HostPlayers.GetOrCreate(conn.connectionId);
            if (player == null || msg.Map == null || msg.Map.Length > MaxMapBytes) return;
            // 저장본 지도를 보냈는데 그걸 적용하기 전에 보낸 보고(옛 지도)다.
            if (msg.Restored < player.RestoreSeq) return;
            player.Map = msg.Map;
        }

        // 만들어 본 제작법도 판정하지 않고 섬 세이브에 쓰려고 기억만 한다. 표에 있는 것만 받으므로 커지지 않는다.
        private static void OnRecipesReport(NetworkConnectionToClient conn, Msg.RecipesReport msg)
        {
            var player = HostPlayers.GetOrCreate(conn.connectionId);
            if (player == null || msg.Ids == null || msg.Restored < player.RestoreSeq) return;
            var known = new HashSet<string>();
            foreach (string id in msg.Ids)
                if (RecipeDatabase.Get(id) != null) known.Add(id);
            player.Recipes = new string[known.Count];
            known.CopyTo(player.Recipes);
        }

        private static void OnBagReport(NetworkConnectionToClient conn, Msg.BagReport msg)
        {
            var player = HostPlayers.GetOrCreate(conn.connectionId);
            if (player == null) return; // 섬이 아직 안 열려 가방 규칙을 모른다. 참가자가 다음 변화 때 다시 보낸다.
            // 저장본의 가방을 보냈는데 그걸 적용하기 전에 보낸 보고(옛 가방)다. 사본을 되돌리지 않게 버린다.
            if (msg.Restored < player.RestoreSeq) return;
            bool first = !player.BagKnown;
            Unexplained.Clear();
            Repaired.Clear();
            if (!player.AcceptReport(msg.AppliedRequest, msg.Types, msg.Counts, Time.unscaledTime, Unexplained, msg.Durabilities, Repaired))
            {
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 가방 보고를 받지 않음 (적용한 요청 {msg.AppliedRequest} < 방장이 답한 요청 {player.LastAnswered}, 또는 칸 수·개수가 맞지 않음)");
                return;
            }
            player.BagDay = WorldClock.Day;
            // 섬에 막 들어온 사람: 섬 저장본에 그 사람 가방·수치가 남아 있으면 되돌려 보낸다.
            if (first)
            {
                PlayerSaveSection.OnJoined(conn, player);
                NoteIslandReady(conn);
            }
            // 방장 자신(접속 0)은 판정을 거치지 않고 자기 PC에서 바로 받으므로 장부에 적히지 않는다. 그래서 기록하지 않는다.
            if (conn is LocalConnectionToClient) return;
            // 지금은 관찰만: 장부에 안 적힌 증가를 기록한다. 막는 건 정상 플레이에서 이 로그가 안 찍히는 걸 확인한 뒤.
            foreach (var (type, amount) in Unexplained)
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 방장이 모르는 증가: {type} +{amount}");
            foreach (var (type, was, now) in Repaired)
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 방장이 모르는 내구도 증가: {type} {was} → {now}");
        }

        private static readonly List<(ResourceType Type, int Amount)> Unexplained = new List<(ResourceType Type, int Amount)>();
        private static readonly List<(ResourceType Type, int Was, int Now)> Repaired = new List<(ResourceType Type, int Was, int Now)>();

        // ================= 위치 (B1) =================
        // 참가자 위치는 그 사람 PC가 보내므로, 방장은 최대 속도로만 따라간 위치(TrustedPosition)로 거리를 잰다.

        private static readonly Dictionary<int, TrustedPosition> Positions = new Dictionary<int, TrustedPosition>();
        private static readonly List<int> GonePositions = new List<int>();

        /// <summary>매 프레임(방장): 참가자 아바타 위치를 받아 믿는 위치를 따라가게 한다.</summary>
        internal static void TickPositions(float dt)
        {
            foreach (var conn in NetworkServer.connections.Values)
            {
                if (conn == null || conn is LocalConnectionToClient || conn.identity == null) continue;
                if (!Positions.TryGetValue(conn.connectionId, out var trusted))
                {
                    Positions[conn.connectionId] = trusted = new TrustedPosition();
                    // 방장 쪽 아바타는 생성 자리에서 시작해 참가자 위치를 받으면 옮겨 간다. 그 첫 이동은 바로 믿는다.
                    trusted.Release(TrustedPosition.JoinSeconds);
                }
                var p = conn.identity.transform.position;
                if (trusted.Follow(p.x, p.y, p.z, dt))
                    Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 위치가 너무 빨리 바뀜: 보고 위치가 {trusted.Lag:0}m 앞섬. 따라잡을 때까지 거리 판정은 방장이 믿는 위치로 한다.");
            }
            GonePositions.Clear();
            foreach (int id in Positions.Keys)
                if (!NetworkServer.connections.ContainsKey(id)) GonePositions.Add(id);
            foreach (int id in GonePositions) Positions.Remove(id);
        }

        internal static void ClearPositions() => Positions.Clear();

        /// <summary>
        /// 방장: 그 사람 PC에 섬이 열렸다(첫 가방 보고). 잠깐 보고 위치를 바로 믿는다.
        /// 아바타가 생길 때 주는 유예(JoinSeconds)는 시간으로만 재서, 참가자 섬이 늦게 열리면 그 전에 끝난다.
        /// 그러면 방장이 믿는 위치가 생성 자리에 남아 수백 m를 9m/s로 따라가는 동안 채집·상자·장작이 모두 거절됐다(12-11 빌드).
        /// </summary>
        private static void NoteIslandReady(NetworkConnectionToClient conn)
        {
            if (conn == null || conn is LocalConnectionToClient) return;
            if (!Positions.TryGetValue(conn.connectionId, out var trusted))
                Positions[conn.connectionId] = trusted = new TrustedPosition();
            trusted.Release(TrustedPosition.IslandReadySeconds);
        }

        /// <summary>방장: 그 사람이 쓰러졌다 깨어났다(거점으로 옮겨짐). 잠깐 보고 위치를 바로 믿는다.</summary>
        public static void NoteWoke(NetworkConnectionToClient conn)
        {
            if (conn == null || conn is LocalConnectionToClient) return;
            if (Positions.TryGetValue(conn.connectionId, out var trusted)) trusted.Release(TrustedPosition.WakeSeconds);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>방장: 그 사람이 테스트 이동(구조물 이동 창)으로 옮겨졌다. 잠깐 보고 위치를 바로 믿는다. 출시 빌드에는 없다.</summary>
        public static void NoteDebugTravel(NetworkConnectionToClient conn)
        {
            if (conn == null || conn is LocalConnectionToClient) return;
            if (Positions.TryGetValue(conn.connectionId, out var trusted)) trusted.Release(TrustedPosition.DebugTravelSeconds);
        }

        /// <summary>방장: 그 사람이 테스트 창으로 상태 이상·포만감·수분을 바꿨다. 잠깐 수치 보고를 그대로 믿는다. 출시 빌드에는 없다.</summary>
        public static void NoteDebugVitals(NetworkConnectionToClient conn)
        {
            if (conn == null || conn is LocalConnectionToClient) return;
            if (HostPlayers.TryGet(conn.connectionId, out var player)) player.Vitals.Release(Time.unscaledTime);
        }
#endif

        /// <summary>방장이 믿는 그 사람 위치. 아바타가 없으면(접속 직후) null.</summary>
        public static Vector3? PositionOf(NetworkConnectionToClient conn)
        {
            if (conn == null || conn.identity == null) return null;
            if (!(conn is LocalConnectionToClient) && Positions.TryGetValue(conn.connectionId, out var trusted) && trusted.Known)
                return new Vector3(trusted.X, trusted.Y, trusted.Z);
            return conn.identity.transform.position;
        }

        /// <summary>
        /// 다른 동기화(줍기·상자·장작 등)가 쓰는 거리 판정. 그 접속의 아바타와 target 사이가 reach 안이면 true.
        /// 아바타가 아직 없으면(접속 직후) 보지 않고 허락한다. 거절이면 이유를 남긴다.
        /// </summary>
        public static bool InReach(NetworkConnectionToClient conn, Vector3 target, float reach, string what)
        {
            var at = PositionOf(conn);
            if (at == null) return true;
            float distance = Vector3.Distance(at.Value, target);
            var verdict = ReachRule.Check(distance, reach);
            if (!verdict.Ok)
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} {what} 거절: {verdict.Reason} ({distance:0.0}m > {reach}m)");
            return verdict.Ok;
        }

        /// <summary>방장: 그 사람이 침대에서 자고 아침을 맞았다. 출혈·중독이 한 번에 사라진 보고를 인정한다(12-23).</summary>
        public static void NoteSlept(NetworkConnectionToClient conn)
        {
            if (conn == null || conn is LocalConnectionToClient) return;
            if (HostPlayers.TryGet(conn.connectionId, out var player)) player.Vitals.AddSleep(Time.unscaledTime);
        }

        /// <summary>방장: 그 사람 가방 사본에 이 물건이 있는지. 방장 자신이거나 가방을 아직 모르면 true.</summary>
        public static bool HasItem(NetworkConnectionToClient conn, ResourceType type)
        {
            if (conn == null || conn is LocalConnectionToClient) return true;
            if (!HostPlayers.TryGet(conn.connectionId, out var player) || !player.BagKnown) return true;
            return player.Bag.Count(type) > 0;
        }

        /// <summary>InReach와 같지만 기록을 남기지 않는다(자주 오는 메시지용).</summary>
        public static bool Near(NetworkConnectionToClient conn, Vector3 target, float reach)
        {
            if (!Finite(target)) return false;
            var at = PositionOf(conn);
            return at == null || ReachRule.Check(Vector3.Distance(at.Value, target), reach).Ok;
        }

        /// <summary>방장이 허락해서 그 사람 가방에 들어갈 것을 장부에 적는다. 다음 가방 보고에서 이만큼의 증가는 정상으로 본다.</summary>
        /// <param name="durability">쓰던 도구면 남은 내구도. 0은 새것이거나 닳지 않는 것.</param>
        public static void Granted(NetworkConnectionToClient conn, ResourceType type, int amount, int durability = 0)
        {
            if (conn == null || amount <= 0) return;
            HostPlayers.GetOrCreate(conn.connectionId)?.GrantUsed(type, amount, Time.unscaledTime, durability);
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
                int durability = player.Bag.DurabilityAt(msg.Slot);
                int taken = DropRule.Apply(player, msg.Slot, msg.Amount);
                // 방장이 만든다. 팀장님 동기화(GroundItem.Spawned → ItemSpawned)가 모두에게 퍼뜨린다.
                var item = GroundItem.Spawn(type, taken, msg.Position, msg.Velocity, durability: durability);
                item.DroppedBy = conn.connectionId;
                result.ItemId = item.NetId;
                result.Type = (int)type;
                result.Amount = taken;
                result.Durability = durability;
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
            var at = PositionOf(conn);
            float distance = at != null ? Vector3.Distance(msg.Position, at.Value) : 0f;
            return DropRule.Check(player, msg.Slot, msg.Amount, distance);
        }

        // ================= 회수 (C3·C4) =================
        // 참가자는 직접 지우지 않고 묻는다. 방장이 자기 섬에서 지우면 팀장님 동기화(LocalBuildSync)가 모두에게 철거를 알리고,
        // 돌려받을 재료는 방장이 그 사람 앞 바닥에 떨어뜨린다(12-23). 상자는 방장 사본의 물건을 쏟는다.

        // 사다리는 아직 이 길을 타지 않는다(T08에서 사다리 회수를 바꾸는 중).

        private static void OnRemoveRequest(NetworkConnectionToClient conn, Msg.RemoveRequest msg)
        {
            var refund = new List<ResourceCost>();
            // 지우고 나면 자리를 알 수 없으므로 먼저 적어 둔다.
            var spot = RemoveSpot(msg);
            string reason = Remove(conn, msg, refund);
            var result = new Msg.RemoveResult { TargetId = msg.TargetId, Accepted = reason == null, Reason = reason };
            if (reason == null)
            {
                // 12-23: 재료는 방장이 그 사람 앞 바닥에 떨어뜨린다. 주울 때 장부에 적힌다(LocalWorldSync.Grant). 결과의 재료는 안내 문구용.
                var picker = PositionOf(conn) ?? spot;
                GroundDrops.Scatter(refund, spot, picker, (type, at, velocity) => GroundItem.Spawn(type, 1, at, velocity));
                result.Types = new int[refund.Count];
                result.Counts = new int[refund.Count];
                for (int i = 0; i < refund.Count; i++)
                {
                    result.Types[i] = (int)refund[i].Type;
                    result.Counts[i] = refund[i].Amount;
                }
            }
            else
            {
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 회수 거절: {reason} ({(Msg.RemoveKind)msg.Kind} {msg.TargetId})");
            }
            conn.Send(result);
        }

        private static Vector3 RemoveSpot(Msg.RemoveRequest msg)
        {
            MonoBehaviour target = (Msg.RemoveKind)msg.Kind switch
            {
                Msg.RemoveKind.Site => Find(ConstructionSite.All, msg.TargetId),
                Msg.RemoveKind.Workbench => Find(Workbench.All, msg.TargetId),
                Msg.RemoveKind.Chest => Find(StorageChest.All, msg.TargetId),
                Msg.RemoveKind.Board => Find(PlacedBoard.All, msg.TargetId),
                Msg.RemoveKind.Lookout => Find(FieldLadder.All, msg.TargetId),
                Msg.RemoveKind.Raft => Find(FieldRaft.All, msg.TargetId),
                Msg.RemoveKind.Campfire => Find(PlacedCampfire.All, msg.TargetId),
                Msg.RemoveKind.Farm => Farming.FarmThing.Find(msg.TargetId),
                _ => null,
            };
            return target != null ? target.transform.position : Vector3.zero;
        }

        private static string Remove(NetworkConnectionToClient conn, Msg.RemoveRequest msg, List<ResourceCost> refund)
        {
            switch ((Msg.RemoveKind)msg.Kind)
            {
                case Msg.RemoveKind.Site:
                {
                    var site = Find(ConstructionSite.All, msg.TargetId);
                    if (site == null || site.IsDemolishing) return RejectReasons.NotFound;
                    if (site.HasDependents) return RejectReasons.HasDependents;
                    if (!Reach(conn, site.DistanceToWorker, ReachRule.Remove)) return RejectReasons.TooFar;
                    var controller = Object.FindFirstObjectByType<ConstructionController>();
                    if (controller == null) return RejectReasons.NotFound;
                    controller.RemoveForPeer(site, refund);
                    return null;
                }
                case Msg.RemoveKind.Farm:
                {
                    var thing = Farming.FarmThing.Find(msg.TargetId);
                    var facility = thing != null ? thing.Facility : null;
                    if (facility == null) return RejectReasons.NotFound;
                    if (!Reach(conn, facility.DistanceTo, ReachRule.Remove)) return RejectReasons.TooFar;
                    refund.AddRange(facility.Demolish());
                    return null;
                }
                case Msg.RemoveKind.Workbench:
                {
                    var bench = Find(Workbench.All, msg.TargetId);
                    if (bench == null) return RejectReasons.NotFound;
                    if (!Reach(conn, bench.DistanceTo, ReachRule.Remove)) return RejectReasons.TooFar;
                    refund.AddRange(bench.Demolish());
                    return null;
                }
                case Msg.RemoveKind.Chest:
                {
                    var chest = Find(StorageChest.All, msg.TargetId);
                    if (chest == null) return RejectReasons.NotFound;
                    if (!Reach(conn, chest.DistanceTo, ReachRule.Remove)) return RejectReasons.TooFar;
                    refund.AddRange(chest.Demolish()); // 방장 사본의 물건을 바닥에 쏟는다(진짜 내용)
                    return null;
                }
                case Msg.RemoveKind.Board:
                {
                    var board = Find(PlacedBoard.All, msg.TargetId);
                    if (board == null) return RejectReasons.NotFound;
                    if (board.HasPosts) return RejectReasons.HasDependents;
                    if (!Reach(conn, board.DistanceTo, ReachRule.Remove)) return RejectReasons.TooFar;
                    refund.AddRange(board.Demolish());
                    return null;
                }
                case Msg.RemoveKind.Lookout:
                {
                    var ladder = Find(FieldLadder.All, msg.TargetId);
                    if (ladder == null || !ladder.TryGetComponent<PlacedLookout>(out var lookout)) return RejectReasons.NotFound;
                    if (!Reach(conn, lookout.DistanceTo, ReachRule.Remove)) return RejectReasons.TooFar;
                    refund.AddRange(lookout.Demolish());
                    return null;
                }
                case Msg.RemoveKind.Raft:
                {
                    var raft = Find(FieldRaft.All, msg.TargetId);
                    if (raft == null) return RejectReasons.NotFound;
                    if (raft.Occupied) return RejectReasons.Occupied;
                    if (!Reach(conn, raft.DistanceTo, ReachRule.Remove)) return RejectReasons.TooFar;
                    refund.AddRange(raft.Demolish());
                    return null;
                }
                case Msg.RemoveKind.Campfire:
                {
                    var fire = Find(PlacedCampfire.All, msg.TargetId);
                    if (fire == null) return RejectReasons.NotFound;
                    if (!Reach(conn, fire.DistanceTo, ReachRule.Remove)) return RejectReasons.TooFar;
                    refund.AddRange(fire.Demolish()); // 방장 사본의 음식·물을 바닥에 쏟는다
                    return null;
                }
                default:
                    return RejectReasons.BadValue;
            }
        }

        private static T Find<T>(IReadOnlyList<T> all, long id) where T : MonoBehaviour
        {
            if (id == 0) return null;
            foreach (var item in all)
                if (item != null && item.isActiveAndEnabled && NetIdOf(item) == id) return item;
            return null;
        }

        private static long NetIdOf(MonoBehaviour item) => item switch
        {
            ConstructionSite site => site.NetId,
            Workbench bench => bench.NetId,
            StorageChest chest => chest.NetId,
            PlacedBoard board => board.NetId,
            FieldLadder ladder => ladder.NetId,
            FieldRaft raft => raft.NetId,
            PlacedCampfire fire => fire.NetId,
            _ => 0,
        };

        // 대상이 정한 거리 재기(가장자리까지)로 그 사람 아바타와의 거리를 본다. 아바타가 없으면(접속 직후) 보지 않는다.
        private static bool Reach(NetworkConnectionToClient conn, System.Func<Vector3, float> distanceFrom, float reach)
        {
            var at = PositionOf(conn);
            if (at == null) return true;
            return ReachRule.Check(distanceFrom(at.Value), reach).Ok;
        }

        // ================= 제작 (C8) =================
        // 참가자는 만들기 전에 묻는다. 방장 사본에 재료가 있으면 사본에서 빼고 허락한다.
        // 만든 결과(또는 그만두고 돌려받는 재료)는 나중에 참가자 가방에 들어오므로 장부에 길게 적어 둔다.

        /// <summary>제작 시간에 더해 결과가 가방 보고에 나타나기를 기다리는 시간(초).</summary>
        private const float CraftExtraSeconds = 60f;

        private static void OnCraftRequest(NetworkConnectionToClient conn, Msg.CraftRequest msg)
        {
            var player = HostPlayers.GetOrCreate(conn.connectionId);
            if (player != null && !player.TryBegin(msg.RequestId)) return;

            var recipe = string.IsNullOrEmpty(msg.RecipeId) ? null : RecipeDatabase.Get(msg.RecipeId);
            int count = msg.Count;
            // 여러 개를 한 번에 만들면 재료도 그 배수만큼 있어야 한다.
            var costs = recipe == null || count < 1 || count > CraftingRecipe.MaxBatch ? null : recipe.CostsFor(count);
            var verdict = costs == null
                ? Verdict.Deny(RejectReasons.BadRecipe)
                : CraftRule.Check(player, costs, recipe.Where == CraftingRecipe.Place.Workbench, NearestBench(conn));
            if (verdict.Ok)
            {
                CraftRule.Apply(player, costs);
                float now = Time.unscaledTime;
                float wait = recipe.Seconds + CraftExtraSeconds;
                // 다 만들면 결과가, 그만두면 재료가 돌아온다. 둘 중 하나만 오는 게 정상이지만 지금 장부는 둘 다 적어 둔다.
                player.Grant(recipe.Output, recipe.OutputAmount * count, now, wait);
                foreach (var cost in costs) player.Grant(cost.Type, cost.Amount, now, wait);
            }
            else
            {
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 제작 거절: {verdict.Reason} ({msg.RecipeId})");
            }
            conn.Send(new Msg.CraftResult { RequestId = msg.RequestId, Accepted = verdict.Ok, Reason = verdict.Reason });
        }

        private static float NearestBench(NetworkConnectionToClient conn)
        {
            var at = PositionOf(conn);
            if (at == null) return 0f;
            var position = at.Value;
            float best = float.PositiveInfinity;
            foreach (var bench in Workbench.All)
                if (bench != null && bench.isActiveAndEnabled) best = Mathf.Min(best, bench.DistanceTo(position));
            return best;
        }

        // ================= 채집 (C1) =================
        // 참가자가 캤다고 알리면(LocalWorldSync) 방장 섬에서 그 채집물이 남아 있고 손이 닿는지 본다.
        // 캔 재료는 참가자 PC에서 바닥으로 튀어나오므로, 허락한 채집은 "생겨도 됨", 거절한 채집은 "생기면 안 됨"으로 적는다.

        /// <summary>방장: 참가자의 채집을 받아들일지. 방장 자신의 채집은 늘 true.</summary>
        public static bool AllowHarvest(NetworkConnectionToClient conn, ResourceNode node)
        {
            if (conn == null || conn is LocalConnectionToClient) return true;
            string reason = null;
            if (node == null) reason = RejectReasons.NotFound;
            else if (!node.Available) reason = RejectReasons.Depleted;
            else if (!InReach(conn, node.transform.position, ReachRule.Harvest, "채집")) reason = RejectReasons.TooFar;
            if (node != null) HostPlayers.GetOrCreate(conn.connectionId)?.ExpectSpawn(node.Type, node.Amount, Time.unscaledTime, reason == null);
            // 화물 잔해에서 하나 더 나오는 붕대·옷.
            if (node != null && node.Extra.HasValue) HostPlayers.GetOrCreate(conn.connectionId)?.ExpectSpawn(node.Extra.Value, 1, Time.unscaledTime, reason == null);
            if (reason != null && reason != RejectReasons.TooFar)
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 채집 거절: {reason}");
            return reason == null;
        }

        /// <summary>방장: 바나나를 따도 되는지(달려 있고 손이 닿음). 허락하면 떨어질 바나나를 장부에 적는다.</summary>
        public static bool AllowBananas(NetworkConnectionToClient conn, ResourceNode node)
        {
            if (node == null || !node.BananasRipe) return false;
            if (conn == null || conn is LocalConnectionToClient) return true;
            if (!InReach(conn, node.transform.position, ReachRule.Harvest, "바나나 따기")) return false;
            ExpectDrops(conn, ResourceType.Banana, ResourceNode.BananasPerTree, BerrySeconds);
            return true;
        }

        /// <summary>
        /// 방장 판정: 바닥의 코코넛을 깨도 되는지(손이 닿고 도끼·돌칼이 있음). 허락하면 나올 과육·껍데기를 장부에 적는다.
        /// 가방이 차면 바닥에 떨어지므로 바닥에 생기는 장부에도 적는다.
        /// </summary>
        public static bool AllowCrack(NetworkConnectionToClient conn, Vector3 coconut)
        {
            if (conn == null || conn is LocalConnectionToClient) return true;
            if (!InReach(conn, coconut, ReachRule.Pickup, "코코넛 깨기")) return false;
            if (!HasItem(conn, ResourceType.StoneAxe) && !HasItem(conn, ResourceType.EmergencyAxe) && !HasItem(conn, ResourceType.StoneKnife)
                && !HasItem(conn, ResourceType.SwissKnife))
            {
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 코코넛 깨기 거절: 도끼·돌칼이 없다");
                return false;
            }
            foreach (var got in new[] { ResourceType.CoconutFlesh, ResourceType.CoconutShell })
            {
                Granted(conn, got, 1);
                HostPlayers.GetOrCreate(conn.connectionId)?.ExpectSpawn(got, 1, Time.unscaledTime, true);
            }
            return true;
        }

        /// <summary>
        /// 방장: 참가자가 나무를 한 번 찍거나 쓰러뜨리거나 통나무 토막·바위를 한 번 캔 것(12-15)을 받아들일지.
        /// 방장 섬의 그 채집물에서 한 번 찍어 될 수 있는 상태이고, 찍은 자리(누운 통나무는 줄기 위 가장 가까운 점)에 손이 닿아야 한다.
        /// 재료가 떨어지는 찍기면 그 사람이 곧 바닥에 만들 재료를 기다린다(거절했으면 막는다, AllowSpawn).
        /// </summary>
        public static bool AllowWork(NetworkConnectionToClient conn, ResourceNode node, bool standing, int pieces)
        {
            if (conn == null || conn is LocalConnectionToClient) return true;
            string reason = null;
            int drops = 0;
            if (node == null) reason = RejectReasons.NotFound;
            else if (!node.AcceptsWork(standing, pieces, out drops)) reason = RejectReasons.Depleted;
            else
            {
                var at = PositionOf(conn);
                var target = at != null ? node.ChopTarget(at.Value) : node.transform.position;
                if (!InReach(conn, target, ReachRule.Harvest, "채집")) reason = RejectReasons.TooFar;
            }
            // 거절하면 토막에서 나온 재료도 막아야 하는데, 방장이 이미 다 캔 나무면 AcceptsWork가 개수를 0으로 준다(12-22).
            if (reason == RejectReasons.Depleted) drops = Mathf.Max(drops, node.RejectedDrops(standing, pieces));
            // 바닥 아이템은 1개씩 만들어지므로 떨어질 수만큼 하나씩 기다린다.
            for (int i = 0; node != null && i < drops; i++)
                HostPlayers.GetOrCreate(conn.connectionId)?.ExpectSpawn(node.Type, 1, Time.unscaledTime, reason == null);
            // 야자수가 쓰러지며 떨어뜨리는 코코넛(1~2개).
            if (node != null && node.HasCoconuts && node.Available && !standing)
                for (int i = 0; i < ResourceNode.MostCoconuts; i++)
                    HostPlayers.GetOrCreate(conn.connectionId)?.ExpectSpawn(ResourceType.Coconut, 1, Time.unscaledTime, reason == null);
            // 열린 채 쓰러진 바나나 나무(12-28).
            if (node != null && node.BananasRipe && !standing)
                for (int i = 0; i < ResourceNode.BananasPerTree; i++)
                    HostPlayers.GetOrCreate(conn.connectionId)?.ExpectSpawn(ResourceType.Banana, 1, Time.unscaledTime, reason == null);
            if (reason != null && reason != RejectReasons.TooFar)
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 찍기 거절: {reason} (받은 상태 서 있음 {standing}·남은 {pieces}, 방장 남은 {(node != null ? node.Pieces : -1)})");
            return reason == null;
        }

        /// <summary>방장: 허락한 일로 이 사람이 seconds초 안에 바닥에 만들 재료를 장부에 적는다(덤불 가지 꺾기, 1개씩 떨어져도 된다).</summary>
        public static void ExpectDrops(NetworkConnectionToClient conn, ResourceType type, int amount, float seconds)
        {
            if (conn == null) return;
            // ExpectSpawn이 SpawnSeconds를 더하므로 그만큼 빼고 넘긴다.
            HostPlayers.GetOrCreate(conn.connectionId)?.ExpectSpawn(type, amount, Time.unscaledTime + seconds - HostPlayer.SpawnSeconds, true);
        }

        /// <summary>방장: 참가자가 바닥에 만든 아이템을 모두에게 퍼뜨릴지. 거절한 채집에서 나온 것만 막고, 모르는 길은 기록만 한다.</summary>
        public static bool AllowSpawn(NetworkConnectionToClient conn, ResourceType type, int amount)
        {
            if (conn == null || conn is LocalConnectionToClient) return true;
            var player = HostPlayers.GetOrCreate(conn.connectionId);
            if (player == null) return true;
            switch (player.CheckSpawn(type, amount, Time.unscaledTime))
            {
                case HostPlayer.SpawnVerdict.Blocked:
                    Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 바닥 아이템 막음(거절한 채집): {type} {amount}");
                    return false;
                case HostPlayer.SpawnVerdict.Unknown:
                    Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 방장이 모르는 바닥 아이템: {type} {amount}");
                    return true;
                default:
                    return true;
            }
        }

        // ================= 동물 (B7 공격, C7 쓰러진 몸) =================
        // 동물은 방장 PC에서만 산다. 참가자가 "맞혔다", "이 몸 가져갈게"라고 하면 방장이 거리 등을 본다.
        // 위치는 사냥 기능(IslandField)이 알려 준다(LocalWildlifeSync가 넘김).

        /// <summary>방장: 참가자의 동물 공격을 받아들일지. 방장 자신은 늘 true.</summary>
        /// <param name="animalPosition">방장 섬의 그 동물 자리. 모르는 동물이면 null(거절).</param>
        public static bool AllowAnimalHit(NetworkConnectionToClient conn, long animalId, Vector3? animalPosition, Vector3 blow, Vector3 point)
        {
            if (conn == null || conn is LocalConnectionToClient) return true;
            if (animalPosition == null || !Finite(blow) || !Finite(point)) return false;
            var at = animalPosition.Value;
            var player = HostPlayers.GetOrCreate(conn.connectionId);
            float now = Time.unscaledTime;
            var from = PositionOf(conn);
            float distance = from != null ? Vector3.Distance(from.Value, at) : 0f;
            // 가방을 아직 모르면 무기는 보지 않는다(접속 직후).
            bool bagKnown = player != null && player.BagKnown;
            var verdict = HuntRule.Check(distance, blow.magnitude, Vector3.Distance(point, at),
                player != null ? player.SinceHit(animalId, now) : float.PositiveInfinity,
                !bagKnown || player.Bag.Count(ResourceType.Spear) > 0,
                !bagKnown || player.HasOrJustHad(ResourceType.Bow, now),
                !bagKnown || player.Bag.Count(ResourceType.StoneAxe) > 0 || player.Bag.Count(ResourceType.EmergencyAxe) > 0,
                !bagKnown || player.Bag.Count(ResourceType.StonePickaxe) > 0,
                !bagKnown || player.Bag.Count(ResourceType.Shovel) > 0,
                !bagKnown || player.Bag.Count(ResourceType.StoneKnife) > 0 || player.Bag.Count(ResourceType.SwissKnife) > 0);
            if (!verdict.Ok)
            {
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 동물 공격 거절: {verdict.Reason} (거리 {distance:0.0}m, 힘 {blow.magnitude:0.0})");
                return false;
            }
            player?.NoteHit(animalId, now);
            return true;
        }

        /// <summary>방장: 참가자가 쏜 화살을 다른 사람에게 보여 줄지. 방장 자신은 늘 true.</summary>
        public static bool AllowShot(NetworkConnectionToClient conn, Vector3 tip, Vector3 velocity)
        {
            if (conn == null || conn is LocalConnectionToClient) return true;
            if (!Finite(tip) || !Finite(velocity)) return false;
            var from = PositionOf(conn);
            float distance = from != null ? Vector3.Distance(from.Value, tip) : 0f;
            var player = HostPlayers.GetOrCreate(conn.connectionId);
            bool hasBow = player == null || !player.BagKnown || player.Bag.Count(ResourceType.Bow) > 0;
            var verdict = HuntRule.CheckShot(distance, velocity.magnitude, hasBow);
            if (!verdict.Ok)
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 활 쏘기 거절: {verdict.Reason} (거리 {distance:0.0}m, 속도 {velocity.magnitude:0})");
            return verdict.Ok;
        }

        /// <summary>방장: 참가자가 던진 창을 다른 사람에게 보여 줄지(12-10). 방장 자신은 늘 true.</summary>
        public static bool AllowSpearThrow(NetworkConnectionToClient conn, Vector3 tip, Vector3 velocity)
        {
            if (conn == null || conn is LocalConnectionToClient) return true;
            if (!Finite(tip) || !Finite(velocity)) return false;
            var from = PositionOf(conn);
            float distance = from != null ? Vector3.Distance(from.Value, tip) : 0f;
            var player = HostPlayers.GetOrCreate(conn.connectionId);
            bool hasSpear = player == null || !player.BagKnown || player.Bag.Count(ResourceType.Spear) > 0;
            var verdict = HuntRule.CheckSpearThrow(distance, velocity.magnitude, hasSpear);
            if (!verdict.Ok)
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 창 던지기 거절: {verdict.Reason} (거리 {distance:0.0}m, 속도 {velocity.magnitude:0})");
            return verdict.Ok;
        }

        /// <summary>쓰러진 몸을 가져간 뒤 손질 결과(고기·가죽)를 기다리는 시간(초). 몸을 들고 돌아가 손질할 수 있어 길다.</summary>
        public const float CorpseSeconds = 600f;

        /// <summary>방장: 참가자가 쓰러진 몸을 줍거나 손질하려 할 때 손이 닿는지. 방장 자신은 늘 true.</summary>
        public static bool AllowCorpseTake(NetworkConnectionToClient conn, Vector3? corpsePosition)
        {
            if (conn == null || conn is LocalConnectionToClient) return true;
            if (corpsePosition == null)
            {
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 쓰러진 몸 가져가기 거절: 방장이 모르는 몸");
                return false;
            }
            return InReach(conn, corpsePosition.Value, ReachRule.Corpse, "쓰러진 몸 가져가기");
        }

        // ================= 모닥불 요리 =================

        /// <summary>방장: 참가자가 모닥불 꼬치·그릇에 손이 닿는지. 방장 자신은 늘 true.</summary>
        public static bool AllowCamp(NetworkConnectionToClient conn, Vector3 fire)
        {
            if (conn == null || conn is LocalConnectionToClient) return true;
            return InReach(conn, fire, ReachRule.Camp, "모닥불 요리");
        }

        /// <summary>방장: 이 사람이 냄비 요리를 한 그릇 먹었다. 가방에서 빠지는 것이 없으므로 오를 포만감·수분·체력을 따로 적어 둔다.</summary>
        public static void AteStew(NetworkConnectionToClient conn, float hunger, float thirst, float heal)
        {
            if (conn == null || conn is LocalConnectionToClient) return;
            HostPlayers.GetOrCreate(conn.connectionId)?.Vitals.AddFood(hunger, thirst, heal, Time.unscaledTime);
        }

        // ================= 땅 파기 (12-10) =================

        /// <summary>
        /// 방장: 이 땅 파기를 받아들일지. 방장 섬에서 거기를 팔 수 있어야 하고(물가·깊이·건물, 방장 자신도),
        /// 참가자는 삽을 가졌고 손이 닿아야 한다. 허락한 순서대로 모두가 판다.
        /// </summary>
        public static bool AllowDig(NetworkConnectionToClient conn, Vector3 center)
        {
            bool ok = CheckDig(conn, center);
            // 판 사람 PC가 곧 흙을 바닥에 만든다. 거절했으면 그 흙도 막는다(AllowSpawn).
            if (conn != null && !(conn is LocalConnectionToClient))
                for (int i = 0; i < TerrainDig.SoilPerDig; i++)
                    HostPlayers.GetOrCreate(conn.connectionId)?.ExpectSpawn(ResourceType.Soil, 1, Time.unscaledTime, ok);
            return ok;
        }

        /// <summary>방장: 참가자가 흙을 쌓아도 되는지(방장 섬에서 쌓을 수 있는 자리이고 손이 닿음). 흙이 빠졌는지는 <see cref="AllowSpend"/>로 먼저 본다.</summary>
        public static bool AllowFill(NetworkConnectionToClient conn, Vector3 center)
        {
            if (!Finite(center)) return false;
            if (!TerrainDig.CanFill(center, out var why))
            {
                Debug.Log($"[HostAuthority] 접속 {conn?.connectionId} 흙 쌓기 거절: {why}");
                return false;
            }
            if (conn == null || conn is LocalConnectionToClient) return true;
            var at = PositionOf(conn);
            if (at != null) center.y = at.Value.y;
            return InReach(conn, center, ReachRule.Dig, "흙 쌓기");
        }

        private static bool CheckDig(NetworkConnectionToClient conn, Vector3 center)
        {
            if (!Finite(center)) return false;
            if (!TerrainDig.CanDig(center, out var why))
            {
                Debug.Log($"[HostAuthority] 접속 {conn?.connectionId} 땅 파기 거절: {why}");
                return false;
            }
            if (conn == null || conn is LocalConnectionToClient) return true;
            if (!HasItem(conn, ResourceType.Shovel))
            {
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 땅 파기 거절: 삽이 없음");
                return false;
            }
            // 판 자리는 x, z만 오므로 높이는 그 사람 높이로 맞춰 평면 거리로 본다.
            var at = PositionOf(conn);
            if (at != null) center.y = at.Value.y;
            return InReach(conn, center, ReachRule.Dig, "땅 파기");
        }

        // ================= 놓기·망치질 =================

        /// <summary>방장: 참가자가 건축 현장·시설을 닿는 곳에 놓았는지. 방장 자신은 늘 true.</summary>
        public static bool AllowPlace(NetworkConnectionToClient conn, Vector3 at, string what)
        {
            if (conn == null || conn is LocalConnectionToClient) return true;
            if (!Finite(at)) return false;
            return InReach(conn, at, ReachRule.Place, what);
        }

        /// <summary>방장: 참가자가 건축 현장에 손이 닿는 곳에서 망치질했는지. 방장 자신은 늘 true.</summary>
        public static bool AllowSiteWork(NetworkConnectionToClient conn, ConstructionSite site)
        {
            if (conn == null || conn is LocalConnectionToClient || site == null) return true;
            if (Reach(conn, site.DistanceToWorker, ReachRule.Remove)) return true;
            Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 망치질 거절: {RejectReasons.TooFar} (현장 {site.NetId})");
            return false;
        }

        // ================= 연료통 =================

        /// <summary>방장: 참가자가 연료통(들기), 내려놓을 자리, 기장(붓기)에 손이 닿는지. 방장 자신은 늘 true.</summary>
        public static bool AllowFuelCan(NetworkConnectionToClient conn, Vector3 target, string what)
        {
            if (conn == null || conn is LocalConnectionToClient) return true;
            if (!Finite(target)) return false;
            return InReach(conn, target, ReachRule.FuelCan, what);
        }

        // ================= 물고기 =================

        /// <summary>방장: 참가자가 잡은 물고기를 가방에 넣어도 되는지. 허락하면 물고기 1마리를 장부에 적는다. 방장 자신은 늘 true.</summary>
        /// <param name="fishId">잡은 물고기 번호. 낚싯대가 입질로 잡았으면 0.</param>
        /// <param name="fishPosition">방장 물속의 그 물고기 자리. 모르는 물고기면 null.</param>
        /// <param name="point">잡은 자리(찌, 창으로 겨눈 곳).</param>
        /// <param name="type">장부에 적을 물고기 종류. 방장 물속의 그 물고기를 따른다.</param>
        public static bool AllowFishCatch(NetworkConnectionToClient conn, long fishId, Vector3? fishPosition, Vector3 point, bool rod, ResourceType type)
        {
            if (conn == null || conn is LocalConnectionToClient) return true;
            if (!Finite(point)) return false;
            var from = PositionOf(conn);
            float distance = from != null ? Vector3.Distance(from.Value, point) : 0f;
            float gap = fishPosition != null ? Vector3.Distance(fishPosition.Value, point) : 0f;
            var player = HostPlayers.GetOrCreate(conn.connectionId);
            float now = Time.unscaledTime;
            var verdict = HuntRule.CheckFish(rod, fishPosition != null, distance, gap,
                HasItem(conn, rod ? ResourceType.FishingRod : ResourceType.Spear),
                player != null ? player.SinceRodCatch(now) : float.PositiveInfinity);
            if (!verdict.Ok)
            {
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 물고기 잡기 거절: {verdict.Reason} ({(rod ? "낚싯대" : "창")}, 번호 {fishId}, 거리 {distance:0.0}m)");
                return false;
            }
            if (rod) player?.NoteRodCatch(now);
            Granted(conn, type, 1);
            return true;
        }

        /// <summary>
        /// 방장: 참가자가 모닥불에 올리려는 재료가 방금 그 사람 가방에서 빠졌는지. 방장 자신이거나 가방을 아직 모르면 true.
        /// 참가자는 부탁 바로 전에 가방을 보고한다(HostAuthorityClient.FlushReport).
        /// </summary>
        public static bool AllowSpend(NetworkConnectionToClient conn, ResourceType type, int amount, string what)
        {
            if (conn == null || conn is LocalConnectionToClient) return true;
            if (!HostPlayers.TryGet(conn.connectionId, out var player) || !player.BagKnown) return true;
            if (player.UseSpent(type, amount, Time.unscaledTime)) return true;
            Debug.Log($"[HostAuthority] 접속 {conn.connectionId} {what} 거절: 가방에서 {type} {amount}개가 빠지지 않았다");
            return false;
        }

        // ================= 열매 =================

        /// <summary>방장: 참가자가 덤불 열매를 따도 되는지(손 닿는 거리). 허락하면 나올 수 있는 열매를 장부에 적는다. 방장 자신은 늘 true.</summary>
        /// <param name="bushCenter">방장 섬의 그 덤불 가운데. 모르는 덤불이면 null(거절).</param>
        public static bool AllowBerry(NetworkConnectionToClient conn, Vector3? bushCenter, float bushRadius, int maxBerries)
        {
            if (conn == null || conn is LocalConnectionToClient) return true;
            if (bushCenter == null) return false;
            // 덤불은 크기가 제각각이라 가장자리까지 잰다.
            var from = PositionOf(conn);
            float distance = from != null ? Mathf.Max(0f, Vector3.Distance(from.Value, bushCenter.Value) - bushRadius) : 0f;
            var verdict = ReachRule.Check(distance, ReachRule.Berry);
            if (!verdict.Ok)
            {
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 열매 따기 거절: {verdict.Reason} ({distance:0.0}m)");
                return false;
            }
            // 열매인지 독열매인지는 따는 사람 PC가 정하므로 둘 다 적어 둔다. 바닥에 떨어지고(12-22), 덤불로 다가간 뒤라 조금 길게.
            // 가방에 들어오는 것은 줍기를 허락할 때 따로 적는다.
            ExpectDrops(conn, ResourceType.Berry, maxBerries, BerrySeconds);
            ExpectDrops(conn, ResourceType.PoisonBerry, maxBerries, BerrySeconds);
            return true;
        }

        private const float BerrySeconds = 20f;

        /// <summary>기다리는 시간을 따로 주는 장부 기록.</summary>
        public static void Granted(NetworkConnectionToClient conn, ResourceType type, int amount, float seconds)
        {
            if (conn == null || amount <= 0) return;
            HostPlayers.GetOrCreate(conn.connectionId)?.Grant(type, amount, Time.unscaledTime, seconds);
        }

        private static bool Finite(Vector3 v) =>
            !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));
    }
}
