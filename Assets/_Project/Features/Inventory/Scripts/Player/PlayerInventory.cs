using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 플레이어 가방(기획서 5-10). 칸마다 재료 한 종류를 한 칸에 쌓이는 개수까지 담습니다.
    /// 앞의 QuickCount(10)칸은 퀵슬롯(화면 아래, 숫자키 1~0), 그 뒤 _slotCount칸이 가방입니다(12-21: 10 + 20 = 30칸. 예전 5칸 저장본은 가방 앞 5칸이 퀵슬롯 6~10번으로 보인다).
    /// 새로 들어오는 아이템은 같은 아이템이 쌓인 칸 → 퀵슬롯 빈 칸(1번부터) → 가방 빈 칸 순서로 들어갑니다.
    /// 칸 수·쌓이는 개수는 기획서 수치표(InventoryConfig)가 나오기 전 임시 값입니다. 무게 한도는 없습니다(MVP 0 = 제한 없음).
    /// 저장하지 않고 플레이할 때마다 빈 가방에서 시작합니다.
    /// </summary>
    public class PlayerInventory : MonoBehaviour, IResourceStore, IDeathDrop
    {
        public struct Slot
        {
            public ResourceType Type;
            public int Count;
            /// <summary>남은 내구도. 닳지 않는 아이템은 0(Core ItemDurability).</summary>
            public int Durability;
            public bool Empty => Count <= 0;
        }

        private static readonly ResourceType[] AllTypes = (ResourceType[])Enum.GetValues(typeof(ResourceType));
        /// <summary>앞쪽 퀵슬롯 칸 수. 칸 번호 0~9가 퀵슬롯 1~0번입니다(인게임 시안 13, 12-21).</summary>
        public const int QuickCount = 10;
        // 가방 칸 수(퀵슬롯 제외).
        [SerializeField, Min(1)] private int _slotCount = 20;
        [SerializeField, Min(1)] private int _stackSize = 30;
        private Slot[] _slots;

        public static IReadOnlyList<ResourceType> Types => AllTypes;
        public event Action Changed;
        /// <summary>퀵슬롯과 가방을 합친 칸 수. 가방 칸은 QuickCount부터입니다.</summary>
        public int SlotCount => Slots.Length;
        public int BagSlotCount => Slots.Length - QuickCount;
        public static bool IsQuickSlot(int index) => index >= 0 && index < QuickCount;
        // 한 칸에 쌓이는 개수. 도구·장비는 한 칸에 하나.
        public int StackFor(ResourceType type) => ResourceTypeNames.StackLimit(type, _stackSize);

        private Slot[] Slots => _slots ??= new Slot[QuickCount + _slotCount];

        private void OnEnable() => WorldMorning.Came += Spoil;
        private void OnDisable() => WorldMorning.Came -= Spoil;

        // 아침: 날고기·날생선이 그 칸에서 그대로 상한 음식이 된다. 칸을 합치지 않아 놓아둔 자리가 흐트러지지 않는다.
        private void Spoil()
        {
            var slots = Slots;
            int spoiled = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].Empty || !Spoilage.Spoils(slots[i].Type)) continue;
                slots[i].Type = Spoilage.After(slots[i].Type);
                spoiled += slots[i].Count;
            }
            if (spoiled == 0) return;
            Changed?.Invoke();
            Spoilage.TellMine(spoiled);
        }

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

        /// <summary>가방 칸(퀵슬롯 제외) 중 찬 칸 수.</summary>
        public int UsedBagSlots
        {
            get
            {
                int used = 0;
                for (int i = QuickCount; i < Slots.Length; i++) if (!Slots[i].Empty) used++;
                return used;
            }
        }

        public int Get(ResourceType type)
        {
            int total = 0;
            foreach (var slot in Slots) if (!slot.Empty && slot.Type == type) total += slot.Count;
            return total;
        }

        public int SpaceFor(ResourceType type) => SpaceIn(Slots, type);

        private int SpaceIn(Slot[] slots, ResourceType type)
        {
            int space = 0;
            foreach (var slot in slots)
                space += slot.Empty ? StackFor(type) : slot.Type == type ? StackFor(type) - slot.Count : 0;
            return space;
        }

        public bool FitsAfterSpending(IReadOnlyList<ResourceCost> costs, ResourceType type, int amount)
        {
            var after = (Slot[])Slots.Clone();
            if (costs != null)
                foreach (var cost in costs) Remove(after, cost.Type, cost.Amount);
            return SpaceIn(after, type) >= amount;
        }

        /// <summary>이 재료들이 한꺼번에 모두 들어가는지. 종류마다 SpaceFor로 따로 보면 빈 칸 하나를 여럿이 함께 쓰는 것으로 잘못 센다.</summary>
        public bool FitsAll(IReadOnlyDictionary<ResourceType, int> loads)
        {
            int free = 0;
            foreach (var slot in Slots) if (slot.Empty) free++;
            foreach (var load in loads)
            {
                int stack = StackFor(load.Key), left = load.Value;
                foreach (var slot in Slots)
                    if (!slot.Empty && slot.Type == load.Key) left -= stack - slot.Count;
                if (left > 0) free -= (left + stack - 1) / stack;
            }
            return free >= 0;
        }

        public int Add(ResourceType type, int amount) => Add(type, amount, 0);

        /// <summary>쓰던 도구를 남은 내구도 그대로 넣습니다. durability 0은 새것.</summary>
        public int Add(ResourceType type, int amount, int durability)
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
                slots[i] = new Slot { Type = type, Count = put, Durability = ItemDurability.Normalize(type, durability) };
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
                foreach (var cost in costs) Remove(Slots, cost.Type, cost.Amount);
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// from 칸의 아이템을 to 칸으로 옮깁니다(드래그 앤 드롭). amount가 0 이하이면 전부.
        /// 빈 칸이면 옮기고, 같은 아이템이면 한 칸 최대치까지 합치고, 다른 아이템이면 전부 옮길 때만 자리를 바꿉니다.
        /// 도구처럼 한 칸에 하나인 것은 같은 종류끼리도 자리를 바꿉니다(남은 내구도가 서로 다르므로).
        /// 무엇이든 바뀌었으면 true.
        /// </summary>
        public bool Move(int from, int to, int amount = 0)
        {
            var slots = Slots;
            if (from == to || from < 0 || to < 0 || from >= slots.Length || to >= slots.Length) return false;
            var source = slots[from];
            if (source.Empty) return false;
            if (amount <= 0 || amount > source.Count) amount = source.Count;
            var target = slots[to];
            if (target.Empty || target.Type == source.Type && StackFor(source.Type) > 1)
            {
                int room = StackFor(source.Type) - (target.Empty ? 0 : target.Count);
                int put = Mathf.Min(amount, room);
                if (put <= 0) return false;
                slots[to] = new Slot { Type = source.Type, Count = (target.Empty ? 0 : target.Count) + put, Durability = source.Durability };
                source.Count -= put;
                slots[from] = source.Count > 0 ? source : default;
            }
            else
            {
                // 다른 아이템과 나눠 옮기면 둘 곳이 없으므로 전부 옮길 때만 바꾼다.
                if (amount < source.Count) return false;
                slots[to] = source;
                slots[from] = target;
            }
            Changed?.Invoke();
            return true;
        }

        /// <summary>빈 칸에 한 묶음을 그대로 넣습니다(보관 상자에서 드래그로 꺼낼 때). 넣은 개수를 돌려줍니다.</summary>
        public int PutInto(int index, ResourceType type, int amount, int durability = 0)
        {
            var slots = Slots;
            if (index < 0 || index >= slots.Length || amount <= 0) return 0;
            var target = slots[index];
            if (!target.Empty && target.Type != type) return 0;
            int put = Mathf.Min(amount, StackFor(type) - (target.Empty ? 0 : target.Count));
            if (put <= 0) return 0;
            slots[index] = new Slot { Type = type, Count = (target.Empty ? 0 : target.Count) + put, Durability = ItemDurability.Normalize(type, durability) };
            Changed?.Invoke();
            return put;
        }

        /// <summary>한 칸에서 amount개를 뺍니다(나눠 옮기기). 뺀 개수를 돌려줍니다.</summary>
        public int TakeFrom(int index, int amount)
        {
            var slots = Slots;
            if (index < 0 || index >= slots.Length || slots[index].Empty || amount <= 0) return 0;
            int take = Mathf.Min(amount, slots[index].Count);
            slots[index].Count -= take;
            if (slots[index].Count <= 0) slots[index] = default;
            Changed?.Invoke();
            return take;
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

        /// <summary>한 칸의 도구를 amount만큼 닳게 합니다. 다 닳으면 칸에서 사라지고 true.</summary>
        public bool WearSlot(int index, int amount)
        {
            var slots = Slots;
            if (index < 0 || index >= slots.Length || slots[index].Empty || amount <= 0 || !ItemDurability.Has(slots[index].Type)) return false;
            int left = ItemDurability.Normalize(slots[index].Type, slots[index].Durability) - amount;
            if (left > 0) slots[index].Durability = left;
            else slots[index] = default;
            Changed?.Invoke();
            return left <= 0;
        }

        /// <summary>
        /// type 하나를 뺍니다. 여러 칸에 있으면 남은 내구도가 durability(0이면 새것)에 가장 가까운 칸, 같으면 prefer 칸이 먼저이고 그다음은 뒤쪽 칸.
        /// 던지거나 버리는 사이 칸을 옮겨도 그 물건이 빠지게 하려고 둔다. 뺀 것의 내구도는 taken, 없으면 false.
        /// </summary>
        public bool TakeMatching(ResourceType type, int durability, int prefer, out int taken)
        {
            var slots = Slots;
            int wanted = ItemDurability.Normalize(type, durability), best = -1, bestGap = int.MaxValue;
            for (int i = slots.Length - 1; i >= 0; i--)
            {
                if (slots[i].Empty || slots[i].Type != type) continue;
                int gap = Mathf.Abs(slots[i].Durability - wanted);
                if (gap > bestGap || gap == bestGap && i != prefer) continue;
                best = i;
                bestGap = gap;
            }
            taken = best >= 0 ? slots[best].Durability : 0;
            return best >= 0 && TakeFrom(best, 1) > 0;
        }

        public void Clear()
        {
            Array.Clear(Slots, 0, Slots.Length);
            Changed?.Invoke();
        }

        public void KeepOnly(Predicate<ResourceType> keep)
        {
            var slots = Slots;
            for (int i = 0; i < slots.Length; i++)
                if (!slots[i].Empty && !keep(slots[i].Type)) slots[i] = default;
            Changed?.Invoke();
        }

        // 죽은 자리에 칸마다 한 묶음씩 둘레로 쏟는다. 누구든 가까이 가면(2m) 자동으로 줍는다.
        public int DropAll(Vector3 at, float seconds) => DropExcept(at, null, seconds);

        public int DropExcept(Vector3 at, Predicate<ResourceType> keep, float seconds)
        {
            var slots = Slots;
            int dropped = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].Empty || keep != null && keep(slots[i].Type)) continue;
                float angle = dropped * 2.4f;
                var outward = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                GroundItem.Spawn(slots[i].Type, slots[i].Count, at + Vector3.up * .6f, outward * UnityEngine.Random.Range(1f, 2.2f) + Vector3.up * 3f,
                    lifeSeconds: seconds, durability: slots[i].Durability);
                slots[i] = default;
                dropped++;
            }
            Changed?.Invoke();
            return dropped;
        }

        // 뒤쪽 칸부터 빼서, 앞쪽에 모아 둔 칸(퀵슬롯 포함)이 오래 남게 합니다.
        private static void Remove(Slot[] slots, ResourceType type, int amount)
        {
            for (int i = slots.Length - 1; i >= 0 && amount > 0; i--)
            {
                if (slots[i].Empty || slots[i].Type != type) continue;
                int take = Mathf.Min(amount, slots[i].Count);
                slots[i].Count -= take;
                amount -= take;
                if (slots[i].Count <= 0) slots[i] = default;
            }
        }
    }
}
