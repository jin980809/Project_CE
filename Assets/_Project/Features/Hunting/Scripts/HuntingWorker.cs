using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 사냥 생존자가 건설·나무 베기·재료 줍기를 하게 하는 작업자. 생존자 오브젝트(IslandField의 Player)에 붙입니다.
    /// 망치·도끼 동작이 아직 없어서 동작 중에는 대상 쪽을 보고 멈춰 서기만 합니다.
    /// 사냥과 건설·재료가 같은 키(E 줍기, F 손질·건설)를 쓰므로, 사냥이 그 키를 쓰려는 동안에는 IsBusy로 양보받습니다.
    /// </summary>
    public sealed class HuntingWorker : MonoBehaviour, IConstructionWorker, IGatherWorker
    {
        [SerializeField] private IslandField _field;
        // 재료를 줍는 동안 멈춰 있는 시간(초). 줍기 동작이 생기면 그 길이에 맞춥니다.
        [SerializeField, Min(.1f)] private float _pickupDuration = .8f;
        private bool _building;
        private bool _chopping;
        private float _pickupUntil;

        public Transform WorkerTransform => transform;
        private bool PickingUp => Time.time < _pickupUntil;
        // 위급(기어 다님)이거나 응급 처치 중이거나 죽어 있으면 건설하지 않습니다.
        bool IConstructionWorker.IsBusy => _chopping || PickingUp || (_field != null && (_field.WantsUseKey || _field.Crawling || _field.Treating || _field.IsDead));
        bool IGatherWorker.IsBusy => _building || _chopping || PickingUp || (_field != null && (_field.WantsPickUpKey || _field.Treating || _field.IsDead));

        private void Awake()
        {
            if (_field == null) _field = FindFirstObjectByType<IslandField>();
            if (_field == null) Debug.LogError("[HuntingWorker] IslandField를 찾지 못했습니다.", this);
        }

        private void Update()
        {
            // 줍기가 끝나면 다시 움직일 수 있게 풉니다.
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
            RefreshLock();
        }

        public void StopConstruction()
        {
            _building = false;
            RefreshLock();
        }

        public void BeginChop(Vector3 lookAt)
        {
            Face(lookAt);
            _chopping = true;
            RefreshLock();
        }

        public void StopChop()
        {
            _chopping = false;
            RefreshLock();
        }

        public float PlayPickup(Vector3 lookAt)
        {
            Face(lookAt);
            _pickupUntil = Time.time + _pickupDuration;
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
            if (_field != null) _field.MovementLocked = _building || _chopping || PickingUp;
        }

        private void OnDisable()
        {
            _pickupUntil = 0f;
            _building = _chopping = false;
            RefreshLock();
        }
    }
}
