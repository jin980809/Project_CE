using UnityEngine;

namespace ProjectCE.Features.Player
{
    // 탑뷰 이동.
    // - 마우스 좌우: 바라보는 방향(Heading)을 돌린다. 카메라도 이 방향을 따라 돈다.
    // - W: Heading 쪽으로 직진.
    // - A/D(대각 포함): 몸을 그 방향으로 돌린 뒤 몸 앞쪽으로 직진한다. 옆걸음(스트레이프)은 하지 않는다.
    //   몸이 다 돌기 전에는 덜 나아가게 해서 "돌고 나서 직진"하는 느낌을 준다.
    // - S만: Heading을 바라본 채 뒷걸음.
    // - 키를 떼면 몸은 다시 Heading 쪽으로 돌아온다.
    [RequireComponent(typeof(CharacterController))]
    public class TopViewMover : MonoBehaviour
    {
        [Header("이동")]
        [SerializeField] private float _walkSpeed = 4f;
        [SerializeField] private float _runSpeed = 7f;
        [SerializeField] private float _backwardSpeed = 2.5f;
        [Tooltip("초당 몸 회전 각도")]
        [SerializeField] private float _turnSpeed = 720f;
        [SerializeField] private float _gravity = 20f;

        [Header("마우스")]
        [Tooltip("마우스 1픽셀당 회전 각도")]
        [SerializeField] private float _mouseSensitivity = 0.15f;

        private CharacterController _controller;
        private float _heading;
        private float _verticalSpeed;

        // 카메라가 따라 도는 각도(도, 월드 Y축 기준).
        public float Heading => _heading;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _heading = transform.eulerAngles.y;
        }

        private void OnEnable() => LockCursor(true);
        private void OnDisable() => LockCursor(false);

        private void Update()
        {
            UpdateCursor();

            if (Cursor.lockState == CursorLockMode.Locked)
                _heading = Mathf.Repeat(_heading + TopViewInput.MouseDeltaX * _mouseSensitivity, 360f);

            Vector2 input = TopViewInput.Move;
            Quaternion headingRot = Quaternion.Euler(0f, _heading, 0f);
            Vector3 horizontal = Vector3.zero;

            if (input.x == 0f && input.y < 0f)
            {
                // 뒷걸음: 몸은 앞을 본 채로 뒤로만 간다.
                TurnToward(headingRot);
                horizontal = headingRot * Vector3.back * _backwardSpeed;
            }
            else if (input != Vector2.zero)
            {
                Vector3 wish = headingRot * new Vector3(input.x, 0f, input.y).normalized;
                Quaternion target = Quaternion.LookRotation(wish, Vector3.up);
                TurnToward(target);

                // 몸 앞쪽으로만 나아간다. 아직 덜 돌았으면 그만큼 느리게(90도 이상 어긋나면 제자리 회전).
                float facing = Mathf.Clamp01(Vector3.Dot(transform.forward, wish));
                float speed = TopViewInput.Run ? _runSpeed : _walkSpeed;
                horizontal = transform.forward * (speed * facing);
            }
            else
            {
                TurnToward(headingRot);
            }

            if (_controller.isGrounded && _verticalSpeed < 0f)
                _verticalSpeed = -2f; // 경사에서 바닥에 붙어 있게 살짝 누른다
            _verticalSpeed -= _gravity * Time.deltaTime;

            _controller.Move((horizontal + Vector3.up * _verticalSpeed) * Time.deltaTime);
        }

        private void TurnToward(Quaternion target)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, _turnSpeed * Time.deltaTime);
        }

        // 마우스로 계속 돌리려면 커서를 잠가야 한다. Esc로 풀고, 게임 화면을 클릭하면 다시 잠근다.
        private void UpdateCursor()
        {
            if (TopViewInput.ReleaseCursorPressed) LockCursor(false);
            else if (Cursor.lockState != CursorLockMode.Locked && TopViewInput.ClickPressed) LockCursor(true);
        }

        private static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
