using System;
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
    /// 아직 아무도 부르지 않는다. 연결할 때(박진호 님 확인 후):
    /// - 섬이 열리면 내 가방으로 <see cref="Attach"/>
    /// - 바닥에 버리기(ResourceGatherer.DropSlot)에서 접속 중이면 직접 버리는 대신 <see cref="RequestDrop"/>
    /// </summary>
    public static class HostAuthorityClient
    {
        /// <summary>가방 보고 최소 간격(초). 한 번에 여러 칸이 바뀌어도 한 번만 보낸다.</summary>
        private const float ReportInterval = .25f;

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
            if (Bag != null) Bag.Changed -= MarkDirty;
            Bag = null;
            _dirty = false;
        }

        /// <summary>
        /// 버리기 요청. 접속 중이 아니면 false(혼자 플레이: 원래대로 직접 버리면 됨).
        /// 결과가 오기 전까지 내 가방은 바꾸지 않는다. 허락이면 결과를 받을 때 뺀다.
        /// </summary>
        public static bool RequestDrop(int slot, int amount, Vector3 position, Vector3 velocity)
        {
            if (!NetworkClient.isConnected) return false;
            EnsureRegistered();
            NetworkClient.Send(new Msg.DropRequest { RequestId = ++_nextRequest, Slot = slot, Amount = amount, Position = position, Velocity = velocity });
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
            _dirty = Bag != null;
        }

        internal static void Tick()
        {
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
            if (!msg.Accepted)
            {
                Rejected?.Invoke(msg.RequestId, msg.Reason);
                // 방장 사본과 내 가방이 어긋났을 수 있으니 다시 보고한다.
                _dirty = Bag != null;
                return;
            }
            if (Bag == null || msg.Amount <= 0) return;
            var type = (ResourceType)msg.Type;
            var slot = Bag.GetSlot(msg.Slot);
            // 결과를 기다리는 사이 칸을 옮겼을 수 있다. 같은 칸에 같은 종류가 충분하면 그 칸에서, 아니면 종류로 뺀다.
            if (!slot.Empty && slot.Type == type && slot.Count >= msg.Amount) Bag.TakeFrom(msg.Slot, msg.Amount);
            else Bag.TrySpend(new[] { new ResourceCost(type, msg.Amount) }, null);
            _dirty = true; // 적용한 요청 번호를 실어 다시 보고한다.
        }
    }
}
