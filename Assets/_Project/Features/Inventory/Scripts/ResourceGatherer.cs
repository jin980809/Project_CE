using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// E로 가까운 재료를 얻습니다. 나무는 E를 누르고 있는 동안 도끼질하고, 돌·천은 한 번 눌러 줍습니다.
    /// </summary>
    public class ResourceGatherer : MonoBehaviour
    {
        [SerializeField] private MonoBehaviour _inventoryBehaviour;
        [SerializeField] private MonoBehaviour _workerBehaviour;
        [SerializeField, Min(.3f)] private float _range = 1.2f;
        // 줍기 동작에서 손이 바닥에 닿는 시점(동작 길이 대비)에 재료를 얻습니다.
        [SerializeField, Range(0, 1)] private float _pickupMoment = .45f;
        private IResourceStore _inventory;
        private IGatherWorker _worker;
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
                if (_chopping != null) return "나무 베는 중  ·  E에서 손을 떼면 멈춥니다";
                if (_pickingUp != null || _nearby == null) return null;
                string name = ResourceTypeNames.Korean(_nearby.Type);
                return _nearby.RequiresChop ? "E 길게 눌러 나무 베기" : "E " + name + " 줍기";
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

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (_pickingUp != null)
            {
                if (Time.time < _pickupAt) return;
                Collect(_pickingUp);
                _pickingUp = null;
                return;
            }

            if (_chopping != null)
            {
                if (!keyboard.eKey.isPressed || !_chopping.Available)
                {
                    StopChop();
                    return;
                }
                if (!_chopping.AdvanceChop(Time.deltaTime)) return;
                var tree = _chopping;
                StopChop();
                Collect(tree);
                return;
            }

            _nearby = _worker.IsBusy ? null : FindNearby();
            if (_nearby == null || !keyboard.eKey.wasPressedThisFrame) return;
            if (_nearby.RequiresChop)
            {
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

        private void Collect(ResourceNode node)
        {
            int amount = node.Harvest();
            if (amount <= 0) return;
            _inventory.Add(node.Type, amount);
            ShowMessage(ResourceTypeNames.Korean(node.Type) + " +" + amount);
        }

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
