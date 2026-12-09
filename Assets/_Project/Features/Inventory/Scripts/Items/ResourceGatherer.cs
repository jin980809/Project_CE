using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 채집과 줍기(기획서 5장, 12/1 확정).
    /// - 나무는 돌도끼, 바위는 돌곡괭이를 손에 들고(퀵슬롯) 좌클릭을 누르고 있는 동안 캔다(아이템 상호작용 = 들고 좌클릭).
    /// - 돌무더기·풀·천처럼 손으로 집는 것은 E로 줍는다(환경 상호작용 = E, 12-08). 보관 상자가 가까우면 E는 상자에 양보한다.
    /// - 캔 재료는 바로 가방에 들어가지 않고 바닥에 떨어진다(GroundItem).
    /// - 반경 2m 안의 바닥 재료는 자동으로 주워 가방에 넣는다. 가방이 가득 차면 바닥에 남는다.
    ///   내가 가방에서 버린 것은 3초 동안 나에게만 자동 줍기가 안 된다.
    /// </summary>
    public class ResourceGatherer : MonoBehaviour
    {
        [SerializeField] private MonoBehaviour _inventoryBehaviour;
        [SerializeField] private MonoBehaviour _workerBehaviour;
        [SerializeField, Min(.3f)] private float _range = 1.2f;
        // 줍기 동작에서 손이 바닥에 닿는 시점(동작 길이 대비)에 재료가 떨어집니다.
        [SerializeField, Range(0, 1)] private float _pickupMoment = .45f;
        [SerializeField, Min(.5f)] private float _autoPickupRadius = 2f;
        [SerializeField, Min(0)] private float _dropBlockSeconds = 3f;
        // 처음 섬에 왔을 때 받는 돌도끼(기획서: 첫 보급 상자의 돌도끼). 곡괭이·망치는 맨손 제작으로 만든다.
        // 죽으면 가방과 함께 잃는다.
        [SerializeField] private bool _starterAxe = true;
        private IResourceStore _inventory;
        private IGatherWorker _worker;
        private Quickbar _quickbar;
        private ResourceNode _nearby;
        private ResourceNode _chopping;
        private ResourceNode _pickingUp;
        private float _pickupAt;
        private string _message;
        private float _messageUntil;
        private float _fullWarnAt;
        // 잠깐 사이에 주운 것을 "나무 +3"처럼 묶어서 보여 줍니다.
        private ResourceType _gainType;
        private int _gainAmount;

        public ResourceNode Nearby => _nearby;
        public ResourceNode Chopping => _chopping;

        public string Prompt
        {
            get
            {
                if (Time.unscaledTime < _messageUntil) return _message;
                if (_chopping != null) return ChopVerb(_chopping) + " 중  ·  좌클릭에서 손을 떼면 멈춥니다";
                if (_pickingUp != null || _nearby == null) return null;
                if (_nearby.RequiresChop) return HasTool(_nearby) ? "[좌클릭 길게] " + ChopVerb(_nearby) : NeedTool(_nearby);
                return "[E] " + ResourceTypeNames.Korean(_nearby.Type) + " 줍기";
            }
        }

        private void Awake()
        {
            _inventory = _inventoryBehaviour as IResourceStore;
            _worker = _workerBehaviour as IGatherWorker;
            if (_inventory == null || _worker == null)
            {
                Debug.LogError("[ResourceGatherer] 인벤토리·작업자 연결을 확인하세요.", this);
                enabled = false;
            }
        }

        private void Start()
        {
            if (_starterAxe && _inventory != null && _inventory.Get(ResourceType.StoneAxe) == 0) _inventory.Add(ResourceType.StoneAxe, 1);
        }

        private void Update()
        {
            // 죽어 있는 동안은 줍지 않는다(죽은 자리에 쏟은 가방을 그 자리에서 바로 다시 줍지 않게).
            if (!(_worker is ICraftWorker crafter && crafter.IsDown)) AutoPickup();
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            if (mouse == null) return;

            if (_pickingUp != null)
            {
                if (Time.time < _pickupAt) return;
                DropFrom(_pickingUp);
                _pickingUp = null;
                return;
            }

            if (_chopping != null)
            {
                if (!mouse.leftButton.isPressed || !_chopping.Available || PlayerFocus.LeftClickTaken || PlayerFocus.CancelWorkRequested)
                {
                    StopChop();
                    return;
                }
                if (!_chopping.AdvanceChop(Time.deltaTime)) return;
                var node = _chopping;
                StopChop();
                DropFrom(node);
                return;
            }

            // 건설 모드이거나 가방 창이 열려 있으면 좌클릭은 그쪽 것입니다.
            bool clickFree = !PlayerFocus.LeftClickTaken && !PlayerFocus.CursorWanted;
            // 연료통을 두 손으로 들고 있으면 캐거나 줍지 않는다(안내도 띄우지 않음).
            _nearby = clickFree && !_worker.IsBusy && !PlayerFocus.FuelCanHeld ? FindNearby() : null;
            if (_nearby == null) return;
            if (_nearby.RequiresChop)
            {
                if (!mouse.leftButton.wasPressedThisFrame) return;
                if (!HasTool(_nearby))
                {
                    // 음식·붕대 같은 다른 것을 들고 좌클릭한 것은 그쪽 일이라 알리지 않는다.
                    if (HandsFreeOrTool()) ShowMessage(NeedTool(_nearby));
                    return;
                }
                _chopping = _nearby;
                _worker.BeginChop(_nearby.ChopTarget(transform.position));
            }
            else
            {
                if (keyboard == null || !keyboard.eKey.wasPressedThisFrame || StorageChest.Nearest(transform.position) != null) return;
                // 연료통을 줍거나 들고 있는 중이면 E는 그쪽 것이다(두 손이 차 있음).
                if (PlayerFocus.InteractTaken) return;
                // 사냥감 줍기·손질·모닥불이 E를 쓰려는 중이면 양보한다(IConstructionWorker.IsBusy에 들어 있음).
                if (GetComponent<IConstructionWorker>() is IConstructionWorker user && user.IsBusy) return;
                _pickingUp = _nearby;
                _pickupAt = Time.time + _worker.PlayPickup(_nearby.transform.position) * _pickupMoment;
            }
            _nearby = null;
        }

        /// <summary>가방의 한 칸을 앞쪽 바닥에 버립니다(amount가 0 이하이면 통째로). 3초 동안은 내가 다시 줍지 않습니다.</summary>
        public void DropSlot(PlayerInventory inventory, int index, int amount = 0)
        {
            var slot = inventory.GetSlot(index);
            if (slot.Empty) return;
            var forward = transform.forward;
            var at = transform.position + forward * .5f + Vector3.up;
            var velocity = forward * 2.2f + Vector3.up * 2;
            // 멀티: 방장에게 허락을 받는다(B6). 방장이 아이템을 만들어 모두에게 보내고, 허락되면 그때 내 가방에서 빠진다.
            int wanted = amount <= 0 || amount >= slot.Count ? slot.Count : amount;
            if (HostAuthority.HostAuthorityClient.RequestDrop(index, wanted, at, velocity, this, _dropBlockSeconds,
                    (type, count) => ShowMessage(ResourceTypeNames.Korean(type) + " " + count + "개를 버렸어요")))
                return;

            if (amount <= 0 || amount >= slot.Count) slot = inventory.TakeSlot(index);
            else slot.Count = inventory.TakeFrom(index, amount);
            if (slot.Count <= 0) return;
            GroundItem.Spawn(slot.Type, slot.Count, at, velocity, this, _dropBlockSeconds);
            ShowMessage(ResourceTypeNames.Korean(slot.Type) + " " + slot.Count + "개를 버렸어요");
        }

        // 다 캔 채집물의 재료를 하나씩 주변 바닥으로 튀어나오게 합니다. 주로 플레이어 쪽으로 떨어집니다.
        private void DropFrom(ResourceNode node)
        {
            int amount = node.Harvest();
            if (amount <= 0) return;
            var center = node.transform.position;
            var toPlayer = transform.position - center;
            toPlayer.y = 0;
            float baseAngle = toPlayer.sqrMagnitude > .01f ? Mathf.Atan2(toPlayer.x, toPlayer.z) * Mathf.Rad2Deg : Random.Range(0f, 360f);
            float height = node.RequiresChop ? 1.2f : .4f;
            for (int i = 0; i < amount; i++)
            {
                var dir = Quaternion.Euler(0, baseAngle + Random.Range(-70f, 70f), 0) * Vector3.forward;
                var at = center + dir * (node.InteractRadius + .15f) + Vector3.up * height;
                GroundItem.Spawn(node.Type, 1, at, dir * Random.Range(1.2f, 2.4f) + Vector3.up * Random.Range(2f, 3.2f));
            }
        }

        // 반경 안의 바닥 재료를 끌어당기고, 도착한 것을 가방에 넣습니다.
        private void AutoPickup()
        {
            var items = GroundItem.All;
            Vector3 position = transform.position;
            float radiusSq = _autoPickupRadius * _autoPickupRadius;
            bool blockedByFull = false;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var item = items[i];
                if (item.Arrived)
                {
                    int added = _inventory.Add(item.Type, item.Amount);
                    if (added > 0) NoteGain(item.Type, added);
                    // 날아오는 사이 가방이 찼으면 남은 것을 발밑에 다시 떨어뜨립니다.
                    if (added < item.Amount)
                        GroundItem.Spawn(item.Type, item.Amount - added, position + Vector3.up, Vector3.up * 2);
                    Destroy(item.gameObject);
                    continue;
                }
                if (!item.Ready || item.BlockedFor(this)) continue;
                var delta = item.transform.position - position;
                if (Mathf.Abs(delta.y) > 2f || delta.x * delta.x + delta.z * delta.z > radiusSq) continue;
                // 통째로 들어가지 않으면 줍지 않고 바닥에 둡니다.
                if (_inventory.SpaceFor(item.Type) < item.Amount)
                {
                    blockedByFull = true;
                    continue;
                }
                // 멀티에서는 방장이 먼저 집은 사람을 정한다(허락이 오면 그때 날아옴).
                item.TryBeginPickup(transform);
            }
            if (blockedByFull && Time.unscaledTime >= _fullWarnAt)
            {
                _fullWarnAt = Time.unscaledTime + 3f;
                ShowMessage("가방이 가득 찼어요");
            }
        }

        private void NoteGain(ResourceType type, int amount)
        {
            if (Time.unscaledTime >= _messageUntil || type != _gainType) _gainAmount = 0;
            _gainType = type;
            _gainAmount += amount;
            ShowMessage(ResourceTypeNames.Korean(type) + " +" + _gainAmount);
        }

        private static ResourceType ToolFor(ResourceNode node) => node.Type == ResourceType.Wood ? ResourceType.StoneAxe : ResourceType.StonePickaxe;

        // 퀵슬롯이 있으면 그 도구를 손에 들어야 하고, 없는 씬(예전 Player)에서는 가방에 있으면 된다.
        private bool HasTool(ResourceNode node)
        {
            var tool = ToolFor(node);
            if (_quickbar == null) _quickbar = GetComponent<Quickbar>();
            if (_quickbar == null) return _inventory.Get(tool) > 0;
            return _quickbar.TryGetHeld(out var held) && held == tool;
        }

        // 맨손이거나 도구를 들고 있음(좌클릭이 채집 몫인지).
        private bool HandsFreeOrTool()
        {
            if (_quickbar == null) _quickbar = GetComponent<Quickbar>();
            return _quickbar == null || !_quickbar.TryGetHeld(out var held) || Quickbar.UsedByOthers(held);
        }

        // "1번 키로 돌도끼를 들어야 …" / "돌도끼를 퀵슬롯에 넣어 들어야 …" / "돌도끼가 있어야 …"
        private string NeedTool(ResourceNode node)
        {
            var tool = ToolFor(node);
            if (_inventory.Get(tool) > 0 && _quickbar != null)
            {
                for (int i = 0; i < Quickbar.Count; i++)
                    if (_quickbar.SlotType(i) == tool) return (i + 1) + "번 키로 " + ToolName(node) + "를 들어야 " + ChopVerb(node) + "를 할 수 있어요";
                return ToolName(node) + "를 퀵슬롯으로 옮겨 들어야 " + ChopVerb(node) + "를 할 수 있어요 (Tab 가방에서 드래그)";
            }
            return ToolName(node) + "가 있어야 " + ChopVerb(node) + "를 할 수 있어요 (맨손 제작)";
        }
        private static string ToolName(ResourceNode node) => node.Type == ResourceType.Wood ? "돌도끼" : "돌곡괭이";
        private static string ChopVerb(ResourceNode node) => node.Type == ResourceType.Wood ? "나무 베기" : "바위 캐기";

        private void StopChop()
        {
            _chopping = null;
            _worker.StopChop();
        }

        private ResourceNode FindNearby()
        {
            ResourceNode closest = null;
            float best = _range;
            Vector3 position = transform.position;
            foreach (var node in ResourceNode.All)
            {
                if (!node.Available || Mathf.Abs(node.transform.position.y - position.y) > 2f) continue;
                float distance = node.DistanceTo(position);
                if (distance > best) continue;
                best = distance;
                closest = node;
            }
            return closest;
        }

        private void ShowMessage(string message)
        {
            _message = message;
            _messageUntil = Time.unscaledTime + 1.5f;
        }

        private void OnDisable()
        {
            if (_chopping != null) StopChop();
            _pickingUp = null;
        }
    }
}
