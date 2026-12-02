using UnityEngine;

namespace ProjectCE.Features.Player
{
    /// <summary>
    /// 고정 각도 쿼터뷰 카메라. 대상을 부드럽게 따라갑니다. (테스트용, 회전·줌 없음)
    /// </summary>
    public class QuarterViewCamera : MonoBehaviour
    {
        [SerializeField] private Transform _target;
        [SerializeField] private float _yaw = 45f;
        [SerializeField] private float _pitch = 40f;
        [SerializeField] private float _distance = 14f;
        [SerializeField] private float _lookHeight = 1.0f;
        [SerializeField] private float _smoothTime = 0.15f;

        private Vector3 _velocity;

        public Transform Target
        {
            get => _target;
            set => _target = value;
        }

        private void LateUpdate()
        {
            if (_target == null) return;
            Vector3 desired = CalculatePosition();
            transform.position = Vector3.SmoothDamp(transform.position, desired, ref _velocity, _smoothTime);
            transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }

        /// <summary>에디터에서 카메라 초기 위치를 맞출 때도 씁니다.</summary>
        public void SnapToTarget()
        {
            if (_target == null) return;
            transform.SetPositionAndRotation(CalculatePosition(), Quaternion.Euler(_pitch, _yaw, 0f));
        }

        private Vector3 CalculatePosition()
        {
            Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 focus = _target.position + Vector3.up * _lookHeight;
            return focus - rot * Vector3.forward * _distance;
        }
    }
}
