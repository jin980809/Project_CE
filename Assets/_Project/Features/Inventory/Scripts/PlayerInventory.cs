using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
#if UNITY_EDITOR
using UnityEngine.InputSystem;
#endif

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 플레이어 가방(기획서 5-10). 칸마다 재료 한 종류를 한 칸에 쌓이는 개수까지 담습니다.
    /// 칸 수·쌓이는 개수는 기획서 수치표(InventoryConfig)가 나오기 전 임시 값입니다. 무게 한도는 없습니다(MVP 0 = 제한 없음).
    /// 저장하지 않고 플레이할 때마다 빈 가방에서 시작합니다.
    /// </summary>
    public class PlayerInventory : MonoBehaviour, IResourceStore, IDeathDrop
    {
        public struct Slot
        {
            public ResourceType Type;
            public int Count;
            public bool Empty => Count <= 0;
        }

        private static readonly ResourceType[] AllTypes = (ResourceType[])Enum.GetValues(typeof(ResourceType));
        [SerializeField, Min(1)] private int _slotCount = 20;
        [SerializeField, Min(1)] private int _stackSize = 20;
        [SerializeField, Min(1)] private int _cheatAmount = 20;
        private Slot[] _slots;

        public static IReadOnlyList<ResourceType> Types => AllTypes;
        public event Action Changed;
        public int SlotCount => Slots.Length;
        // 한 칸에 쌓이는 개수. 도구·장비는 한 칸에 하나.
        public int StackFor(ResourceType type) => ResourceTypeNames.StackLimit(type, _stackSize);

        private Slot[] Slots => _slots ??= new Slot[_slotCount];

        public Slot GetSlot(int index) => Slots[index];

        public int UsedSlots
        {
            get
            {
                int used = 0;
                foreach (var slot in Slots) if (!slot.Empty) used++;
                return used;
            }
        }

        public int Get(ResourceType type)
        {
            int total = 0;
            foreach (var slot in Slots) if (!slot.Empty && slot.Type == type) total += slot.Count;
            return total;
        }

        public int SpaceFor(ResourceType type)
        {
            int space = 0;
            foreach (var slot in Slots)
                space += slot.Empty ? StackFor(type) : slot.Type == type ? StackFor(type) - slot.Count : 0;
            return space;
        }

        public int Add(ResourceType type, int amount)
        {
            if (amount <= 0) return 0;
            int left = amount;
            var slots = Slots;
            // 같은 재료가 쌓인 칸을 먼저 채우고, 남으면 빈 칸을 앞에서부터 씁니다.
            for (int i = 0; i < slots.Length && left > 0; i++)
            {
                if (slots[i].Empty || slots[i].Type != type) continue;
                int put = Mathf.Min(left, StackFor(type) - slots[i].Count);
                slots[i].Count += put;
                left -= put;
            }
            for (int i = 0; i < slots.Length && left > 0; i++)
            {
                if (!slots[i].Empty) continue;
                int put = Mathf.Min(left, StackFor(type));
                slots[i] = new Slot { Type = type, Count = put };
                left -= put;
            }
            int added = amount - left;
            if (added > 0) Changed?.Invoke();
            return added;
        }

        public bool TrySpend(IReadOnlyList<ResourceCost> costs, List<ResourceCost> missing)
        {
            missing?.Clear();
            bool enough = true;
            if (costs != null)
            {
                foreach (var cost in costs)
                {
                    int lack = cost.Amount - Get(cost.Type);
                    if (lack <= 0) continue;
                    enough = false;
                    missing?.Add(new ResourceCost(cost.Type, lack));
                }
            }
            if (!enough) return false;
            if (costs != null)
                foreach (var cost in costs) Remove(cost.Type, cost.Amount);
            Changed?.Invoke();
            return true;
        }

        /// <summary>한 칸을 통째로 비우고 그 내용을 돌려줍니다(바닥에 버리기).</summary>
        public Slot TakeSlot(int index)
        {
            var slots = Slots;
            var taken = slots[index];
            if (taken.Empty) return taken;
            slots[index] = default;
            Changed?.Invoke();
            return taken;
        }

        public void Clear()
        {
            Array.Clear(Slots, 0, Slots.Length);
            Changed?.Invoke();
        }

        // 죽은 자리에 칸마다 한 묶음씩 둘레로 쏟는다. 자동 줍기(2m)로 다시 주울 수 있다.
        public int DropAll(Vector3 at, float seconds)
        {
            var slots = Slots;
            int dropped = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].Empty) continue;
                float angle = dropped * 2.4f;
                var outward = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                GroundItem.Spawn(slots[i].Type, slots[i].Count, at + Vector3.up * .6f, outward * UnityEngine.Random.Range(1f, 2.2f) + Vector3.up * 3f,
                    lifeSeconds: seconds);
                dropped++;
            }
            Array.Clear(slots, 0, slots.Length);
            Changed?.Invoke();
            return dropped;
        }

        // 뒤쪽 칸부터 빼서, 앞쪽에 모아 둔 칸이 오래 남게 합니다.
        private void Remove(ResourceType type, int amount)
        {
            var slots = Slots;
            for (int i = slots.Length - 1; i >= 0 && amount > 0; i--)
            {
                if (slots[i].Empty || slots[i].Type != type) continue;
                int take = Mathf.Min(amount, slots[i].Count);
                slots[i].Count -= take;
                amount -= take;
                if (slots[i].Count <= 0) slots[i] = default;
            }
        }

#if UNITY_EDITOR
        // 테스트용 치트: 에디터에서만 F9로 모든 재료를 얻습니다(가방에 들어가는 만큼). 빌드에는 들어가지 않습니다.
        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.f9Key.wasPressedThisFrame) return;
            foreach (var type in AllTypes) Add(type, _cheatAmount);
        }
#endif
    }
}
