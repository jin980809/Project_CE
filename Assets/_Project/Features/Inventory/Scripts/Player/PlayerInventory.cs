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
    /// 앞의 QuickCount(5)칸은 퀵슬롯(화면 아래, 숫자키 1~5), 그 뒤 _slotCount칸이 가방입니다(12-08: 5 + 20 = 25칸).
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
        /// <summary>앞쪽 퀵슬롯 칸 수. 칸 번호 0~4가 퀵슬롯 1~5번입니다.</summary>
        public const int QuickCount = 5;
        // 가방 칸 수(퀵슬롯 제외).
        [SerializeField, Min(1)] private int _slotCount = 20;
        [SerializeField, Min(1)] private int _stackSize = 20;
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

        public int SpaceFor(ResourceType type)
        {
            int space = 0;
            foreach (var slot in Slots)
                space += slot.Empty ? StackFor(type) : slot.Type == type ? StackFor(type) - slot.Count : 0;
            return space;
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
                foreach (var cost in costs) Remove(cost.Type, cost.Amount);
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

        // 죽은 자리에 칸마다 한 묶음씩 둘레로 쏟는다. E 줍기(2m)로 다시 주울 수 있다.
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
                    lifeSeconds: seconds, durability: slots[i].Durability);
                dropped++;
            }
            Array.Clear(slots, 0, slots.Length);
            Changed?.Invoke();
            return dropped;
        }

        // 뒤쪽 칸부터 빼서, 앞쪽에 모아 둔 칸(퀵슬롯 포함)이 오래 남게 합니다.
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
        // 테스트용 치트: 에디터에서만 F9로 생존 테스트에 쓰는 물건 묶음을 얻습니다(가방에 들어가는 만큼). 빌드에는 들어가지 않습니다.
        // 모든 재료를 넣으면 한 칸에 하나씩 들어가는 도구(돌도끼 등)가 가방을 다 채워서, 필요한 것만 골랐다.
        // 장비(쌓이지 않는 것)는 이미 있으면 더 주지 않는다.
        private static readonly ResourceCost[] CheatKit =
        {
            new ResourceCost(ResourceType.Bow, 1),
            new ResourceCost(ResourceType.Arrow, 20),
            new ResourceCost(ResourceType.Spear, 1),
            new ResourceCost(ResourceType.FishingRod, 1),
            new ResourceCost(ResourceType.Shovel, 1),
            new ResourceCost(ResourceType.BoardKit, 10),
            new ResourceCost(ResourceType.DoorKit, 2),
            new ResourceCost(ResourceType.HousePlan, 1),
            new ResourceCost(ResourceType.Torch, 1),
            new ResourceCost(ResourceType.Bandage, 5),
            new ResourceCost(ResourceType.Herb, 10),
            new ResourceCost(ResourceType.Meat, 5),
            new ResourceCost(ResourceType.RoastMeat, 5),
            new ResourceCost(ResourceType.Berry, 5),
            new ResourceCost(ResourceType.PoisonBerry, 3),
            new ResourceCost(ResourceType.Mushroom, 5),
            new ResourceCost(ResourceType.PoisonMushroom, 3),
            new ResourceCost(ResourceType.PureWater, 5),
            new ResourceCost(ResourceType.PondWater, 3),
            new ResourceCost(ResourceType.SeaWater, 3),
            new ResourceCost(ResourceType.Wood, 20),
            new ResourceCost(ResourceType.Stone, 20),
        };

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.f9Key.wasPressedThisFrame) return;
            foreach (var item in CheatKit)
            {
                if (StackFor(item.Type) == 1 && Get(item.Type) > 0) continue;
                Add(item.Type, item.Amount);
            }
        }
#endif
    }
}
