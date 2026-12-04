using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Player
{
    /// <summary>
    /// 고정 각도 쿼터뷰 카메라. 대상을 부드럽게 따라갑니다. 회전은 없고, 켜면 마우스 휠로 줌합니다.
    /// 로스트아크·디아블로 같은 시점은 Yaw 0(북쪽이 화면 위), Pitch 50~55, 좁은 FOV로 맞춥니다.
    /// </summary>
    public class QuarterViewCamera : MonoBehaviour
    {
        [SerializeField] private Transform _target;
        [SerializeField] private float _yaw = 45f;
        [SerializeField] private float _pitch = 40f;
        [SerializeField] private float _distance = 14f;
        [SerializeField] private float _lookHeight = 1.0f;
        [SerializeField] private float _smoothTime = 0.15f;
        [Tooltip("0이면 카메라 FOV를 바꾸지 않습니다")]
        [SerializeField, Range(0f, 90f)] private float _fieldOfView;

        [Header("휠 줌")]
        [SerializeField] private bool _wheelZoom;
        [SerializeField] private float _minDistance = 10f;
        [SerializeField] private float _maxDistance = 30f;
        [SerializeField] private float _zoomStep = 2f;
        [SerializeField] private float _zoomSmoothTime = 0.12f;

        private Vector3 _velocity;
        private float _targetDistance;
        private float _distanceVelocity;

        public Transform Target
        {
            get => _target;
            set => _target = value;
        }

        private void Awake()
        {
            _targetDistance = _distance;
            if (_fieldOfView > 0f && TryGetComponent(out Camera cam)) cam.fieldOfView = _fieldOfView;
        }

        private void LateUpdate()
        {
            if (_target == null) return;
            UpdateZoom();
            Vector3 desired = CalculatePosition();
            transform.position = Vector3.SmoothDamp(transform.position, desired, ref _velocity, _smoothTime);
            transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }

        /// <summary>에디터에서 카메라 초기 위치를 맞출 때도 씁니다.</summary>
        public void SnapToTarget()
        {
            if (_target == null) return;
            _velocity = Vector3.zero;
            transform.SetPositionAndRotation(CalculatePosition(), Quaternion.Euler(_pitch, _yaw, 0f));
        }

        private void UpdateZoom()
        {
            if (!_wheelZoom) return;
            var mouse = Mouse.current;
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                    _targetDistance = Mathf.Clamp(_targetDistance - Mathf.Sign(scroll) * _zoomStep, _minDistance, _maxDistance);
            }
            _distance = Mathf.SmoothDamp(_distance, _targetDistance, ref _distanceVelocity, _zoomSmoothTime);
        }

        private Vector3 CalculatePosition()
        {
            Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 focus = _target.position + Vector3.up * _lookHeight;
            return focus - rot * Vector3.forward * _distance;
        }
    }
}
