using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 손에 든 도구·무기가 닳고 부서지는 일(12-14). 채집·삽질은 직접, 사냥·건설은 Core <see cref="IHeldWear"/>로 부른다.
    /// 값은 가방 칸(PlayerInventory.Slot.Durability)에 있고, 여기서는 1보다 작은 양을 모으고 부서지면 알린다.
    /// Quickbar가 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HeldItemWear : MonoBehaviour, IHeldWear
    {
        private PlayerInventory _inventory;
        private Quickbar _quickbar;
        // 아직 1이 안 된 양(종류별). 짧게 여러 번 작업해도 사라지지 않게 모아 둔다.
        private readonly Dictionary<ResourceType, float> _rest = new Dictionary<ResourceType, float>();

        private void Awake()
        {
            _inventory = GetComponent<PlayerInventory>();
            _quickbar = GetComponent<Quickbar>();
        }

        public bool Wear(ResourceType type, float amount)
        {
            if (_inventory == null || amount <= 0f || !ItemDurability.Has(type)) return false;
            _rest.TryGetValue(type, out float rest);
            rest += amount;
            int whole = Mathf.FloorToInt(rest);
            _rest[type] = rest - whole;
            if (whole <= 0) return false;
            int index = HeldIndex(type);
            for (int i = 0; i < _inventory.SlotCount && index < 0; i++)
                if (Is(i, type)) index = i;
            if (index < 0 || !_inventory.WearSlot(index, whole)) return false;
            _rest.Remove(type);
            // 횃불이 다 탄 것은 불을 든 쪽(IslandField)이 알린다.
            if (_quickbar != null && type != ResourceType.Torch) _quickbar.ShowMessage(WithSubject(ResourceTypeNames.Korean(type)) + " 부서졌어요");
            return true;
        }

        public int HeldDurability(ResourceType type)
        {
            int index = HeldIndex(type);
            return index < 0 ? 0 : _inventory.GetSlot(index).Durability;
        }

        public bool TryTake(ResourceType type, int durability, out int taken)
        {
            taken = 0;
            return _inventory != null && _inventory.TakeMatching(type, durability, HeldIndex(type), out taken);
        }

        private int HeldIndex(ResourceType type) =>
            _inventory != null && _quickbar != null && _quickbar.Selected >= 0 && Is(_quickbar.Selected, type) ? _quickbar.Selected : -1;

        private bool Is(int index, ResourceType type)
        {
            var slot = _inventory.GetSlot(index);
            return !slot.Empty && slot.Type == type;
        }

        // "돌도끼가", "활이"
        private static string WithSubject(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            char last = name[name.Length - 1];
            bool closed = last >= '가' && last <= '힣' && (last - '가') % 28 != 0;
            return name + (closed ? "이" : "가");
        }
    }
}
