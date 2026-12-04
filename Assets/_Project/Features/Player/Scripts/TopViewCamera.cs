using UnityEngine;

namespace ProjectCE.Features.Player
{
    // 위에서 내려다보는 카메라. 플레이어의 Heading(마우스로 돌린 방향)을 따라 돌고,
    // A/D로 몸만 돌 때는 따라 돌지 않는다(화면이 흔들리지 않게).
    public class TopViewCamera : MonoBehaviour
    {
        [SerializeField] private TopViewMover _target;
        [Tooltip("내려다보는 각도. 90이면 바로 위")]
        [SerializeField, Range(30f, 90f)] private float _pitch = 65f;
        [SerializeField] private float _distance = 14f;
        [Tooltip("플레이어 발에서 이만큼 위를 본다")]
        [SerializeField] private float _lookHeight = 1f;
        [Tooltip("위치를 따라가는 부드러움. 0이면 바로 붙는다")]
        [SerializeField] private float _followSmoothTime = 0.08f;

        private Vector3 _focus;
        private Vector3 _focusVelocity;

        public void SetTarget(TopViewMover target) => _target = target;

        private void Start()
        {
            if (_target != null) _focus = _target.transform.position;
        }

        // 플레이어가 Update에서 움직인 뒤에 따라간다.
        private void LateUpdate()
        {
            if (_target == null) return;

            _focus = Vector3.SmoothDamp(_focus, _target.transform.position, ref _focusVelocity, _followSmoothTime);
            // 회전은 바로 따라가야 마우스 반응이 굼뜨지 않다.
            Quaternion rot = Quaternion.Euler(_pitch, _target.Heading, 0f);
            Vector3 lookAt = _focus + Vector3.up * _lookHeight;
            transform.SetPositionAndRotation(lookAt - rot * Vector3.forward * _distance, rot);
        }
    }
}
