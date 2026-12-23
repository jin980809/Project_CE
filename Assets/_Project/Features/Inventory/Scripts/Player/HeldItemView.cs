using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 퀵슬롯으로 손에 든 아이템과, 퀵슬롯에 넣어 둔 도구(손에 안 든 것)를 몸에 붙여 보여 준다(12-08).
    /// - 모델·자리는 ItemHeldModels(Resources)에서 읽고, 없는 아이템은 아래 기본 자리와 임시 도형(막대+머리, 작은 상자)을 쓴다.
    /// - 모델·애니메이션은 곧 통째로 바뀌므로 Humanoid 뼈(손·가슴·엉덩이)를 찾아 붙이고, 뼈가 사라지면 다시 찾는다.
    ///   가져온 뼈대가 100배 크기일 수 있어 뼈의 자식으로 두지 않고 매 프레임 자리만 옮긴다(사냥 쪽 횃불·칼과 같은 방식).
    ///   자리와 회전은 몸 방향 기준이라 뼈 축이 모델마다 달라도 같게 보인다. 애니메이션은 건드리지 않는다.
    /// - 활·횃불·돌 창·낚시대(손)는 사냥 쪽(SurvivorGear)이 따로 그리므로 여기서는 그리지 않는다(횃불·화살은 사냥 쪽도 ItemHeldModels 모델을 쓴다).
    /// - 새 모델(Inventory/Art/HeldItems)은 원점이 손잡이, 위가 +y, 1단위 = 1m라 손에는 원점을 그대로 붙이고 등에는 한가운데를 맞춘다.
    /// - 로컬 멀티(12-08): 다른 사람 아바타에도 이 컴포넌트를 붙이고 <see cref="SetRemote"/>로 받은 값(든 것, 퀵슬롯 도구)을 넣는다.
    ///   그때는 퀵슬롯·가방 없이 그 값으로 같은 모델·자리를 그린다.
    /// </summary>
    // 사냥 쪽(IslandField·Archer)이 LateUpdate에서 팔 자세(도구 휘두르기 등)를 얹은 뒤에 손 자리를 읽어야 해서 늦게 돈다(12-11).
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public class HeldItemView : MonoBehaviour
    {
        // 뼈를 다시 찾는 간격(초). 모델을 바꿔 끼웠을 때 따라가려고 둔다.
        private const float RefindSeconds = 1f;
        private static readonly Color Handle = new Color(.42f, .29f, .17f);

        private Quickbar _quickbar;
        private PlayerInventory _inventory;
        private Transform _rightHand, _leftHand, _chest, _hips;
        private Animator _animator;
        private float _nextFind;
        private readonly Dictionary<ResourceType, Transform> _heldModels = new Dictionary<ResourceType, Transform>();
        private readonly Dictionary<ResourceType, Transform> _stowModels = new Dictionary<ResourceType, Transform>();
        // 모델 원점에서 모양 한가운데까지(모델 회전 0 기준). 등에 멜 때 한가운데를 등에 맞추려고 둔다.
        private readonly Dictionary<Transform, Vector3> _centers = new Dictionary<Transform, Vector3>();
        private readonly HashSet<ResourceType> _shownStow = new HashSet<ResourceType>();
        private readonly List<ResourceType> _keys = new List<ResourceType>();
        private Transform _shownHeld;

        // 다른 사람 아바타: 받은 값으로 그린다.
        private bool _remote;
        private bool _remoteHas;
        private ResourceType _remoteHeld;
        private ulong _remoteStow;
        private bool _remoteChop;
        private bool _remoteSwing;
        private float _remoteSlide;
        private bool _remoteClimb;
        private HuntingWorker _worker;

        /// <summary>다른 사람 아바타용: 손에 든 것(없으면 null)과 퀵슬롯에 넣어 둔 종류(ResourceType 번호 비트).</summary>
        public void SetRemote(ResourceType? held, ulong stowMask, bool chopping = false, bool swinging = false, bool climbing = false, float slide = 0f)
        {
            _remoteClimb = climbing;
            _remoteSwing = swinging;
            _remoteSlide = slide;
            _remote = true;
            _remoteHas = held.HasValue;
            _remoteHeld = held ?? default;
            _remoteStow = stowMask;
            _remoteChop = chopping;
        }

        /// <summary>내 퀵슬롯 상태를 보낼 값으로 바꾼다(손에 든 칸은 빼고 퀵슬롯에 있는 종류 비트).</summary>
        public static ulong StowMaskOf(Quickbar quickbar, PlayerInventory inventory)
        {
            ulong mask = 0;
            if (quickbar == null || inventory == null) return mask;
            for (int i = 0; i < Quickbar.Count; i++)
            {
                var slot = inventory.GetSlot(i);
                if (slot.Empty || i == quickbar.Selected || (int)slot.Type >= 64) continue;
                mask |= 1UL << (int)slot.Type;
            }
            return mask;
        }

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
            _centers.Clear();
        }

        private void LateUpdate()
        {
            if (!_remote) Refresh();
        }

        /// <summary>든 것·도구를 지금 뼈 자리에 붙인다. 다른 사람 아바타는 자세를 정한 뒤 NetworkSurvivor가 부른다(한 프레임 늦지 않게).</summary>
        public void Refresh()
        {
            if (!_remote && (_quickbar == null || _inventory == null)) return;
            if ((_rightHand == null || _chest == null) && Time.time >= _nextFind) FindBones();
            var body = Quaternion.Euler(0, transform.eulerAngles.y, 0);
            var data = ItemHeldModels.Load();

            // 손에 든 것
            Transform held = null;
            ResourceType type = _remoteHeld;
            if (!_remote && _worker == null) _worker = GetComponentInParent<HuntingWorker>();
            // 사다리에서는 두 손으로 가로대를 잡으므로 든 것을 보이지 않는다.
            bool climbing = _remote ? _remoteClimb : _worker != null && _worker.HandsOnLadder;
            if (!climbing && (_remote ? _remoteHas : _quickbar.TryGetHeld(out type)))
            {
                if (!DrawnElsewhereInHand(type))
                {
                    held = Model(_heldModels, type, data);
                    ItemHeldModels.Entry entry = null;
                    data?.TryGet(type, out entry);
                    bool left = (entry != null ? entry.HeldHand : ItemHeldModels.Hand.Right) == ItemHeldModels.Hand.Left;
                    bool handle = HeldByHandle(type);
                    bool axe = ResourceTypeNames.IsAxe(type);
                    Vector3 grip;
                    Quaternion fist;
                    bool chopping = axe && (_remote ? _remoteChop : _worker != null && _worker.IsPlayingChop);
                    // 좌클릭으로 내려찍는 중(12-11)에는 도끼를 몸 기준 각도로 고정하지 않고 손가락 방향을 그대로 따라가게 한다.
                    // 고정해 두면 팔은 머리 위로 올라가는데 도끼는 허리 앞에 비스듬히 남아 있었다.
                    bool swinging = handle && (_remote ? _remoteSwing : _worker != null && _worker.IsSwingingTool);
                    bool found = handle && !chopping
                        ? HandGrip.TryGetHandle(_animator, !left, body * Vector3.forward, out grip, out fist, stabilize: axe && !swinging, swinging: swinging)
                        : HandGrip.TryGet(_animator, !left, out grip, out fist);
                    if (found)
                    {
                        // 자리는 손가락 뼈로 잰 주먹 안을 매 프레임 따라간다(어떤 애니메이션에서도 손에 쥔 채로 움직임).
                        // 도구는 손잡이 축을 손가락에 맞추고, 나머지도 손 회전을 따른다.
                        Vector3 handOffset = entry != null ? entry.HandOffset : Vector3.zero;
                        var tune = Quaternion.Euler(entry != null ? entry.HandRotation : Vector3.zero);
                        var rotation = handle
                            ? fist * tune
                            : fist * Quaternion.Euler(entry != null ? entry.HeldRotation : Vector3.zero) * tune;
                        var position = grip + rotation * handOffset;
                        // 두 손으로 휘두르는 동안은 왼손이 쥘 자리가 생기게 손잡이를 아래로 민다.
                        if (swinging) position -= fist * Vector3.up * (_remote ? _remoteSlide : _worker.ToolSlide);
                        // 손잡이가 없는 것(고기·나무·붕대 등)은 원점이 모양 끝이라 그대로 두면 손에서 떨어져 보인다. 모양 한가운데를 주먹에 맞춘다.
                        if (!handle && _centers.TryGetValue(held, out var middle)) position -= rotation * middle;
                        held.SetPositionAndRotation(position, rotation);
                    }
                    else
                    {
                        // 손가락 뼈가 없는 모델: 예전처럼 손 뼈 위치 + 몸 방향.
                        var hand = left ? _leftHand : _rightHand;
                        var anchor = hand != null ? hand.position : transform.position + body * new Vector3(.25f, 1f, .2f);
                        Vector3 offset = entry != null ? entry.HeldPosition : DefaultHeldPosition;
                        Vector3 euler = entry != null ? entry.HeldRotation : DefaultHeldRotation(type);
                        held.SetPositionAndRotation(anchor + body * offset, body * Quaternion.Euler(euler));
                    }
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
            if (_remote)
            {
                for (int t = 0; t < 64; t++)
                    if ((_remoteStow & (1UL << t)) != 0) Stow((ResourceType)t, data, body);
            }
            else
            {
                for (int i = 0; i < Quickbar.Count; i++)
                {
                    var slot = _inventory.GetSlot(i);
                    if (slot.Empty || i == _quickbar.Selected) continue;
                    Stow(slot.Type, data, body);
                }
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

        // 퀵슬롯에 넣어 둔 도구 하나를 몸에 붙인다(같은 종류는 한 번만).
        private void Stow(ResourceType type, ItemHeldModels data, Quaternion body)
        {
            if (_keys.Contains(type)) return;
            ItemHeldModels.Entry entry = null;
            data?.TryGet(type, out entry);
            var place = entry != null ? entry.Stow : DefaultStow(type);
            if (place == ItemHeldModels.StowPlace.None || type == ResourceType.Bow) return;
            var model = Model(_stowModels, type, data);
            Vector3 offset = entry != null ? entry.StowPosition : Vector3.zero;
            Vector3 euler = entry != null && entry.StowRotation != Vector3.zero ? entry.StowRotation : DefaultStowRotation(place);
            var rotation = body * Quaternion.Euler(euler) * StowTwist(place);
            var position = StowAnchor(place, body) + body * offset;
            // 새 모델은 원점이 손잡이(쥐는 곳)라 길이가 제각각이다. 등에 멜 때는 모양 한가운데를 등에 맞춰
            // 긴 도구가 머리 위로 솟거나 엉덩이 밑으로 처지지 않게 한다. 허리는 손잡이를 허리띠에 거는 모양이라 그대로.
            if (IsBack(place) && _centers.TryGetValue(model, out var center)) position -= rotation * center;
            model.SetPositionAndRotation(position, rotation);
            _keys.Add(type);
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
                // 삽도 길어서 등에 비스듬히 멘다(곡괭이·창과 같은 쪽. 모델이 생기면 자리를 다시 본다).
                case ResourceType.Shovel: return ItemHeldModels.StowPlace.BackLeft;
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

        // 손잡이 모델은 날이 +x(옆)라, 그대로 매면 등 오른쪽 도끼날이 어깨 밖으로, 허리 도구 머리가 허벅지 안팎으로 튀어나온다.
        // 등 오른쪽은 날이 몸 가운데를 보게 돌리고, 허리는 날·머리가 다리 옆면을 따라 뒤를 보게 돌린다(넓은 면이 다리에 붙음).
        private static Quaternion StowTwist(ItemHeldModels.StowPlace place)
        {
            switch (place)
            {
                case ItemHeldModels.StowPlace.BackRight: return Quaternion.Euler(0, 180, 0);
                case ItemHeldModels.StowPlace.HipRight:
                case ItemHeldModels.StowPlace.HipLeft: return Quaternion.Euler(0, 90, 0);
                default: return Quaternion.identity;
            }
        }

        private Vector3 StowAnchor(ItemHeldModels.StowPlace place, Quaternion body)
        {
            var root = transform.position;
            var chest = _chest != null ? _chest.position : root + Vector3.up * 1.3f;
            var hips = _hips != null ? _hips.position : root + Vector3.up * .95f;
            switch (place)
            {
                // 등은 모양 한가운데를 맞추므로 어깨뼈 아래쪽(가슴 뼈보다 조금 아래)에 둬야 머리가 어깨 위로 솟지 않는다.
                case ItemHeldModels.StowPlace.BackRight: return chest + body * new Vector3(.07f, -.16f, -.2f);
                case ItemHeldModels.StowPlace.BackLeft: return chest + body * new Vector3(-.07f, -.16f, -.2f);
                case ItemHeldModels.StowPlace.BackCenter: return chest + body * new Vector3(0, -.08f, -.24f);
                case ItemHeldModels.StowPlace.HipRight: return hips + body * new Vector3(.2f, .05f, 0);
                default: return hips + body * new Vector3(-.2f, .05f, 0);
            }
        }

        private static bool IsBack(ItemHeldModels.StowPlace place) =>
            place == ItemHeldModels.StowPlace.BackRight || place == ItemHeldModels.StowPlace.BackLeft
            || place == ItemHeldModels.StowPlace.BackCenter;

        // 손잡이를 쥐는 것: HandGrip.TryGetHandle로 방향을 정한다.
        private static bool HeldByHandle(ResourceType type) => IsTool(type) || type == ResourceType.Torch;

        private static bool IsTool(ResourceType type) =>
            ResourceTypeNames.IsAxe(type) || type == ResourceType.StonePickaxe || type == ResourceType.StoneHammer
            || type == ResourceType.Spear || type == ResourceType.FishingRod || type == ResourceType.Shovel || type == ResourceType.StoneKnife;

        // ---- 뼈 찾기

        private void FindBones()
        {
            _nextFind = Time.time + RefindSeconds;
            var animator = GetComponentInChildren<Animator>();
            _animator = animator;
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
                var visual = Instantiate(entry.Prefab).transform;
                CharacterDresser.DressItem(visual.gameObject, type);
                // 손에 드는 모양일 뿐이라 부딪힘은 끈다.
                foreach (var collider in visual.GetComponentsInChildren<Collider>()) collider.enabled = false;
                if (HeldByHandle(type))
                {
                    // 손잡이로 쥐는 것은 빈 부모로 감싸 "원점 = 손잡이, 머리 = +y"로 세운다(손·등·허리 자리가 모두 이 규칙을 따름).
                    model = new GameObject().transform;
                    visual.SetParent(model, false);
                    visual.localRotation = ItemHeldModels.UprightFix(visual) * visual.localRotation;
                }
                else model = visual;
            }
            else model = Placeholder(type);
            model.name = "Held " + type;
            model.SetParent(transform, true);
            model.localScale = Vector3.one * (entry != null && entry.Scale > 0 ? entry.Scale : 1f);
            _centers[model] = Center(model);
            model.gameObject.SetActive(false);
            cache[type] = model;
            return model;
        }

        // 회전 0일 때 모델 원점에서 모든 렌더러를 합친 상자 한가운데까지(크기 배율 포함). 켜져 있을 때 재야 한다.
        private static Vector3 Center(Transform model)
        {
            var renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return Vector3.zero;
            model.rotation = Quaternion.identity;
            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds.center - model.position;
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
                case ResourceType.Shovel:
                    // 1.1m 나무 자루 끝에 넓적한 돌 날(모델이 생기기 전 임시 모양). 자루 가운데쯤을 쥔다.
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, .35f, 0), new Vector3(.035f, .55f, .035f), Handle);
                    Part(root, PrimitiveType.Cube, new Vector3(0, 1.0f, 0), new Vector3(.2f, .26f, .025f), color);
                    break;
                case ResourceType.Soil:
                    // 한 줌 쥔 흙덩이.
                    Part(root, PrimitiveType.Sphere, new Vector3(0, .05f, 0), new Vector3(.17f, .13f, .15f), color);
                    Part(root, PrimitiveType.Sphere, new Vector3(.05f, .08f, .02f), new Vector3(.09f, .08f, .09f), color * .85f);
                    break;
                default:
                    Part(root, PrimitiveType.Cube, new Vector3(0, .04f, 0), Vector3.one * .12f, color);
                    break;
            }
            return root;
        }

        private static Transform Part(Transform parent, PrimitiveType shape, Vector3 position, Vector3 scale, Color color)
        {
            var part = RuntimeMaterials.CreatePrimitive(shape);
            Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            part.GetComponent<Renderer>().material.color = color;
            return part.transform;
        }
    }
}
