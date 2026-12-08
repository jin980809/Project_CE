using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 퀵슬롯으로 손에 든 아이템과, 퀵슬롯에 넣어 둔 도구(손에 안 든 것)를 몸에 붙여 보여 준다(12-08).
    /// - 모델·자리는 ItemHeldModels(Resources)에서 읽고, 없는 아이템은 아래 기본 자리와 임시 도형(막대+머리, 작은 상자)을 쓴다.
    /// - 모델·애니메이션은 곧 통째로 바뀌므로 Humanoid 뼈(손·가슴·엉덩이)를 찾아 붙이고, 뼈가 사라지면 다시 찾는다.
    ///   가져온 뼈대가 100배 크기일 수 있어 뼈의 자식으로 두지 않고 매 프레임 자리만 옮긴다(사냥 쪽 횃불·칼과 같은 방식).
    ///   자리와 회전은 몸 방향 기준이라 뼈 축이 모델마다 달라도 같게 보인다. 애니메이션은 건드리지 않는다.
    /// - 활·횃불·돌 창(손)은 사냥 쪽이 따로 그리므로 여기서는 그리지 않는다.
    /// 다른 사람 화면에 보이게 하는 것(멀티 동기화)은 다른 담당이 한다.
    /// </summary>
    [DisallowMultipleComponent]
    public class HeldItemView : MonoBehaviour
    {
        // 뼈를 다시 찾는 간격(초). 모델을 바꿔 끼웠을 때 따라가려고 둔다.
        private const float RefindSeconds = 1f;
        private static readonly Color Handle = new Color(.42f, .29f, .17f);

        private Quickbar _quickbar;
        private PlayerInventory _inventory;
        private Transform _rightHand, _leftHand, _chest, _hips;
        private float _nextFind;
        private readonly Dictionary<ResourceType, Transform> _heldModels = new Dictionary<ResourceType, Transform>();
        private readonly Dictionary<ResourceType, Transform> _stowModels = new Dictionary<ResourceType, Transform>();
        private readonly HashSet<ResourceType> _shownStow = new HashSet<ResourceType>();
        private readonly List<ResourceType> _keys = new List<ResourceType>();
        private Transform _shownHeld;

        private void Awake()
        {
            _quickbar = GetComponent<Quickbar>();
            _inventory = GetComponent<PlayerInventory>();
        }

        private void OnDisable()
        {
            foreach (var model in _heldModels.Values) if (model) model.gameObject.SetActive(false);
            foreach (var model in _stowModels.Values) if (model) model.gameObject.SetActive(false);
            _shownHeld = null;
            _shownStow.Clear();
        }

        private void OnDestroy()
        {
            foreach (var model in _heldModels.Values) if (model) Destroy(model.gameObject);
            foreach (var model in _stowModels.Values) if (model) Destroy(model.gameObject);
        }

        private void LateUpdate()
        {
            if (_quickbar == null || _inventory == null) return;
            if ((_rightHand == null || _chest == null) && Time.time >= _nextFind) FindBones();
            var body = Quaternion.Euler(0, transform.eulerAngles.y, 0);
            var data = ItemHeldModels.Load();

            // 손에 든 것
            Transform held = null;
            if (_quickbar.TryGetHeld(out var type))
            {
                if (!DrawnElsewhereInHand(type))
                {
                    held = Model(_heldModels, type, data);
                    ItemHeldModels.Entry entry = null;
                    data?.TryGet(type, out entry);
                    var hand = (entry != null ? entry.HeldHand : ItemHeldModels.Hand.Right) == ItemHeldModels.Hand.Left ? _leftHand : _rightHand;
                    var anchor = hand != null ? hand.position : transform.position + body * new Vector3(.25f, 1f, .2f);
                    Vector3 offset = entry != null ? entry.HeldPosition : DefaultHeldPosition;
                    Vector3 euler = entry != null ? entry.HeldRotation : DefaultHeldRotation(type);
                    held.SetPositionAndRotation(anchor + body * offset, body * Quaternion.Euler(euler));
                }
            }
            if (_shownHeld != held)
            {
                if (_shownHeld) _shownHeld.gameObject.SetActive(false);
                if (held) held.gameObject.SetActive(true);
                _shownHeld = held;
            }

            // 퀵슬롯에 넣어 둔 도구(손에 든 칸은 빼고)
            _keys.Clear();
            for (int i = 0; i < Quickbar.Count; i++)
            {
                var slot = _inventory.GetSlot(i);
                if (slot.Empty || i == _quickbar.Selected || _keys.Contains(slot.Type)) continue;
                ItemHeldModels.Entry entry = null;
                data?.TryGet(slot.Type, out entry);
                var place = entry != null ? entry.Stow : DefaultStow(slot.Type);
                if (place == ItemHeldModels.StowPlace.None || slot.Type == ResourceType.Bow) continue;
                var model = Model(_stowModels, slot.Type, data);
                Vector3 offset = entry != null ? entry.StowPosition : Vector3.zero;
                Vector3 euler = entry != null && entry.StowRotation != Vector3.zero ? entry.StowRotation : DefaultStowRotation(place);
                model.SetPositionAndRotation(StowAnchor(place, body) + body * offset, body * Quaternion.Euler(euler));
                _keys.Add(slot.Type);
            }
            foreach (var shown in _shownStow)
                if (!_keys.Contains(shown) && _stowModels.TryGetValue(shown, out var hide) && hide) hide.gameObject.SetActive(false);
            _shownStow.Clear();
            foreach (var key in _keys)
            {
                _stowModels[key].gameObject.SetActive(true);
                _shownStow.Add(key);
            }
        }

        // 사냥 쪽(IslandField)이 이미 손에 그리는 것.
        private static bool DrawnElsewhereInHand(ResourceType type) =>
            type == ResourceType.Bow || type == ResourceType.Torch || type == ResourceType.Spear || type == ResourceType.FishingRod;

        // ---- 기본 자리 (ItemHeldModels에 없는 아이템). 몸 방향 기준: 앞 +z, 위 +y, 오른쪽 +x.

        private static readonly Vector3 DefaultHeldPosition = new Vector3(0, 0, .03f);

        // 도구는 손잡이를 쥐고 앞으로 조금 기울여 세운다. 다른 것은 그대로.
        private static Vector3 DefaultHeldRotation(ResourceType type) => IsTool(type) ? new Vector3(30, 0, 0) : Vector3.zero;

        private static ItemHeldModels.StowPlace DefaultStow(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.StoneAxe: return ItemHeldModels.StowPlace.BackRight;
                case ResourceType.StonePickaxe: return ItemHeldModels.StowPlace.BackLeft;
                case ResourceType.StoneHammer: return ItemHeldModels.StowPlace.HipRight;
                // 돌 창은 길어서 등에 비스듬히 멘다.
                case ResourceType.Spear: return ItemHeldModels.StowPlace.BackLeft;
                // 낚시대도 길어서 창과 반대쪽 등에 비스듬히 멘다.
                case ResourceType.FishingRod: return ItemHeldModels.StowPlace.BackRight;
                default: return ItemHeldModels.StowPlace.None;
            }
        }

        // 등은 머리가 어깨 위로 비스듬히, 허리는 머리가 아래로 늘어지게.
        private static Vector3 DefaultStowRotation(ItemHeldModels.StowPlace place)
        {
            switch (place)
            {
                case ItemHeldModels.StowPlace.BackRight: return new Vector3(0, 0, -25);
                case ItemHeldModels.StowPlace.BackLeft: return new Vector3(0, 0, 25);
                case ItemHeldModels.StowPlace.BackCenter: return new Vector3(-90, 0, 0);
                case ItemHeldModels.StowPlace.HipRight: return new Vector3(10, 0, 165);
                default: return new Vector3(10, 0, -165);
            }
        }

        private Vector3 StowAnchor(ItemHeldModels.StowPlace place, Quaternion body)
        {
            var root = transform.position;
            var chest = _chest != null ? _chest.position : root + Vector3.up * 1.3f;
            var hips = _hips != null ? _hips.position : root + Vector3.up * .95f;
            switch (place)
            {
                case ItemHeldModels.StowPlace.BackRight: return chest + body * new Vector3(.07f, -.05f, -.2f);
                case ItemHeldModels.StowPlace.BackLeft: return chest + body * new Vector3(-.07f, -.05f, -.2f);
                case ItemHeldModels.StowPlace.BackCenter: return chest + body * new Vector3(0, -.08f, -.24f);
                case ItemHeldModels.StowPlace.HipRight: return hips + body * new Vector3(.2f, .05f, 0);
                default: return hips + body * new Vector3(-.2f, .05f, 0);
            }
        }

        private static bool IsTool(ResourceType type) =>
            type == ResourceType.StoneAxe || type == ResourceType.StonePickaxe || type == ResourceType.StoneHammer
            || type == ResourceType.Spear || type == ResourceType.FishingRod;

        // ---- 뼈 찾기

        private void FindBones()
        {
            _nextFind = Time.time + RefindSeconds;
            var animator = GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman)
            {
                _rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                _leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                _chest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
                if (_chest == null) _chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                if (_chest == null) _chest = animator.GetBoneTransform(HumanBodyBones.Spine);
                _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                return;
            }
            // Humanoid가 아니면 이름으로 찾는다(지금 생존자 모델 뼈 이름: RightHand, LeftHand, Spine2, Hips 등).
            _rightHand = _leftHand = _chest = _hips = null;
            foreach (var t in GetComponentsInChildren<Transform>())
            {
                string n = t.name;
                if (_rightHand == null && n.EndsWith("RightHand")) _rightHand = t;
                else if (_leftHand == null && n.EndsWith("LeftHand")) _leftHand = t;
                else if (_hips == null && n.EndsWith("Hips")) _hips = t;
                else if (n.EndsWith("Spine2") || n.EndsWith("Chest") || (_chest == null && n.EndsWith("Spine1"))) _chest = t;
            }
        }

        // ---- 모델 만들기

        private Transform Model(Dictionary<ResourceType, Transform> cache, ResourceType type, ItemHeldModels data)
        {
            if (cache.TryGetValue(type, out var made) && made) return made;
            ItemHeldModels.Entry entry = null;
            data?.TryGet(type, out entry);
            Transform model;
            if (entry != null && entry.Prefab != null)
            {
                model = Instantiate(entry.Prefab).transform;
                // 손에 드는 모양일 뿐이라 부딪힘은 끈다.
                foreach (var collider in model.GetComponentsInChildren<Collider>()) collider.enabled = false;
            }
            else model = Placeholder(type);
            model.name = "Held " + type;
            model.SetParent(transform, true);
            model.localScale = Vector3.one * (entry != null && entry.Scale > 0 ? entry.Scale : 1f);
            model.gameObject.SetActive(false);
            cache[type] = model;
            return model;
        }

        // 임시 도형: 도구는 막대(손잡이) + 머리, 그 밖에는 그 아이템 색의 작은 상자. 손에 쥐는 곳이 원점, 위가 +y.
        private static Transform Placeholder(ResourceType type)
        {
            var root = new GameObject("Placeholder").transform;
            var color = ItemColors.Of(type);
            switch (type)
            {
                case ResourceType.StoneAxe:
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, .12f, 0), new Vector3(.035f, .22f, .035f), Handle);
                    Part(root, PrimitiveType.Cube, new Vector3(.05f, .31f, 0), new Vector3(.15f, .09f, .03f), color);
                    break;
                case ResourceType.StonePickaxe:
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, .12f, 0), new Vector3(.035f, .22f, .035f), Handle);
                    Part(root, PrimitiveType.Cube, new Vector3(0, .32f, 0), new Vector3(.28f, .04f, .04f), color);
                    break;
                case ResourceType.StoneHammer:
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, .1f, 0), new Vector3(.035f, .18f, .035f), Handle);
                    Part(root, PrimitiveType.Cube, new Vector3(0, .27f, 0), new Vector3(.12f, .08f, .08f), color);
                    break;
                case ResourceType.Spear:
                    // 1.5m 나무 자루 끝에 돌 촉. 가운데쯤을 쥔다.
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, .1f, 0), new Vector3(.03f, .75f, .03f), Handle);
                    Part(root, PrimitiveType.Cube, new Vector3(0, .92f, 0), new Vector3(.05f, .14f, .02f), color);
                    break;
                case ResourceType.FishingRod:
                    // 2m 남짓한 가는 나무 대. 손잡이 끝 가까이를 쥔다.
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, .85f, 0), new Vector3(.025f, 1.05f, .025f), Handle);
                    break;
                default:
                    Part(root, PrimitiveType.Cube, new Vector3(0, .04f, 0), Vector3.one * .12f, color);
                    break;
            }
            return root;
        }

        private static Transform Part(Transform parent, PrimitiveType shape, Vector3 position, Vector3 scale, Color color)
        {
            var part = GameObject.CreatePrimitive(shape);
            Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            part.GetComponent<Renderer>().material.color = color;
            return part.transform;
        }
    }
}
