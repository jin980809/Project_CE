using System;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 몸에 입는 장비(복장) 칸. 가방 창 캐릭터 옆에 보입니다.
    /// 칸 구성은 인벤토리 합의서 초안(docs/INVENTORY_INTERFACE.md 3-4, R-07)의 모자·상의·장갑·하의·신발을 따릅니다.
    /// 신발은 생존자의 발과 발가락 뼈에 붙여 걷는 움직임을 따라갑니다.
    /// 합의서의 IEquipment(Core)로 옮길 때 이 클래스가 그 구현이 됩니다.
    /// </summary>
    public class PlayerEquipment : MonoBehaviour, IFootwear, ITravelWear
    {
        public enum Slot { Hat, Top, Gloves, Bottom, Shoes }

        public static readonly Slot[] All = (Slot[])Enum.GetValues(typeof(Slot));

        private readonly bool[] _filled = new bool[All.Length];
        private readonly ResourceType[] _worn = new ResourceType[All.Length];
        // 입은 것의 남은 내구도. 복장은 입고 지낸 게임 속 일수라서, 입고 아침을 맞을 때마다 1 준다(시트 Item 규칙).
        private readonly int[] _durability = new int[All.Length];
        // 직전 프레임의 섬 시계. 밤에서 다음 날 아침으로 넘어간 것만 하루로 센다
        // (섬에 들어올 때나 저장본을 열 때 날짜가 건너뛰는 것은 세지 않는다).
        private int _lastDay;
        private bool _wasNight;

        public event Action Changed;

        private GameObject _shoes;
        private Animator _shoeAnimator;
        private float _nextShoeSearch;

        private void Update()
        {
            if (!WorldClock.Running) return;
            bool morning = _wasNight && !WorldClock.IsNight && WorldClock.Day == _lastDay + 1;
            _lastDay = WorldClock.Day;
            _wasNight = WorldClock.IsNight;
            if (!morning) return;
            foreach (var slot in All)
            {
                if (!TryGet(slot, out var type) || !WearOne(slot)) continue;
                ProjectCE.Shared.UI.GameNotice.Post("입고 있던 " + ResourceTypeNames.Korean(type) + "이(가) 다 해졌어요");
            }
        }

        private void LateUpdate()
        {
            bool worn = TryGet(Slot.Shoes, out var type) && CosmeticItems.Original(type) == ResourceType.Sneakers;
            if (_shoes != null)
            {
                if (_shoes.activeSelf != worn) _shoes.SetActive(worn);
                return;
            }
            if (!worn || Time.unscaledTime < _nextShoeSearch) return;
            _nextShoeSearch = Time.unscaledTime + 1f;
            var animator = GetComponentInChildren<Animator>();
            if (animator == null || animator == _shoeAnimator) return;
            _shoeAnimator = animator;
            _shoes = CreateSneakers(animator);
        }

        private void OnDisable()
        {
            if (_shoes != null) _shoes.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_shoes != null) Destroy(_shoes);
        }

        internal static GameObject CreateSneakers(Animator animator)
        {
            var prefab = Resources.Load<GameObject>("Wearables/sneakers_survivor_skinned");
            if (prefab == null) return null;
            var targetBones = new System.Collections.Generic.Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (var bone in animator.GetComponentsInChildren<Transform>(true))
                if (!targetBones.ContainsKey(BoneName(bone))) targetBones.Add(BoneName(bone), bone);

            var shoes = Instantiate(prefab, animator.transform, false);
            shoes.name = "Worn Sneakers";
            foreach (var skin in shoes.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var bones = skin.bones;
                for (int i = 0; i < bones.Length; i++)
                {
                    if (bones[i] == null || !targetBones.TryGetValue(BoneName(bones[i]), out var destination))
                    {
                        shoes.SetActive(false);
                        Destroy(shoes);
                        return null;
                    }
                    bones[i] = destination;
                }
                skin.bones = bones;
                skin.rootBone = skin.rootBone != null && targetBones.TryGetValue(BoneName(skin.rootBone), out var root)
                    ? root : animator.transform;
            }
            // 몸의 발이 신발 밖으로 뚫고 나오지 않게 몸 쪽 발만 신발 안으로 접는다.
            shoes.AddComponent<ShoeFootFit>().Init(animator);
            return shoes;
        }

        private static string BoneName(Transform bone)
        {
            const string prefix = "mixamorig";
            string name = bone.name;
            int separator = name.LastIndexOf(':');
            if (separator >= 0) return name.Substring(separator + 1);
            return name.StartsWith(prefix, StringComparison.Ordinal)
                ? name.Substring(prefix.Length).TrimStart('_')
                : name;
        }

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

        /// <summary>이 물건을 입을 칸. 복장 아이템만 true를 반환합니다.</summary>
        public static bool SlotOf(ResourceType type, out Slot slot)
        {
            switch (CosmeticItems.Original(type))
            {
                case ResourceType.IslandFedora: slot = Slot.Hat; return true;
                case ResourceType.HawaiianShirt: slot = Slot.Top; return true;
                case ResourceType.CottonShorts: slot = Slot.Bottom; return true;
                case ResourceType.Sneakers: slot = Slot.Shoes; return true;
                default: slot = default; return false;
            }
        }

        public static bool CanEquip(ResourceType type) => SlotOf(type, out _);

        public TravelWear WornTravelGear => new TravelWear((byte)(
            (Wears(Slot.Hat, ResourceType.IslandFedora) ? TravelWear.Hat : 0)
            | (Wears(Slot.Top, ResourceType.HawaiianShirt) ? TravelWear.Top : 0)
            | (Wears(Slot.Bottom, ResourceType.CottonShorts) ? TravelWear.Bottom : 0)
            | (Wears(Slot.Shoes, ResourceType.Sneakers) ? TravelWear.Shoes : 0)));

        bool Wears(Slot slot, ResourceType type) => TryGet(slot, out var worn) && CosmeticItems.Original(worn) == type;

        public static TravelWear TravelGearFromSnapshot(int[] worn)
        {
            bool WearsAt(Slot slot, ResourceType type) => worn != null && (int)slot < worn.Length && CosmeticItems.Original((ResourceType)worn[(int)slot]) == type;
            return new TravelWear((byte)(
                (WearsAt(Slot.Hat, ResourceType.IslandFedora) ? TravelWear.Hat : 0)
                | (WearsAt(Slot.Top, ResourceType.HawaiianShirt) ? TravelWear.Top : 0)
                | (WearsAt(Slot.Bottom, ResourceType.CottonShorts) ? TravelWear.Bottom : 0)
                | (WearsAt(Slot.Shoes, ResourceType.Sneakers) ? TravelWear.Shoes : 0)));
        }

        public bool TryGet(Slot slot, out ResourceType type)
        {
            type = _worn[(int)slot];
            return _filled[(int)slot];
        }

        /// <summary>입은 것의 남은 내구도. 비어 있거나 닳지 않는 것이면 0.</summary>
        public int DurabilityOf(Slot slot) => _filled[(int)slot] ? _durability[(int)slot] : 0;

        public bool FellHard() => WearOne(Slot.Shoes);

        // 입은 것을 1 닳게 한다. 다 닳아 없어졌으면 true.
        private bool WearOne(Slot slot)
        {
            int i = (int)slot;
            if (!_filled[i] || !ItemDurability.Has(_worn[i])) return false;
            _durability[i] = ItemDurability.Normalize(_worn[i], _durability[i]) - 1;
            _filled[i] = _durability[i] > 0;
            Changed?.Invoke();
            return !_filled[i];
        }

        /// <summary>가방 칸의 복장을 입습니다. 그 칸에 이미 입은 것이 있으면 가방으로 돌아갑니다.</summary>
        public bool TryEquip(PlayerInventory inventory, int index)
        {
            if (inventory == null) return false;
            var item = inventory.GetSlot(index);
            if (item.Empty || !SlotOf(item.Type, out var slot)) return false;
            // 복장은 한 칸에 하나라서 칸을 통째로 꺼내면 한 벌이다. 비운 칸이 생기므로 벗은 옷은 늘 들어간다.
            inventory.TakeSlot(index);
            if (TryGet(slot, out var old)) inventory.Add(old, 1, _durability[(int)slot]);
            _worn[(int)slot] = item.Type;
            _durability[(int)slot] = item.Durability;
            _filled[(int)slot] = true;
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// 가방을 거치지 않고 바로 입힙니다(처음 섬에 왔을 때 신고 있는 운동화). 그 칸이 비어 있을 때만 입히고,
        /// 이미 무언가 입고 있거나 입을 수 없는 종류면 false라 부르는 쪽이 가방에 넣습니다.
        /// </summary>
        public bool TryWearNew(ResourceType type)
        {
            if (!SlotOf(type, out var slot) || _filled[(int)slot]) return false;
            _worn[(int)slot] = type;
            _durability[(int)slot] = ItemDurability.Max(type);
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

        /// <summary>입은 것의 남은 내구도를 칸 순서대로(빈 칸은 0).</summary>
        public int[] CaptureDurability()
        {
            var durability = new int[All.Length];
            for (int i = 0; i < durability.Length; i++) durability[i] = _filled[i] ? _durability[i] : 0;
            return durability;
        }

        /// <summary>저장본·방장이 보낸 장비로 맞춥니다(가방은 건드리지 않음). 입을 수 없는 종류나 모르는 번호는 비웁니다.</summary>
        public void RestoreWorn(int[] worn, int[] durability)
        {
            for (int i = 0; i < All.Length; i++)
            {
                int type = worn != null && i < worn.Length ? worn[i] : -1;
                bool ok = type >= 0 && Enum.IsDefined(typeof(ResourceType), type)
                    && SlotOf((ResourceType)type, out var slot) && (int)slot == i;
                _filled[i] = ok;
                _worn[i] = ok ? (ResourceType)type : default;
                _durability[i] = ok ? ItemDurability.Normalize(_worn[i], durability != null && i < durability.Length ? durability[i] : 0) : 0;
            }
            Changed?.Invoke();
        }

        /// <summary>벗어서 가방에 넣습니다. 가방에 자리가 없으면 false.</summary>
        public bool TryUnequip(PlayerInventory inventory, Slot slot)
        {
            if (inventory == null || !TryGet(slot, out var type) || inventory.SpaceFor(type) < 1) return false;
            inventory.Add(type, 1, _durability[(int)slot]);
            _filled[(int)slot] = false;
            Changed?.Invoke();
            return true;
        }
    }
}
