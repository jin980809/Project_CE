using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 보관 상자(시설). 작업대 근처에서 제작해 놓고, 가까이서 E를 누르면 가방과 상자가 같이 열린다(StorageChestWindow).
    /// - 칸 수는 시트 GlobalConfig StorageSlots(20칸), 칸마다 가방과 같은 쌓기 한도(ResourceTypeNames.StackLimit).
    /// - 건설 모드(B)의 철거(X)로 치우면 안의 물건은 바닥에 떨어지고 재료 절반을 돌려받는다.
    /// - 멀티에서는 넣고 빼기를 방장이 판정한다(Net). 혼자일 때는 바로 넣고 뺀다.
    /// 모델이 없어서 작업대처럼 기본 도형으로 만든 나무 상자다.
    /// </summary>
    public class StorageChest : MonoBehaviour, IDemolishable
    {
        // 12-22까지 저장된 상자는 16칸이라 시트가 더 작아져도 그 아래로는 줄이지 않는다.
        private const int FewestSlots = 16;
        /// <summary>상자 칸 수. 시트 GlobalConfig StorageSlots.</summary>
        public static int SlotCount => Mathf.Max(FewestSlots, Tables.Config.StorageSlots ?? 20);
        // 가방 쌓기 한도와 같게 둔다(12-18: 쌓이는 것은 30, ResourceTypeNames.SlotStack).
        private const int StackSize = ResourceTypeNames.SlotStack;
        public static readonly Vector3 Size = new Vector3(1f, .6f, .62f);
        /// <summary>상자를 열 수 있는 거리(상자 가장자리에서).</summary>
        public const float UseRange = 1.4f;
        private const float PersonGap = .3f;
        private static readonly Color Wood = new Color(.55f, .38f, .22f);
        private static readonly Color Band = new Color(.35f, .24f, .15f);
        // 철거하면 돌려받는 재료(제작 재료 나무 10의 절반).
        // 회수하면 만들 때 든 재료 전부(12-18).
        private static readonly ResourceCost[] Refund = { new ResourceCost(ResourceType.StorageChestKit, 1) };
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly List<StorageChest> Chests = new List<StorageChest>();

        // 표를 읽어야 해서 필드 초기화가 아니라 Awake에서 만든다.
        private PlayerInventory.Slot[] _slots;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;

        /// <summary>멀티에서 넣고 빼기를 보내는 쪽. null이면 혼자(바로 적용).</summary>
        public static IStorageNet Net { get; set; }

        /// <summary>내 생존자 가방. 멀티에서 방장이 돌려준 물건을 여기 넣는다(StorageChestWindow가 정함).</summary>
        public static IResourceStore LocalBag { get; set; }

        /// <summary>지금 섬에 있는 상자(멀티 동기화가 새로 생긴 것·없어진 것을 찾을 때 씀).</summary>
        public static IReadOnlyList<StorageChest> All => Chests;

        /// <summary>멀티에서 PC끼리 같은 상자를 가리키는 번호. 0이면 아직 다른 PC에 알리지 않은 것.</summary>
        public long NetId { get; set; }

        /// <summary>안의 물건이 바뀌었다(창 다시 그리기).</summary>
        public event Action Changed;

        public string DisplayName => "보관 상자";
        public Vector3 Position => transform.position;
        public PlayerInventory.Slot GetSlot(int index) => _slots[index];

        public int UsedSlots
        {
            get
            {
                int used = 0;
                foreach (var slot in _slots) if (!slot.Empty) used++;
                return used;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry()
        {
            Chests.Clear();
            Net = null;
            LocalBag = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterBuilder() => Facilities.Register(FacilityKind.StorageChest, new Builder());

        private sealed class Builder : IFacilityBuilder
        {
            public string Name => "보관 상자";
            public GameObject BuildGhost() => StorageChest.BuildGhost();
            public void SetGhostColor(GameObject ghost, Color color) => Workbench.SetGhostColor(ghost, color);
            public bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason) =>
                StorageChest.CheckSpot(at, rotation, person, out floor, out reason);
            public void Build(Vector3 position, Quaternion rotation) => StorageChest.Build(position, rotation);
        }

        private void Awake() => _slots = new PlayerInventory.Slot[SlotCount];
        private void OnEnable()
        {
            Chests.Add(this);
            WorldMorning.Came += OnMorning;
        }

        private void OnDisable()
        {
            Chests.Remove(this);
            WorldMorning.Came -= OnMorning;
        }

        // 멀티에서는 방장이 바꿔서 내용을 다시 보낸다(LocalStorageSync).
        private void OnMorning()
        {
            if (Net == null) Spoil();
        }

        /// <summary>안의 날고기·날생선을 상한 음식으로 바꾼다. 바뀐 것이 있으면 true.</summary>
        public bool Spoil()
        {
            bool changed = false;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Empty || !Spoilage.Spoils(_slots[i].Type)) continue;
                _slots[i].Type = Spoilage.After(_slots[i].Type);
                changed = true;
            }
            if (changed) Changed?.Invoke();
            return changed;
        }

        /// <summary>position에서 가장 가까운, UseRange 안의 상자. 없으면 null.</summary>
        public static StorageChest Nearest(Vector3 position)
        {
            StorageChest best = null;
            var pick = new InteractPick();
            foreach (var chest in Chests)
            {
                float gap = chest.DistanceTo(position);
                if (gap > UseRange || !InteractFacing.Faces(position, chest.transform.position, gap)) continue;
                InteractFacing.FrontOf(chest.transform, Size, out float angle);
                if (pick.Take(angle, gap)) best = chest;
            }
            return best;
        }

        /// <summary>상자 가장자리에서 position까지의 수평 거리. 높이가 2.5m 넘게 다르면 아주 멀다고 본다.</summary>
        public float DistanceTo(Vector3 position)
        {
            var local = transform.InverseTransformPoint(position);
            if (Mathf.Abs(local.y) >= 2.5f) return float.MaxValue;
            return EdgeGap(local);
        }

        private static float EdgeGap(Vector3 local) =>
            new Vector2(Mathf.Max(0, Mathf.Abs(local.x) - Size.x * .5f), Mathf.Max(0, Mathf.Abs(local.z) - Size.z * .5f)).magnitude;

        // ---- 넣고 빼기

        /// <summary>
        /// 가방 칸 하나를 통째로 넣는다. 혼자면 바로 넣고 못 들어간 것은 가방에 돌려준다.
        /// 멀티면 가방에서 빼서 방장에게 보내고, 못 들어간 것은 방장 답이 오면 돌려받는다.
        /// </summary>
        public void PutFromBag(PlayerInventory bag, int bagSlot) => PutFromBag(bag, bagSlot, 0);

        /// <summary>가방 칸에서 amount개(0 이하이면 통째로)를 넣는다(드래그, Shift면 절반).</summary>
        public void PutFromBag(PlayerInventory bag, int bagSlot, int amount)
        {
            var slot = bag.GetSlot(bagSlot);
            if (slot.Empty) return;
            if (amount <= 0 || amount >= slot.Count) slot = bag.TakeSlot(bagSlot);
            else slot.Count = bag.TakeFrom(bagSlot, amount);
            if (slot.Count <= 0) return;
            if (Net != null)
            {
                Net.RequestPut(this, slot.Type, slot.Count, slot.Durability);
                return;
            }
            int put = Put(slot.Type, slot.Count, slot.Durability);
            if (put < slot.Count) ReturnTo(bag, slot.Type, slot.Count - put, slot.Durability);
        }

        /// <summary>상자 칸에서 amount개까지 가방으로 꺼낸다(멀티면 방장에게 부탁).</summary>
        public void TakeToBag(IResourceStore bag, int index, int amount)
        {
            var slot = _slots[index];
            if (slot.Empty || amount <= 0) return;
            if (Net != null)
            {
                Net.RequestTake(this, index, slot.Type, amount);
                return;
            }
            int taken = Take(index, slot.Type, amount, out int durability);
            if (taken > 0) ReturnTo(bag, slot.Type, taken, durability);
        }

        /// <summary>type을 amount개까지 넣고 넣은 개수를 돌려준다. (멀티에서는 방장만 부른다)</summary>
        public int Put(ResourceType type, int amount, int durability)
        {
            int limit = ResourceTypeNames.StackLimit(type, StackSize), left = amount;
            // 같은 종류 칸부터 채우고, 그다음 빈 칸.
            for (int pass = 0; pass < 2 && left > 0; pass++)
                for (int i = 0; i < _slots.Length && left > 0; i++)
                {
                    var slot = _slots[i];
                    if (pass == 0 ? slot.Empty || slot.Type != type : !slot.Empty) continue;
                    int add = Mathf.Min(left, limit - (slot.Empty ? 0 : slot.Count));
                    if (add <= 0) continue;
                    _slots[i] = new PlayerInventory.Slot { Type = type, Count = (slot.Empty ? 0 : slot.Count) + add, Durability = ItemDurability.Normalize(type, durability) };
                    left -= add;
                }
            if (left != amount) Changed?.Invoke();
            return amount - left;
        }

        /// <summary>index 칸이 type이면 amount개까지 빼고 뺀 개수와 남은 내구도를 돌려준다. (멀티에서는 방장만 부른다)</summary>
        public int Take(int index, ResourceType type, int amount, out int durability)
        {
            durability = 0;
            if (index < 0 || index >= _slots.Length) return 0;
            var slot = _slots[index];
            if (slot.Empty || slot.Type != type) return 0;
            durability = slot.Durability;
            int taken = Mathf.Min(amount, slot.Count);
            slot.Count -= taken;
            _slots[index] = slot.Count > 0 ? slot : default;
            Changed?.Invoke();
            return taken;
        }

        /// <summary>안의 물건을 통째로 바꾼다(멀티: 방장이 보낸 내용).</summary>
        public void SetContents(IReadOnlyList<int> types, IReadOnlyList<int> counts, IReadOnlyList<int> durabilities)
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                int count = counts != null && i < counts.Count ? counts[i] : 0;
                if (count <= 0 || types == null || i >= types.Count)
                {
                    _slots[i] = default;
                    continue;
                }
                var type = (ResourceType)types[i];
                int durability = durabilities != null && i < durabilities.Count ? durabilities[i] : 0;
                _slots[i] = new PlayerInventory.Slot { Type = type, Count = count, Durability = ItemDurability.Normalize(type, durability) };
            }
            Changed?.Invoke();
        }

        /// <summary>안의 물건(칸 순서대로 종류 번호, 개수, 남은 내구도).</summary>
        public void GetContents(int[] types, int[] counts, int[] durabilities)
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                types[i] = _slots[i].Empty ? 0 : (int)_slots[i].Type;
                counts[i] = _slots[i].Empty ? 0 : _slots[i].Count;
                durabilities[i] = _slots[i].Empty ? 0 : _slots[i].Durability;
            }
        }

        /// <summary>멀티: 방장이 돌려준 물건을 내 가방에(가득 차면 발밑에).</summary>
        public static void GiveToLocal(ResourceType type, int amount, int durability = 0)
        {
            if (amount <= 0) return;
            ReturnTo(LocalBag, type, amount, durability);
        }

        private static void ReturnTo(IResourceStore bag, ResourceType type, int amount, int durability)
        {
            int added = bag != null ? bag.Add(type, amount, durability) : 0;
            if (added >= amount) return;
            var owner = bag as Component;
            var at = owner != null ? owner.transform.position + owner.transform.forward * .4f + Vector3.up : Vector3.zero;
            GroundItem.Spawn(type, amount - added, at, Vector3.up * 2, durability: durability);
        }

        // ---- 놓기·짓기

        /// <summary>at 근처 바닥에 상자를 놓을 수 있는지(작업대와 같은 규칙).</summary>
        public static bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason)
        {
            floor = at;
            reason = null;
            int mask = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);
            // 1.5m 위에서 쏜다: 집 안에서 놓을 때 3m 위 지붕에 먼저 걸리지 않게(12-10).
            if (!Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var hit, 4.5f, mask, QueryTriggerInteraction.Ignore))
            {
                reason = "놓을 바닥이 없어요";
                return false;
            }
            floor = hit.point;
            if (hit.normal.y < .85f)
            {
                reason = "평평한 곳에 놓아야 해요";
                return false;
            }
            if (Mathf.Abs(floor.y - person.position.y) > .6f)
            {
                reason = "서 있는 곳과 높이가 비슷한 곳에 놓아야 해요";
                return false;
            }
            var local = Quaternion.Inverse(rotation) * (person.position - floor);
            if (EdgeGap(local) < PersonGap)
            {
                reason = "몸과 겹치지 않게 조금 떨어진 곳에 놓아야 해요";
                return false;
            }
            var center = floor + Vector3.up * (Size.y * .5f + .08f);
            var half = Size * .5f - new Vector3(.02f, .06f, .02f);
            foreach (var c in Physics.OverlapBox(center, half, rotation, mask & ~(1 << WorldLayers.Ground), QueryTriggerInteraction.Ignore))
                if (!c.transform.IsChildOf(person) && (c.attachedRigidbody == null || c.attachedRigidbody.isKinematic))
                {
                    reason = "다른 물체와 겹쳐요";
                    return false;
                }
            return true;
        }

        public static StorageChest Build(Vector3 position, Quaternion rotation)
        {
            var root = new GameObject("StorageChest");
            root.transform.SetPositionAndRotation(position, rotation);
            var box = root.AddComponent<BoxCollider>();
            box.size = Size;
            box.center = Vector3.up * Size.y * .5f;
            BuildVisual(root.transform);
            var chest = root.AddComponent<StorageChest>();
            chest._renderers = root.GetComponentsInChildren<Renderer>();
            return chest;
        }

        public static GameObject BuildGhost()
        {
            var root = new GameObject("StorageChestPreview");
            BuildVisual(root.transform);
            Material ghost = null;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            {
                if (ghost == null) ghost = Workbench.MakeTransparent(renderer.sharedMaterial);
                WorldPropModels.SetPreviewMaterial(renderer, ghost);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return root;
        }

        // 몸통·뚜껑·쇠띠 두 줄·자물쇠. 낮은 폴리곤 나무 상자로 보이게.
        private static void BuildVisual(Transform root)
        {
            if (WorldPropModels.Create("storage_chest", root) != null) return;
            float body = Size.y * .72f, lid = Size.y - body;
            Workbench.Part(root, new Vector3(0, body * .5f, 0), new Vector3(Size.x, body, Size.z), Wood);
            Workbench.Part(root, new Vector3(0, body + lid * .5f, 0), new Vector3(Size.x + .03f, lid, Size.z + .03f), Wood * .9f);
            foreach (var sx in new[] { -1, 1 })
                Workbench.Part(root, new Vector3(sx * Size.x * .3f, Size.y * .5f, 0), new Vector3(.07f, Size.y + .02f, Size.z + .05f), Band);
            Workbench.Part(root, new Vector3(0, body, Size.z * .5f + .03f), new Vector3(.1f, .12f, .04f), new Color(.6f, .6f, .58f));
        }

        public void SetHighlight(bool highlighted)
        {
            if (_renderers == null) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            foreach (var renderer in _renderers)
            {
                if (!highlighted)
                {
                    renderer.SetPropertyBlock(null);
                    continue;
                }
                var color = Color.Lerp(renderer.sharedMaterial.color, new Color(1, .25f, .2f), .6f);
                _block.SetColor(BaseColorId, color);
                _block.SetColor(ColorId, color);
                renderer.SetPropertyBlock(_block);
            }
        }

        /// <summary>철거(이 PC). 안의 물건을 바닥에 쏟고 만들 때 든 재료를 전부 돌려준다. 바닥 물건은 멀티에서도 모두에게 보인다.</summary>
        public IReadOnlyList<ResourceCost> Demolish()
        {
            var center = transform.position + Vector3.up * (Size.y + .2f);
            for (int i = 0; i < _slots.Length; i++)
            {
                var slot = _slots[i];
                if (slot.Empty) continue;
                var spread = Quaternion.Euler(0, i * 360f / _slots.Length, 0) * Vector3.forward;
                GroundItem.Spawn(slot.Type, slot.Count, center + spread * .2f, spread * 1.6f + Vector3.up * 2.4f, durability: slot.Durability);
                _slots[i] = default;
            }
            RemoveSilently();
            return Salvage.Breakdown(Refund);
        }

        /// <summary>물건을 쏟지 않고 없앤다(멀티: 다른 PC가 철거했을 때. 쏟은 물건은 그 PC에서 바닥 아이템으로 온다).</summary>
        public void RemoveSilently()
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
