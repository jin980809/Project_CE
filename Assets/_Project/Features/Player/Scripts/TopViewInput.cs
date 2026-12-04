using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Player
{
    // 탑뷰 조작 입력을 한곳에서 읽는다. 프로젝트는 새 Input System만 켜져 있어서(activeInputHandler 1)
    // 예전 Input 클래스를 쓰면 Play 중 예외가 난다. 그래서 장치(Keyboard/Mouse)를 직접 읽는다.
    // 나중에 팀 Input Actions로 옮길 때 이 파일만 바꾸면 된다.
    public static class TopViewInput
    {
        // WASD와 화살표: x = 좌우(-1, 0, 1), y = 앞뒤(-1, 0, 1).
        public static Vector2 Move
        {
            get
            {
                var k = Keyboard.current;
                if (k == null) return Vector2.zero;
                float x = (k.dKey.isPressed || k.rightArrowKey.isPressed ? 1 : 0) - (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1 : 0);
                float y = (k.wKey.isPressed || k.upArrowKey.isPressed ? 1 : 0) - (k.sKey.isPressed || k.downArrowKey.isPressed ? 1 : 0);
                return new Vector2(x, y);
            }
        }

        public static bool Run => Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;

        // 이번 프레임 마우스 좌우 이동량(픽셀). 커서가 잠겨 있을 때만 회전에 쓴다.
        public static float MouseDeltaX => Mouse.current != null ? Mouse.current.delta.ReadValue().x : 0f;

        public static bool ReleaseCursorPressed => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        public static bool ClickPressed => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
    }
}
