using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 자원 채집(C-01, 기획서 8-2·8-3).
    /// - 좌클릭으로 가까운 채집물을 캔다. 나무는 돌도끼, 바위는 돌곡괭이를 손에 들어야 하고(ResourceNode.RequiredTool) 좌클릭을 누르고 있는 동안 캔다.
    ///   돌무더기·풀·천처럼 손으로 집는 것은 한 번 눌러 줍는 동작을 한다.
    /// - 캔 재료는 바로 가방에 들어가지 않고 바닥에 떨어진다(GroundItem). 가방에 넣는 일은 GroundItemPicker(줍기, I-05)가 한다.
    ///   인벤토리 합의서(docs/INVENTORY_INTERFACE.md 4장)대로 채집은 "바닥에 떨구기"까지만 맡는다.
    /// </summary>
    [RequireComponent(typeof(GroundItemPicker))]
    public class ResourceGatherer : MonoBehaviour
    {
        [SerializeField] private MonoBehaviour _inventoryBehaviour;
        [SerializeField] private MonoBehaviour _workerBehaviour;
        [SerializeField, Min(.3f)] private float _range = 1.2f;
        // 줍기 동작에서 손이 바닥에 닿는 시점(동작 길이 대비)에 재료가 떨어집니다.
        [SerializeField, Range(0, 1)] private float _pickupMoment = .45f;
        // 처음 섬에 왔을 때 받는 돌도끼(기획서: 첫 보급 상자의 돌도끼). 곡괭이·망치는 맨손 제작으로 만든다.
        // 죽으면 가방과 함께 잃는다.
        [SerializeField] private bool _starterAxe = true;
        private IResourceStore _inventory;
        private IGatherWorker _worker;
        private GroundItemPicker _picker;
        private Quickbar _quickbar;
        private ResourceNode _nearby;
        private ResourceNode _chopping;
        private ResourceNode _pickingUp;
        private float _pickupAt;
        private string _message;
        private float _messageUntil;

        public ResourceNode Nearby => _nearby;
        public ResourceNode Chopping => _chopping;

        public string Prompt
        {
            get
            {
                if (Time.unscaledTime < _messageUntil) return _message;
                var picked = _picker != null ? _picker.Message : null;
                if (picked != null) return picked;
                if (_chopping != null) return ChopVerb(_chopping) + " 중  ·  좌클릭에서 손을 떼면 멈춥니다";
                if (_pickingUp != null || _nearby == null) return null;
                if (_nearby.RequiresChop) return HasTool(_nearby) ? "좌클릭 길게 " + ChopVerb(_nearby) : NeedTool(_nearby);
                return "좌클릭 " + ResourceTypeNames.Korean(_nearby.Type) + " 줍기";
            }
        }

        private void Awake()
        {
            _inventory = _inventoryBehaviour as IResourceStore;
            _worker = _workerBehaviour as IGatherWorker;
            _picker = GetComponent<GroundItemPicker>();
            if (_picker == null) _picker = gameObject.AddComponent<GroundItemPicker>();
            if (_inventory == null || _worker == null)
            {
                Debug.LogError("[ResourceGatherer] 인벤토리·작업자 연결을 확인하세요.", this);
                enabled = false;
                return;
            }
            _picker.Init(_inventory, _worker);
        }

        private void Start()
        {
            if (_starterAxe && _inventory != null && _inventory.Get(ResourceType.StoneAxe) == 0) _inventory.Add(ResourceType.StoneAxe, 1);
        }

        private void Update()
        {
            var mouse = Mouse.current;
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
            _nearby = clickFree && !_worker.IsBusy ? FindNearby() : null;
            if (_nearby == null || !mouse.leftButton.wasPressedThisFrame) return;
            if (_nearby.RequiresChop)
            {
                if (!HasTool(_nearby))
                {
                    ShowMessage(NeedTool(_nearby));
                    return;
                }
                _chopping = _nearby;
                _worker.BeginChop(_nearby.transform.position);
            }
            else
            {
                _pickingUp = _nearby;
                _pickupAt = Time.time + _worker.PlayPickup(_nearby.transform.position) * _pickupMoment;
            }
            _nearby = null;
        }

        /// <summary>가방의 한 칸을 통째로 앞쪽 바닥에 버립니다. 버리기는 GroundItemPicker가 맡고, 가방 창이 예전처럼 부를 수 있게 남겨 둡니다.</summary>
        public void DropSlot(PlayerInventory inventory, int index) => _picker.DropSlot(inventory, index);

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

        // 퀵슬롯이 있으면 그 도구를 손에 들어야 하고, 없는 씬(예전 Player)에서는 가방에 있으면 된다.
        private bool HasTool(ResourceNode node)
        {
            var tool = node.RequiredTool;
            if (_quickbar == null) _quickbar = GetComponent<Quickbar>();
            if (_quickbar == null) return _inventory.Get(tool) > 0;
            return _quickbar.TryGetHeld(out var held) && held == tool;
        }

        // "1번 키로 돌도끼를 들어야 …" / "돌도끼가 있어야 …"
        private string NeedTool(ResourceNode node)
        {
            var tool = node.RequiredTool;
            string toolName = ResourceTypeNames.Korean(tool);
            if (_inventory.Get(tool) > 0 && _quickbar != null)
                for (int i = 0; i < Quickbar.Count; i++)
                    if (_quickbar.SlotType(i) == tool) return (i + 1) + "번 키로 " + toolName + "를 들어야 " + ChopVerb(node) + "를 할 수 있어요";
            return toolName + "가 있어야 " + ChopVerb(node) + "를 할 수 있어요 (맨손 제작)";
        }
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
