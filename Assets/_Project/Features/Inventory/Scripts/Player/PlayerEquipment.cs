using System;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 몸에 입는 장비(복장) 칸. 가방 창 캐릭터 옆에 보입니다.
    /// 칸 구성은 인벤토리 합의서 초안(docs/INVENTORY_INTERFACE.md 3-4, R-07)의 모자·상의·장갑·하의·신발을 따릅니다.
    /// 아직 복장 아이템이 없어서 칸은 비어 있기만 합니다. 복장 아이템(R-07)이 생기면 SlotOf에 종류를 연결하면
    /// 가방에서 입기(TryEquip)·벗기(TryUnequip)가 바로 동작합니다. 추위·방어·내구도(R-08)는 그때 붙입니다.
    /// 합의서의 IEquipment(Core)로 옮길 때 이 클래스가 그 구현이 됩니다.
    /// </summary>
    public class PlayerEquipment : MonoBehaviour
    {
        public enum Slot { Hat, Top, Gloves, Bottom, Shoes }

        public static readonly Slot[] All = (Slot[])Enum.GetValues(typeof(Slot));

        private readonly bool[] _filled = new bool[All.Length];
        private readonly ResourceType[] _worn = new ResourceType[All.Length];

        public event Action Changed;

        public static string Korean(Slot slot)
        {
            switch (slot)
            {
                case Slot.Hat: return "모자";
                case Slot.Top: return "상의";
                case Slot.Gloves: return "장갑";
                case Slot.Bottom: return "하의";
                default: return "신발";
            }
        }

        /// <summary>이 물건을 입을 칸. 복장 아이템이 생기기 전이라 아직 모두 false입니다.</summary>
        public static bool SlotOf(ResourceType type, out Slot slot)
        {
            slot = default;
            return false;
        }

        public static bool CanEquip(ResourceType type) => SlotOf(type, out _);

        public bool TryGet(Slot slot, out ResourceType type)
        {
            type = _worn[(int)slot];
            return _filled[(int)slot];
        }

        /// <summary>가방 칸의 복장을 입습니다. 그 칸에 이미 입은 것이 있으면 가방으로 돌아갑니다.</summary>
        public bool TryEquip(PlayerInventory inventory, int index)
        {
            if (inventory == null) return false;
            var item = inventory.GetSlot(index);
            if (item.Empty || !SlotOf(item.Type, out var slot)) return false;
            // 복장은 한 칸에 하나라서 칸을 통째로 꺼내면 한 벌이다. 비운 칸이 생기므로 벗은 옷은 늘 들어간다.
            inventory.TakeSlot(index);
            if (TryGet(slot, out var old)) inventory.Add(old, 1);
            _worn[(int)slot] = item.Type;
            _filled[(int)slot] = true;
            Changed?.Invoke();
            return true;
        }

        /// <summary>입은 것을 칸 순서대로(빈 칸은 -1). 방장 보고·섬 세이브에 씁니다.</summary>
        public int[] CaptureWorn()
        {
            var worn = new int[All.Length];
            for (int i = 0; i < worn.Length; i++) worn[i] = _filled[i] ? (int)_worn[i] : -1;
            return worn;
        }

        /// <summary>저장본·방장이 보낸 장비로 맞춥니다(가방은 건드리지 않음). 입을 수 없는 종류나 모르는 번호는 비웁니다.</summary>
        public void RestoreWorn(int[] worn)
        {
            for (int i = 0; i < All.Length; i++)
            {
                int type = worn != null && i < worn.Length ? worn[i] : -1;
                bool ok = type >= 0 && Enum.IsDefined(typeof(ResourceType), type)
                    && SlotOf((ResourceType)type, out var slot) && (int)slot == i;
                _filled[i] = ok;
                _worn[i] = ok ? (ResourceType)type : default;
            }
            Changed?.Invoke();
        }

        /// <summary>벗어서 가방에 넣습니다. 가방에 자리가 없으면 false.</summary>
        public bool TryUnequip(PlayerInventory inventory, Slot slot)
        {
            if (inventory == null || !TryGet(slot, out var type) || inventory.SpaceFor(type) < 1) return false;
            inventory.Add(type, 1);
            _filled[(int)slot] = false;
            Changed?.Invoke();
            return true;
        }
    }
}
