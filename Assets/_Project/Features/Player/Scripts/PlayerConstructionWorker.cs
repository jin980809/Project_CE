using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Player
{
    /// <summary>
    /// 건설(망치질)·나무 베기(도끼질)·줍기 동작을 재생하고, 동작 중에는 이동을 막습니다.
    /// 건설·인벤토리 기능은 Core 인터페이스로만 이 컴포넌트를 씁니다.
    /// </summary>
    [RequireComponent(typeof(PlayerMovement))]
    public class PlayerConstructionWorker : MonoBehaviour, IConstructionWorker, IGatherWorker
    {
        private static readonly int BuildingHash = Animator.StringToHash("IsBuilding");
        private static readonly int ChoppingHash = Animator.StringToHash("IsChopping");
        private static readonly int PickupHash = Animator.StringToHash("Pickup");
        [SerializeField] private PlayerMovement _movement;
        [SerializeField] private Animator _animator;
        [SerializeField] private GameObject _hammer;
        [SerializeField] private GameObject _axe;
        // Pickup 클립 길이(30프레임)와 같게 둡니다.
        [SerializeField, Min(.1f)] private float _pickupDuration = 1f;
        private bool _building;
        private bool _chopping;
        private float _pickupUntil;

        public Transform WorkerTransform => transform;
        private bool PickingUp => Time.time < _pickupUntil;
        bool IConstructionWorker.IsBusy => _chopping || PickingUp;
        bool IGatherWorker.IsBusy => _building || _chopping || PickingUp;

        private void Awake()
        {
            if (_movement == null) _movement = GetComponent<PlayerMovement>();
            if (_animator == null) _animator = GetComponentInChildren<Animator>();
            if (_hammer != null) _hammer.SetActive(false);
            if (_axe != null) _axe.SetActive(false);
        }

        private void Update()
        {
            // 줍기 동작이 끝나면 다시 움직일 수 있게 풉니다.
            if (_pickupUntil > 0f && !PickingUp)
            {
                _pickupUntil = 0f;
                RefreshLock();
            }
        }

        public void BeginConstruction(Vector3 lookAt)
        {
            Face(lookAt);
            _building = true;
            _animator.SetBool(BuildingHash, true);
            if (_hammer != null) _hammer.SetActive(true);
            RefreshLock();
        }

        public void StopConstruction()
        {
            _building = false;
            if (_animator != null) _animator.SetBool(BuildingHash, false);
            if (_hammer != null) _hammer.SetActive(false);
            RefreshLock();
        }

        public void BeginChop(Vector3 lookAt)
        {
            Face(lookAt);
            _chopping = true;
            _animator.SetBool(ChoppingHash, true);
            if (_axe != null) _axe.SetActive(true);
            RefreshLock();
        }

        public void StopChop()
        {
            _chopping = false;
            if (_animator != null) _animator.SetBool(ChoppingHash, false);
            if (_axe != null) _axe.SetActive(false);
            RefreshLock();
        }

        public float PlayPickup(Vector3 lookAt)
        {
            Face(lookAt);
            _pickupUntil = Time.time + _pickupDuration;
            _animator.SetTrigger(PickupHash);
            RefreshLock();
            return _pickupDuration;
        }

        private void Face(Vector3 lookAt)
        {
            Vector3 direction = Vector3.ProjectOnPlane(lookAt - transform.position, Vector3.up);
            if (direction.sqrMagnitude > .001f) transform.rotation = Quaternion.LookRotation(direction);
        }

        private void RefreshLock()
        {
            if (_movement != null) _movement.SetMovementLocked(_building || _chopping || PickingUp);
        }

        private void OnDisable()
        {
            _pickupUntil = 0f;
            StopChop();
            StopConstruction();
        }
    }
}
