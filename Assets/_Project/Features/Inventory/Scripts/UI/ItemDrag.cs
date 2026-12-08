using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 가방 창의 드래그 앤 드롭 상태(가방·퀵슬롯·장비·보관 상자 칸이 같이 쓴다). 한 번에 하나만 끈다.
    /// 칸을 누르면 Press로 기억하고, 누른 채 Threshold(px)보다 많이 움직여야 드래그가 시작된다(Active).
    /// 그 전에 떼면 클릭으로 본다(상자에 넣기·꺼내기, 입기). 놓는 곳의 판정은 InventoryWindow가 한다.
    /// </summary>
    public static class ItemDrag
    {
        public enum Source { None, Inventory, Chest, Equipment }

        // 클릭과 드래그를 가르는 거리(px).
        public const float Threshold = 6f;

        private static Vector2 _pressAt;

        public static Source From { get; private set; }
        /// <summary>끄는 칸 번호(가방·퀵슬롯은 PlayerInventory 칸, 상자는 상자 칸, 장비는 PlayerEquipment.Slot).</summary>
        public static int Index { get; private set; }
        public static ResourceType Type { get; private set; }
        /// <summary>옮길 개수. Shift를 누르고 잡으면 절반(올림).</summary>
        public static int Amount { get; private set; }
        /// <summary>눌렀던 칸 전체를 옮기는지(Shift 절반이 아님).</summary>
        public static bool Whole { get; private set; }
        public static bool Active { get; private set; }
        public static bool Pending => From != Source.None;

        public static void Press(Source from, int index, ResourceType type, int count, bool half, Vector2 at)
        {
            From = from;
            Index = index;
            Type = type;
            Whole = !half || count <= 1;
            Amount = Whole ? count : (count + 1) / 2;
            Active = false;
            _pressAt = at;
        }

        /// <summary>누른 채 움직였으면 드래그를 시작한다.</summary>
        public static void Move(Vector2 mouse)
        {
            if (Pending && !Active && (mouse - _pressAt).sqrMagnitude > Threshold * Threshold) Active = true;
        }

        public static void Clear()
        {
            From = Source.None;
            Active = false;
        }

        public static bool IsDragging(Source from, int index) => Active && From == from && Index == index;
    }
}
