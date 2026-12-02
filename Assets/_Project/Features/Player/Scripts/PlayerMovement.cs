using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Player
{
    /// <summary>
    /// 테스트용 오프라인 플레이어 이동. 쿼터뷰 카메라 기준으로 WASD/스틱 이동, Shift로 달리기.
    /// 네트워크는 아직 붙이지 않았으므로 MonoBehaviour로 둡니다.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMovement : MonoBehaviour
    {
        private static readonly int SpeedHash = Animator.StringToHash("Speed");

        [Header("Input")]
        [SerializeField] private InputActionReference _moveAction;
        [SerializeField] private InputActionReference _sprintAction;

        [Header("Movement")]
        // 애니메이션 보폭에 맞춘 속도(m/s). 바꾸면 발 미끄러짐이 생기므로 블렌드 트리 임계값도 같이 조정합니다.
        [SerializeField] private float _walkSpeed = 1.2f;
        [SerializeField] private float _runSpeed = 3.3f;
        [SerializeField] private float _acceleration = 6f;
        [SerializeField] private float _turnSpeed = 480f;
        [SerializeField] private float _gravity = -20f;

        [Header("References")]
        [SerializeField] private Animator _animator;
        [SerializeField] private Transform _cameraTransform;

        private CharacterController _controller;
        private float _currentSpeed;
        private float _verticalVelocity;
        private bool _movementLocked;

        public void SetMovementLocked(bool locked)
        {
            _movementLocked = locked;
            if (!locked) return;
            _currentSpeed = 0f;
            if (_animator != null) _animator.SetFloat(SpeedHash, 0f);
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (_animator == null) _animator = GetComponentInChildren<Animator>();
            if (_cameraTransform == null && Camera.main != null) _cameraTransform = Camera.main.transform;
        }

        private void OnEnable()
        {
            _moveAction?.action.Enable();
            _sprintAction?.action.Enable();
        }

        private void OnDisable()
        {
            _moveAction?.action.Disable();
            _sprintAction?.action.Disable();
        }

        private void Update()
        {
            Vector2 input = !_movementLocked && _moveAction != null ? _moveAction.action.ReadValue<Vector2>() : Vector2.zero;
            bool sprint = !_movementLocked && _sprintAction != null && _sprintAction.action.IsPressed();

            // 카메라의 수평 방향 기준으로 입력을 돌려야 쿼터뷰에서 '위'가 화면 위쪽이 됩니다.
            Vector3 forward = Vector3.forward;
            Vector3 right = Vector3.right;
            if (_cameraTransform != null)
            {
                forward = Vector3.ProjectOnPlane(_cameraTransform.forward, Vector3.up).normalized;
                right = Vector3.Cross(Vector3.up, forward);
            }

            Vector3 moveDir = forward * input.y + right * input.x;
            float inputMagnitude = Mathf.Clamp01(moveDir.magnitude);
            if (inputMagnitude > 0.01f) moveDir /= Mathf.Max(moveDir.magnitude, 1f);

            float targetSpeed = inputMagnitude < 0.01f ? 0f : (sprint ? _runSpeed : _walkSpeed) * inputMagnitude;
            _currentSpeed = Mathf.MoveTowards(_currentSpeed, targetSpeed, _acceleration * Time.deltaTime);

            if (inputMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(new Vector3(moveDir.x, 0f, moveDir.z));
                transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, _turnSpeed * Time.deltaTime);
            }

            if (_controller.isGrounded && _verticalVelocity < 0f) _verticalVelocity = -2f;
            _verticalVelocity += _gravity * Time.deltaTime;

            Vector3 velocity = transform.forward * _currentSpeed + Vector3.up * _verticalVelocity;
            _controller.Move(velocity * Time.deltaTime);

            if (_animator != null)
            {
                // 가감속은 이동에서 처리하므로 애니메이션을 다시 지연시키지 않습니다.
                // 실제 수평 속도를 써야 벽에 막혔을 때도 달리는 동작이 남지 않습니다.
                Vector3 horizontalVelocity = Vector3.ProjectOnPlane(_controller.velocity, Vector3.up);
                float animationSpeed = Mathf.Min(horizontalVelocity.magnitude, _currentSpeed);
                _animator.SetFloat(SpeedHash, animationSpeed < 0.01f ? 0f : animationSpeed);
            }
        }
    }
}
