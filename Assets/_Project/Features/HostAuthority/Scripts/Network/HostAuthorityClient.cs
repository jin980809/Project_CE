using System;
using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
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
        private static bool _dirty;
        private static float _reportAt;
        private static bool _registered;

        public static PlayerInventory Bag { get; private set; }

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
        }

        public static void Detach()
        {
            // 씬이 바뀌어 가방이 이미 지워졌어도 구독 해제는 C# 객체라 안전하다.
            if (!ReferenceEquals(Bag, null)) Bag.Changed -= MarkDirty;
            Bag = null;
            _dirty = false;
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
            int id = ++_nextRequest;
            Pending[id] = new PendingDrop { Blocker = blocker, BlockSeconds = blockSeconds, OnDropped = onDropped, Position = position };
            NetworkClient.Send(new Msg.DropRequest { RequestId = id, Slot = slot, Amount = amount, Position = position, Velocity = velocity });
            return true;
        }

        internal static void EnsureRegistered()
        {
            if (_registered) return;
            NetworkClient.ReplaceHandler<Msg.DropResult>(OnDropResult);
            _registered = true;
        }

        /// <summary>접속이 끝나면 부른다. Mirror가 처리기를 지우므로 다음 접속 때 다시 등록한다. 요청 번호도 새 방 기준으로 0부터.</summary>
        internal static void OnStopped()
        {
            _registered = false;
            _nextRequest = 0;
            _applied = 0;
            Pending.Clear();
            Blocks.Clear();
            Detach();
        }

        internal static void Tick()
        {
            // 섬 씬이 내려가 가방이 지워졌다.
            if (!ReferenceEquals(Bag, null) && Bag == null) Detach();
            ApplyBlocks();

            if (!_dirty || Bag == null || !NetworkClient.isConnected || Time.unscaledTime < _reportAt) return;
            _dirty = false;
            _reportAt = Time.unscaledTime + ReportInterval;
            var types = new int[Bag.SlotCount];
            var counts = new int[Bag.SlotCount];
            for (int i = 0; i < types.Length; i++)
            {
                var slot = Bag.GetSlot(i);
                if (slot.Empty) continue;
                types[i] = (int)slot.Type;
                counts[i] = slot.Count;
            }
            NetworkClient.Send(new Msg.BagReport { AppliedRequest = _applied, Types = types, Counts = counts });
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
                // 결과를 기다리는 사이 칸을 옮겼을 수 있다. 같은 칸에 같은 종류가 충분하면 그 칸에서, 아니면 종류로 뺀다.
                if (!slot.Empty && slot.Type == type && slot.Count >= msg.Amount) Bag.TakeFrom(msg.Slot, msg.Amount);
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
