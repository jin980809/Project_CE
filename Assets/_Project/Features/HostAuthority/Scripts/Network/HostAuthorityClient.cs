using System;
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
    /// 참가자 PC(방장 자신 포함): 방장에게 요청을 보내고 결과를 내 가방에 적용한다.
    ///
    /// - 내 가방은 접속 중 섬이 열리면 <see cref="HostAuthorityNetwork"/>가 찾아 붙인다(<see cref="Attach"/>).
    /// - 바닥에 버리기(ResourceGatherer.DropSlot)는 접속 중이면 직접 버리지 않고 <see cref="RequestDrop"/>로 허락을 받는다.
    /// - 건축물·시설 회수(ConstructionController)는 참가자면 <see cref="RequestRemove"/>로 방장이 지우고 재료를 정한다.
    /// - 제작(Crafter.TryStart)은 <see cref="RequestCraft"/>로 방장 사본에 재료가 있는지 먼저 확인받는다.
    /// </summary>
    public static class HostAuthorityClient
    {
        /// <summary>가방 보고 최소 간격(초). 한 번에 여러 칸이 바뀌어도 한 번만 보낸다.</summary>
        private const float ReportInterval = .25f;

        /// <summary>내가 버린 것의 사본이 방장에게서 도착하기를 기다리는 최대 시간(초).</summary>
        private const float BlockWaitSeconds = 3f;

        /// <summary>도착한 사본을 내 버리기로 볼 거리(m). 방장이 요청한 위치 그대로 만들므로 작게 둔다.</summary>
        private const float BlockMatchDistance = 2.5f;

        private sealed class PendingDrop
        {
            public object Blocker;
            public float BlockSeconds;
            public Action<ResourceType, int> OnDropped;
            public Vector3 Position;
        }

        // 허락을 받은 뒤 도착할 사본을 기다리는 중: 이 사본은 잠시 내가 다시 줍지 못하게 막는다(직접 버릴 때와 같게).
        private sealed class PendingBlock
        {
            public ResourceType Type;
            public int Amount;
            public Vector3 Position;
            public object Blocker;
            public float BlockSeconds;
            public float Until;
        }

        private static readonly Dictionary<int, PendingDrop> Pending = new Dictionary<int, PendingDrop>();
        private static readonly List<PendingBlock> Blocks = new List<PendingBlock>();

        private static int _nextRequest;
        private static int _applied;
        // 적용한 저장본 되돌리기 번호. 보고마다 실어 보낸다.
        private static int _restored;
        private static bool _dirty;
        private static float _reportAt;
        private static bool _registered;

        public static PlayerInventory Bag { get; private set; }

        // 생존 수치·장비 보고(B2). 내 생존자의 수치는 사냥 기능(IslandField)이, 장비는 가방과 같은 오브젝트의 PlayerEquipment가 들고 있다.
        private const float VitalsInterval = 1f;
        private static IslandField _island;
        private static PlayerEquipment _equipment;
        private static float _vitalsAt;
        private static bool _wornDirty;

        /// <summary>방장이 거절했다. (요청 번호, 이유 코드) 화면 안내에 쓴다.</summary>
        public static event Action<int, string> Rejected;

        /// <summary>내 가방을 붙인다. 바뀔 때마다 방장에게 보고한다(전환 기간).</summary>
        public static void Attach(PlayerInventory bag)
        {
            Detach();
            Bag = bag;
            if (bag == null) return;
            bag.Changed += MarkDirty;
            _dirty = true;
            _equipment = bag.GetComponent<PlayerEquipment>();
            if (_equipment != null) _equipment.Changed += MarkWornDirty;
            _island = UnityEngine.Object.FindFirstObjectByType<IslandField>();
            _vitalsAt = 0f;
        }

        public static void Detach()
        {
            // 씬이 바뀌어 가방이 이미 지워졌어도 구독 해제는 C# 객체라 안전하다.
            if (!ReferenceEquals(Bag, null)) Bag.Changed -= MarkDirty;
            if (!ReferenceEquals(_equipment, null)) _equipment.Changed -= MarkWornDirty;
            Bag = null;
            _equipment = null;
            _crafter = null;
            _recipesSent = 0;
            _island = null;
            _dirty = false;
            _wornDirty = false;
        }

        /// <summary>
        /// 버리기 요청. 접속 중이 아니거나 내 가방이 붙지 않았으면 false(그러면 원래대로 직접 버리면 됨).
        /// 결과가 오기 전까지 내 가방은 바꾸지 않는다. 허락이면 결과를 받을 때 빼고 onDropped를 부른다.
        /// </summary>
        /// <param name="blocker">버린 사람(ResourceGatherer). 도착한 사본을 blockSeconds 동안 이 사람이 줍지 못하게 한다.</param>
        public static bool RequestDrop(int slot, int amount, Vector3 position, Vector3 velocity,
            object blocker = null, float blockSeconds = 0f, Action<ResourceType, int> onDropped = null)
        {
            if (!NetworkClient.isConnected || Bag == null) return false;
            EnsureRegistered();
            // 방금 닳은 만큼을 방장이 모른 채 만들면 바닥에 떨어진 도구가 조금 되살아난다. 부탁 바로 앞에 보고한다.
            FlushReport();
            int id = ++_nextRequest;
            Pending[id] = new PendingDrop { Blocker = blocker, BlockSeconds = blockSeconds, OnDropped = onDropped, Position = position };
            NetworkClient.Send(new Msg.DropRequest { RequestId = id, Slot = slot, Amount = amount, Position = position, Velocity = velocity });
            return true;
        }

        // ---- 회수 (C3·C4) ----

        private sealed class PendingRemove
        {
            public Action<IReadOnlyList<ResourceCost>> OnRemoved;
            public Action<string> OnDenied;
        }

        private static readonly Dictionary<long, PendingRemove> Removes = new Dictionary<long, PendingRemove>();

        /// <summary>
        /// 회수 요청. 참가자(방장 아님)가 접속 중이고 대상에 번호가 있으면 true: 그러면 직접 지우지 말고 결과를 기다린다.
        /// 허락이면 방장이 지운 소식이 따로 오고, onRemoved에 돌려받을 재료를 준다(가방에 넣는 것은 부른 쪽).
        /// 방장 자신, 혼자 플레이, 아직 번호가 없는 것, 사다리(T08)는 false(원래대로 직접 회수).
        /// </summary>
        public static bool RequestRemove(MonoBehaviour target, Action<IReadOnlyList<ResourceCost>> onRemoved, Action<string> onDenied)
        {
            if (!NetworkClient.isConnected || NetworkServer.active || target == null) return false;
            Msg.RemoveKind kind;
            long id;
            switch (target)
            {
                case ConstructionSite site: kind = Msg.RemoveKind.Site; id = site.NetId; break;
                case Workbench bench: kind = Msg.RemoveKind.Workbench; id = bench.NetId; break;
                case StorageChest chest: kind = Msg.RemoveKind.Chest; id = chest.NetId; break;
                case PlacedBoard board: kind = Msg.RemoveKind.Board; id = board.NetId; break;
                case PlacedLookout lookout: kind = Msg.RemoveKind.Lookout; id = lookout.Ladder.NetId; break;
                case FieldRaft raft: kind = Msg.RemoveKind.Raft; id = raft.NetId; break;
                default: return false;
            }
            if (id == 0) return false;
            EnsureRegistered();
            // 결과를 기다리는 동안 다시 눌러도 한 번만 묻는다.
            if (Removes.ContainsKey(id)) return true;
            Removes[id] = new PendingRemove { OnRemoved = onRemoved, OnDenied = onDenied };
            NetworkClient.Send(new Msg.RemoveRequest { TargetId = id, Kind = (int)kind });
            return true;
        }

        private static void OnRemoveResult(Msg.RemoveResult msg)
        {
            Removes.TryGetValue(msg.TargetId, out var pending);
            Removes.Remove(msg.TargetId);
            if (!msg.Accepted)
            {
                Debug.Log($"[HostAuthority] 회수 거절: {msg.Reason} ({msg.TargetId})");
                pending?.OnDenied?.Invoke(msg.Reason);
                return;
            }
            var refund = new List<ResourceCost>();
            int n = Math.Min(msg.Types?.Length ?? 0, msg.Counts?.Length ?? 0);
            for (int i = 0; i < n; i++)
                if (msg.Counts[i] > 0 && Enum.IsDefined(typeof(ResourceType), msg.Types[i]))
                    refund.Add(new ResourceCost((ResourceType)msg.Types[i], msg.Counts[i]));
            pending?.OnRemoved?.Invoke(refund);
        }

        // ---- 제작 (C8) ----

        private sealed class PendingCraft
        {
            public Action OnAccepted;
            public Action<string> OnDenied;
        }

        private static readonly Dictionary<int, PendingCraft> Crafts = new Dictionary<int, PendingCraft>();

        /// <summary>제작 허락을 기다리는 중. 그동안 다른 제작을 시작하지 않는다.</summary>
        public static bool CraftPending => Crafts.Count > 0;

        /// <summary>
        /// 제작 요청. 참가자(방장 아님)가 접속 중이고 가방이 붙었으면 true: 그러면 재료를 빼지 말고 결과를 기다린다.
        /// 허락이면 onAccepted에서 원래대로 재료를 빼고 만들기 시작한다(방장 사본에서는 이미 뺌).
        /// </summary>
        public static bool RequestCraft(string recipeId, int count, Action onAccepted, Action<string> onDenied)
        {
            if (!NetworkClient.isConnected || NetworkServer.active || Bag == null || string.IsNullOrEmpty(recipeId)) return false;
            EnsureRegistered();
            if (CraftPending) return true;
            // 조립 창은 넣어 둔 재료를 가방에서 빼 두었다가 "만들기"를 누른 순간 되돌리고 바로 이 요청을 부른다.
            // 되돌린 가방 보고가 간격(ReportInterval)을 기다리면 요청보다 늦게 도착해 방장이 재료 없는 사본으로 거절한다(12-11 빌드).
            // 그래서 요청 바로 앞에 보고를 보낸다(같은 순서로 도착).
            FlushReport();
            int id = ++_nextRequest;
            Crafts[id] = new PendingCraft { OnAccepted = onAccepted, OnDenied = onDenied };
            NetworkClient.Send(new Msg.CraftRequest { RequestId = id, RecipeId = recipeId, Count = count });
            return true;
        }

        private static void OnCraftResult(Msg.CraftResult msg)
        {
            _applied = Math.Max(_applied, msg.RequestId);
            Crafts.TryGetValue(msg.RequestId, out var pending);
            Crafts.Remove(msg.RequestId);
            // 허락이면 재료를 뺀 뒤, 거절이면 방장 사본과 어긋났을 수 있으니 다시 보고한다.
            _dirty = Bag != null;
            if (!msg.Accepted)
            {
                Debug.Log($"[HostAuthority] 제작 거절: {msg.Reason}");
                Rejected?.Invoke(msg.RequestId, msg.Reason);
                pending?.OnDenied?.Invoke(msg.Reason);
                return;
            }
            pending?.OnAccepted?.Invoke();
        }

        internal static void EnsureRegistered()
        {
            if (_registered) return;
            NetworkClient.ReplaceHandler<Msg.DropResult>(OnDropResult);
            NetworkClient.ReplaceHandler<Msg.RemoveResult>(OnRemoveResult);
            NetworkClient.ReplaceHandler<Msg.CraftResult>(OnCraftResult);
            NetworkClient.ReplaceHandler<Msg.PlayerRestore>(OnPlayerRestore);
            _registered = true;
        }

        /// <summary>접속이 끝나면 부른다. Mirror가 처리기를 지우므로 다음 접속 때 다시 등록한다. 요청 번호도 새 방 기준으로 0부터.</summary>
        internal static void OnStopped()
        {
            _registered = false;
            _nextRequest = 0;
            _applied = 0;
            _restored = 0;
            _mapSent = -1;
            _mapAt = 0f;
            _recipesSent = 0;
            Pending.Clear();
            Blocks.Clear();
            Removes.Clear();
            Crafts.Clear();
            Detach();
        }

        internal static void Tick()
        {
            // 섬 씬이 내려가 가방이 지워졌다.
            if (!ReferenceEquals(Bag, null) && Bag == null) Detach();
            ApplyBlocks();
            if (Bag == null || !NetworkClient.isConnected) return;

            // 장비가 바뀌면 바로 보낸다: 벗은 옷이 가방에 들어온 보고보다 먼저 도착해야 방장이 그 증가를 설명할 수 있다.
            if (_wornDirty || Time.unscaledTime >= _vitalsAt) SendVitals();
            if (MapReveal.Ready && MapReveal.Version != _mapSent && Time.unscaledTime >= _mapAt) SendMap();
            if (_crafter == null) _crafter = Bag.GetComponent<Crafter>();
            if (_crafter != null && _crafter.KnownVersion != _recipesSent) SendRecipes();
            if (!_dirty || Time.unscaledTime < _reportAt) return;
            SendReport();
        }

        // 만들어 본 제작법은 새로 만들어 본 때만 바뀌므로 바뀌면 바로 보낸다.
        private static Crafter _crafter;
        private static int _recipesSent;

        private static void SendRecipes()
        {
            _recipesSent = _crafter.KnownVersion;
            NetworkClient.Send(new Msg.RecipesReport { Restored = _restored, Ids = _crafter.CaptureKnown() });
        }

        // 밝힌 지도는 걸을 때마다 바뀌므로 바뀐 것만 이 간격(초)으로 보낸다. 나갈 때 그 사이 밝힌 곳은 잃을 수 있다.
        private const float MapInterval = 5f;
        private static int _mapSent = -1;
        private static float _mapAt;

        private static void SendMap()
        {
            _mapSent = MapReveal.Version;
            _mapAt = Time.unscaledTime + MapInterval;
            var map = MapReveal.ToBytes();
            if (map != null) NetworkClient.Send(new Msg.MapReport { Restored = _restored, Map = map });
        }

        private static void MarkWornDirty() => _wornDirty = true;

        private static void SendVitals()
        {
            _wornDirty = false;
            _vitalsAt = Time.unscaledTime + VitalsInterval;
            if (_island == null) _island = UnityEngine.Object.FindFirstObjectByType<IslandField>();
            if (_island == null) return;
            NetworkClient.Send(new Msg.VitalsReport
            {
                Restored = _restored,
                Vitals = _island.CaptureVitals(),
                Worn = _equipment != null ? _equipment.CaptureWorn() : null,
                WornDurability = _equipment != null ? _equipment.CaptureDurability() : null,
            });
        }

        // 방장이 섬 저장본의 내 가방·장비·수치를 보냈다(섬에 들어왔거나 아침으로 되감음). 그대로 맞추고 바로 다시 보고한다.
        private static void OnPlayerRestore(Msg.PlayerRestore msg)
        {
            if (msg.Seq <= _restored) return;
            _restored = msg.Seq;
            if (Bag != null && msg.Types != null && msg.Counts != null)
            {
                Bag.Clear();
                int n = Math.Min(Bag.SlotCount, Math.Min(msg.Types.Length, msg.Counts.Length));
                for (int i = 0; i < n; i++)
                {
                    if (msg.Counts[i] <= 0 || !Enum.IsDefined(typeof(ResourceType), msg.Types[i])) continue;
                    Bag.PutInto(i, (ResourceType)msg.Types[i], msg.Counts[i],
                        msg.Durabilities != null && i < msg.Durabilities.Length ? msg.Durabilities[i] : 0);
                }
            }
            if (_equipment != null) _equipment.RestoreWorn(msg.Worn, msg.WornDurability);
            if (msg.HasVitals)
            {
                if (_island == null) _island = UnityEngine.Object.FindFirstObjectByType<IslandField>();
                if (_island == null || !_island.RestoreVitals(msg.Vitals))
                    Debug.LogWarning("[HostAuthority] 저장된 생존 수치를 맞추지 못했어요(섬이 아직 없거나 값이 이상함).");
            }
            // 밝힌 지도: 섬이 아직 안 열렸으면 MapReveal이 기억해 뒀다가 섬이 열릴 때 적용한다.
            if (msg.Map != null) MapReveal.Load(msg.Map, false);
            if (msg.Recipes != null && Bag != null && Bag.TryGetComponent<Crafter>(out var crafter)) crafter.RestoreKnown(msg.Recipes);
            _mapSent = -1;
            _mapAt = 0f;
            Debug.Log($"[HostAuthority] 섬 저장본의 내 가방·수치를 받았어요 (되돌리기 {msg.Seq})");
            _dirty = Bag != null;
            if (Bag != null && NetworkClient.isConnected)
            {
                SendReport();
                SendVitals();
            }
        }

        /// <summary>
        /// 가방이 바뀌었으면 간격을 기다리지 않고 지금 보고한다. 가방에서 재료를 빼고 바로 방장에게 부탁하는 기능(모닥불 등)이
        /// 부탁보다 먼저 부른다: 같은 순서로 도착하므로 방장은 "방금 빠진 재료"를 보고 판정할 수 있다.
        /// </summary>
        public static void FlushReport()
        {
            if (!_dirty || Bag == null || !NetworkClient.isConnected) return;
            SendReport();
        }

        private static void SendReport()
        {
            _dirty = false;
            _reportAt = Time.unscaledTime + ReportInterval;
            var types = new int[Bag.SlotCount];
            var counts = new int[Bag.SlotCount];
            var durabilities = new int[Bag.SlotCount];
            for (int i = 0; i < types.Length; i++)
            {
                var slot = Bag.GetSlot(i);
                if (slot.Empty) continue;
                types[i] = (int)slot.Type;
                counts[i] = slot.Count;
                durabilities[i] = slot.Durability;
            }
            NetworkClient.Send(new Msg.BagReport { AppliedRequest = _applied, Restored = _restored, Types = types, Counts = counts, Durabilities = durabilities });
        }

        private static void MarkDirty() => _dirty = true;

        private static void OnDropResult(Msg.DropResult msg)
        {
            _applied = Math.Max(_applied, msg.RequestId);
            Pending.TryGetValue(msg.RequestId, out var pending);
            Pending.Remove(msg.RequestId);
            if (!msg.Accepted)
            {
                Debug.Log($"[HostAuthority] 버리기 거절: {msg.Reason} (칸 {msg.Slot})");
                Rejected?.Invoke(msg.RequestId, msg.Reason);
                // 방장 사본과 내 가방이 어긋났을 수 있으니 다시 보고한다.
                _dirty = Bag != null;
                return;
            }
            if (msg.Amount <= 0) return;
            var type = (ResourceType)msg.Type;
            if (Bag != null)
            {
                var slot = Bag.GetSlot(msg.Slot);
                // 결과를 기다리는 사이 칸을 옮겼을 수 있다. 도구는 버린 그 도구(남은 내구도가 같은 것)를, 재료는 같은 칸에 충분하면 그 칸에서, 아니면 종류로 뺀다.
                if (ItemDurability.Has(type)) Bag.TakeMatching(type, msg.Durability, msg.Slot, out _);
                else if (!slot.Empty && slot.Type == type && slot.Count >= msg.Amount) Bag.TakeFrom(msg.Slot, msg.Amount);
                else Bag.TrySpend(new[] { new ResourceCost(type, msg.Amount) }, null);
            }
            _dirty = true; // 적용한 요청 번호를 실어 다시 보고한다.
            if (pending == null) return;
            pending.OnDropped?.Invoke(type, msg.Amount);
            if (pending.Blocker != null && pending.BlockSeconds > 0f)
                Blocks.Add(new PendingBlock
                {
                    Type = type, Amount = msg.Amount, Position = pending.Position, Blocker = pending.Blocker,
                    BlockSeconds = pending.BlockSeconds, Until = Time.time + BlockWaitSeconds,
                });
        }

        // 결과와 사본(팀장님 동기화의 ItemSpawned)은 따로 와서 순서가 정해져 있지 않다. 사본이 보이면 그때 막는다.
        private static void ApplyBlocks()
        {
            for (int b = Blocks.Count - 1; b >= 0; b--)
            {
                var block = Blocks[b];
                if (Time.time > block.Until)
                {
                    Blocks.RemoveAt(b);
                    continue;
                }
                var items = GroundItem.All;
                float maxSq = BlockMatchDistance * BlockMatchDistance;
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    var item = items[i];
                    if (item == null || item.NetId == 0 || item.Ready || item.Type != block.Type || item.Amount != block.Amount) continue;
                    if ((item.transform.position - block.Position).sqrMagnitude > maxSq) continue;
                    item.BlockFor(block.Blocker, block.BlockSeconds);
                    Blocks.RemoveAt(b);
                    break;
                }
            }
        }
    }
}
