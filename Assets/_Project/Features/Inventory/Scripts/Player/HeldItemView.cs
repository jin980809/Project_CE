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
    public class HeldItemView : MonoBehaviour, IHungTools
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
        // 모델 원점(손잡이)에서 위쪽 끝까지(m). 휘두를 때 도구 끝이 어디인지 사냥 쪽에 알린다.
        private readonly Dictionary<Transform, float> _tops = new Dictionary<Transform, float>();
        private readonly HashSet<ResourceType> _shownStow = new HashSet<ResourceType>();
        private readonly List<ResourceType> _keys = new List<ResourceType>();
        private Transform _shownHeld;

        // 다른 사람 아바타: 받은 값으로 그린다.
        private bool _remote;
        private bool _remoteHas;
        private ResourceType _remoteHeld;
        private ulong _remoteStow;
        // 내 생존자: 자리마다 골라 건 도구(종류 비트), 손에 보이는 것, 도구마다 마지막으로 든 차례(0이면 든 적 없음).
        private ulong _hung;
        private ResourceType? _inHand;
        private readonly int[] _heldTurns = new int[64];
        private int _turn;
        private readonly Dictionary<int, ResourceType> _hooks = new Dictionary<int, ResourceType>();
        private readonly List<Mesh> _madeMeshes = new List<Mesh>();
        private SurvivorPack _pack;
        private bool _remoteChop;
        private bool _remoteSwing;
        private float _remoteSlide;
        private bool _remoteClimb;
        private HuntingWorker _worker;

        /// <summary>다른 사람 아바타용: 손에 보이는 것(없으면 null)과 배낭·허리에 걸린 종류(ResourceType 번호 비트).</summary>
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

        /// <summary>지금 배낭·허리에 걸려 보이는 도구(종류 비트). 다른 사람에게도 이 값을 보내 같은 도구가 보이게 한다.</summary>
        public ulong Hung => _hung;

        /// <summary>손에 보이는 것. 넣고 꺼내는 동안은 실제로 든 것보다 조금 늦게 바뀐다.</summary>
        public ResourceType? InHand => _inHand;

        public bool Hangs(ResourceType type) => (int)type < 64 && (_hung & (1UL << (int)type)) != 0;

        public bool InQuickbar(ResourceType type)
        {
            for (int i = 0; _inventory != null && i < Quickbar.Count; i++)
            {
                var slot = _inventory.GetSlot(i);
                if (!slot.Empty && slot.Type == type) return true;
            }
            return false;
        }

        // 자리마다 하나만 건다(12-23): 마지막에 든 것, 아직 든 적이 없으면 퀵슬롯 번호가 앞선 것. 손에 든 도구의 자리는 비워 둔다.
        private void PickHung(ItemHeldModels data)
        {
            if (_worker == null || !_worker.TryGetShownTool(out var shown))
                shown = _quickbar.TryGetHeld(out var type) ? type : (ResourceType?)null;
            if (shown != _inHand)
            {
                _inHand = shown;
                if (shown is ResourceType taken && (int)taken < 64) _heldTurns[(int)taken] = ++_turn;
            }
            int emptied = _inHand is ResourceType inHand ? HookOf(inHand, data) : 0;
            _hooks.Clear();
            for (int i = 0; i < Quickbar.Count; i++)
            {
                var slot = _inventory.GetSlot(i);
                if (slot.Empty || (int)slot.Type >= 64) continue;
                int hook = HookOf(slot.Type, data);
                if (hook == 0 || hook == emptied) continue;
                if (!_hooks.TryGetValue(hook, out var before) || _heldTurns[(int)slot.Type] > _heldTurns[(int)before]) _hooks[hook] = slot.Type;
            }
            _hung = 0;
            foreach (var tool in _hooks.Values) _hung |= 1UL << (int)tool;
        }

        // 도구가 걸리는 자리 번호. 걸지 않는 물건은 0. 배낭 자리(PackHooks)가 먼저고, 허리는 예전 자리(StowPlace)를 그대로 쓴다.
        private static int HookOf(ResourceType type, ItemHeldModels data)
        {
            var hook = PackHooks.Of(type);
            if (hook != PackHooks.Hook.None) return (int)hook;
            var place = PlaceOf(type, data, out _);
            return place == ItemHeldModels.StowPlace.None ? 0 : 10 + (int)place;
        }

        private static ItemHeldModels.StowPlace PlaceOf(ResourceType type, ItemHeldModels data, out ItemHeldModels.Entry entry)
        {
            entry = null;
            data?.TryGet(type, out entry);
            return entry != null ? entry.Stow : DefaultStow(type);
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
            foreach (var mesh in _madeMeshes) Destroy(mesh);
            _centers.Clear();
            _tops.Clear();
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
            if (!_remote)
            {
                if (_worker == null) _worker = GetComponentInParent<HuntingWorker>();
                PickHung(data);
                type = _inHand ?? default;
            }
            // 사다리에서는 두 손으로 가로대를 잡으므로 든 것을 보이지 않는다.
            bool climbing = _remote ? _remoteClimb : _worker != null && _worker.HandsOnLadder;
            if (!climbing && (_remote ? _remoteHas : _inHand.HasValue))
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
                    if (Crops.IsCaughtAnimal(type) && _leftHand != null && _rightHand != null)
                    {
                        // 잡은 동물은 두 팔로 안는다(12-31, SurvivorMotion.Carrying). 두 손 사이에 옆으로 누여 품에 올린다.
                        var across = body * Quaternion.Euler(0, 90, 0);
                        var arms = (_leftHand.position + _rightHand.position) * .5f + body * InArms;
                        held.SetPositionAndRotation(_centers.TryGetValue(held, out var belly) ? arms - across * belly : arms, across);
                    }
                    else if (found && entry != null && entry.Hangs) held.SetPositionAndRotation(grip + body * entry.HeldPosition, body * Quaternion.Euler(entry.HeldRotation));
                    else if (found)
                    {
                        // 자리는 손가락 뼈로 잰 주먹 안을 매 프레임 따라간다(어떤 애니메이션에서도 손에 쥔 채로 움직임).
                        // 도구는 손잡이 축을 손가락에 맞추고, 나머지도 손 회전을 따른다.
                        Vector3 handOffset = entry != null ? entry.HandOffset : Vector3.zero;
                        // 괭이 모델은 날이 손가락 반대쪽으로 나 있어, 휘두를 때 날이 땅을 보게 자루를 반 바퀴 돌려 쥔다.
                        var tune = Quaternion.Euler(entry != null ? entry.HandRotation : type == ResourceType.Hoe ? new Vector3(0, 180, 0) : Vector3.zero);
                        var rotation = handle
                            ? fist * tune
                            : fist * Quaternion.Euler(entry != null ? entry.HeldRotation : Vector3.zero) * tune;
                        var position = grip + rotation * handOffset;
                        // 두 손으로 휘두르는 동안은 왼손이 쥘 자리가 생기게 손잡이를 아래로 민다.
                        if (swinging) position -= fist * Vector3.up * (_remote ? _remoteSlide : _worker.ToolSlide);
                        // 손잡이가 없는 것(고기·나무·붕대 등)은 원점이 모양 끝이라 그대로 두면 손에서 떨어져 보인다. 모양 한가운데를 주먹에 맞춘다.
                        if (!handle && _centers.TryGetValue(held, out var middle)) position -= rotation * middle;
                        held.SetPositionAndRotation(position, rotation);
                        if (swinging && !_remote && _tops.TryGetValue(held, out float top))
                            _worker.SetWeaponLine(grip, position + rotation * Vector3.up * top);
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

            // 배낭·허리에 거는 도구. 누워서 배낭을 숨기면 같이 숨긴다.
            _keys.Clear();
            if (_pack == null) _pack = SurvivorPack.Of(transform);
            ulong stow = _pack != null && _pack.Hidden ? 0 : _remote ? _remoteStow : _hung;
            for (int t = 0; stow >> t != 0 && t < 64; t++)
                if ((stow & (1UL << t)) != 0) Stow((ResourceType)t, data, body);
            foreach (var shown in _shownStow)
                if (!_keys.Contains(shown) && _stowModels.TryGetValue(shown, out var hide) && hide) hide.gameObject.SetActive(false);
            _shownStow.Clear();
            foreach (var key in _keys)
            {
                _stowModels[key].gameObject.SetActive(true);
                _shownStow.Add(key);
            }
        }

        // 도구 하나를 배낭이나 허리에 붙인다.
        private void Stow(ResourceType type, ItemHeldModels data, Quaternion body)
        {
            var place = PlaceOf(type, data, out var entry);
            if (type == ResourceType.Bow) return;
            if (_pack != null && PackHooks.TryGet(type, out var point, out var turn))
            {
                var hung = Model(_stowModels, type, data);
                _pack.Place(point, turn, out var middle, out var facing);
                hung.SetPositionAndRotation(_centers.TryGetValue(hung, out var half) ? middle - facing * half : middle, facing);
                _keys.Add(type);
                return;
            }
            if (place == ItemHeldModels.StowPlace.None) return;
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
        // 안은 동물의 한가운데가 두 손 가운데보다 위·앞으로 나오는 거리(m). 팔 위에 얹힌 것처럼 보인다.
        private static readonly Vector3 InArms = new Vector3(0, .1f, .04f);

        // 도구는 손잡이를 쥐고 앞으로 조금 기울여 세운다. 다른 것은 그대로.
        private static Vector3 DefaultHeldRotation(ResourceType type) => IsTool(type) ? new Vector3(30, 0, 0) : Vector3.zero;

        private static ItemHeldModels.StowPlace DefaultStow(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.StoneAxe: return ItemHeldModels.StowPlace.BackRight;
                case ResourceType.StonePickaxe: return ItemHeldModels.StowPlace.BackLeft;
                // 돌 창은 길어서 등에 비스듬히 멘다.
                case ResourceType.Spear: return ItemHeldModels.StowPlace.BackLeft;
                // 낚시대도 길어서 창과 반대쪽 등에 비스듬히 멘다.
                case ResourceType.FishingRod: return ItemHeldModels.StowPlace.BackRight;
                // 삽도 길어서 등에 비스듬히 멘다(곡괭이·창과 같은 쪽. 모델이 생기면 자리를 다시 본다).
                case ResourceType.Shovel:
                case ResourceType.Hoe: return ItemHeldModels.StowPlace.BackLeft;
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
            ResourceTypeNames.IsAxe(type) || type == ResourceType.StonePickaxe
            || type == ResourceType.Spear || type == ResourceType.FishingRod || type == ResourceType.Shovel || type == ResourceType.Hoe || ResourceTypeNames.IsKnife(type);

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
                ItemHeldModels.Dress(visual.gameObject, type);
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
            else if (GroundItemLook.FarmModel(type) is GameObject farm) model = Instantiate(farm).transform;
            else model = Placeholder(type);
            model.name = "Held " + type;
            model.SetParent(transform, true);
            model.localScale = Vector3.one * (entry != null && entry.Scale > 0 ? entry.Scale : 1f);
            if (type == ResourceType.FishingRod && cache == _stowModels) HideLine(model);
            _centers[model] = Center(model, out float top);
            _tops[model] = top;
            model.gameObject.SetActive(false);
            cache[type] = model;
            return model;
        }

        // 등에 멘 낚싯대는 줄·찌·바늘을 숨긴다(12-23). 한 메시에 재질로만 나뉘어 있어 그 재질의 면을 뺀 메시로 바꾼다.
        private void HideLine(Transform rod)
        {
            foreach (var filter in rod.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null || !filter.TryGetComponent<MeshRenderer>(out var renderer)) continue;
                var materials = renderer.sharedMaterials;
                Mesh bare = null;
                for (int i = 0; i < materials.Length && i < filter.sharedMesh.subMeshCount; i++)
                {
                    if (materials[i] == null || !(materials[i].name is "Twine" or "Float" or "Flint")) continue;
                    if (!filter.sharedMesh.isReadable) return;
                    if (bare == null) _madeMeshes.Add(bare = Instantiate(filter.sharedMesh));
                    bare.SetTriangles(System.Array.Empty<int>(), i);
                }
                if (bare != null) filter.sharedMesh = bare;
            }
        }

        // 회전 0일 때 모델 원점에서 모든 렌더러를 합친 상자 한가운데까지와 위쪽 끝까지(top)(크기 배율 포함). 켜져 있을 때 재야 한다.
        private static Vector3 Center(Transform model, out float top)
        {
            top = 0;
            var renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return Vector3.zero;
            model.rotation = Quaternion.identity;
            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            top = bounds.max.y - model.position.y;
            return bounds.center - model.position;
        }

        // 임시 도형: 도구는 막대(손잡이) + 머리, 그 밖에는 그 아이템 색의 작은 상자. 손에 쥐는 곳이 원점, 위가 +y.
        private static Transform Placeholder(ResourceType type)
        {
            var root = new GameObject("Placeholder").transform;
            var color = ItemColors.Of(type);
            if (Crops.IsCaughtAnimal(type) && Animal(root, type)) return root;
            switch (type)
            {
                case ResourceType.Lasso:
                    // 둥글게 감은 줄.
                    for (int i = 0; i < 12; i++)
                    {
                        var turn = Quaternion.Euler(0, 0, i * 30);
                        Part(root, PrimitiveType.Cube, turn * Vector3.right * .13f + Vector3.down * .1f, new Vector3(.03f, .075f, .04f), color).localRotation = turn;
                    }
                    break;
                case ResourceType.StoneAxe:
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, .12f, 0), new Vector3(.035f, .22f, .035f), Handle);
                    Part(root, PrimitiveType.Cube, new Vector3(.05f, .31f, 0), new Vector3(.15f, .09f, .03f), color);
                    break;
                case ResourceType.StonePickaxe:
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, .12f, 0), new Vector3(.035f, .22f, .035f), Handle);
                    Part(root, PrimitiveType.Cube, new Vector3(0, .32f, 0), new Vector3(.28f, .04f, .04f), color);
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
                case ResourceType.Hoe:
                    // 나무 자루 끝에 옆으로 꺾인 돌 날(모델이 생기기 전 임시 모양). 자루 가운데쯤을 쥔다.
                    Part(root, PrimitiveType.Cylinder, new Vector3(0, .35f, 0), new Vector3(.035f, .55f, .035f), Handle);
                    Part(root, PrimitiveType.Cube, new Vector3(.12f, .88f, 0), new Vector3(.24f, .03f, .16f), color);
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

        // 잡은 동물(12-29)은 품에 들어올 크기로 줄인 그 동물 모습이다. 사슴은 토끼·닭보다 커 보이게 덜 줄인다. 만들 수 없으면 false.
        private static bool Animal(Transform root, ResourceType type)
        {
            float most = type == ResourceType.CaughtDeer ? .95f : .55f;
            var figure = Livestock.Yard?.Figure(type);
            if (figure == null) return false;
            foreach (var collider in figure.GetComponentsInChildren<Collider>()) collider.enabled = false;
            figure.transform.SetParent(root, false);
            var bounds = new Bounds(root.position, Vector3.zero);
            foreach (var renderer in figure.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(renderer.bounds);
            float longest = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            if (longest > most) figure.transform.localScale *= most / longest;
            return true;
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
