using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Hunting
{
    // 사냥 조작을 한곳에서 읽는다. 팀 프로젝트는 새 Input System만 켜져 있어서(activeInputHandler 1)
    // 예전 Input 클래스를 부르면 Play 중 예외가 나기 때문에, 장치(Keyboard/Mouse)를 직접 읽는다.
    // 키는 RabbitIsland와 같다. 나중에 팀 Input Actions로 옮길 때 이 파일만 바꾸면 된다.
    public static class HuntInput
    {
        // 예전 Input Manager의 "Mouse X/Y" 감도(0.1)와 같은 크기로 맞춘다.
        const float MouseSensitivity = .1f;

        static Keyboard Keys => Keyboard.current;
        static Mouse Pointer => Mouse.current;

        // WASD와 화살표: 예전 GetAxisRaw("Horizontal"/"Vertical")처럼 -1, 0, 1.
        public static Vector2 Move
        {
            get
            {
                var k = Keys;
                if (k == null) return Vector2.zero;
                float x = (k.dKey.isPressed || k.rightArrowKey.isPressed ? 1 : 0) - (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1 : 0);
                float y = (k.wKey.isPressed || k.upArrowKey.isPressed ? 1 : 0) - (k.sKey.isPressed || k.downArrowKey.isPressed ? 1 : 0);
                return new Vector2(x, y);
            }
        }

        public static bool Run => Keys != null && Keys.leftShiftKey.isPressed;
        public static bool JumpPressed => Keys != null && Keys.spaceKey.wasPressedThisFrame;

        // Alt를 누르고 있는 동안은 마우스가 시점만 돌린다(몸 방향은 그대로). 왼쪽·오른쪽 Alt 둘 다.
        public static bool FreeLookHeld => Keys != null && (Keys.leftAltKey.isPressed || Keys.rightAltKey.isPressed);

        public static bool PickUpPressed => Keys != null && Keys.eKey.wasPressedThisFrame;
        public static bool DropPressed => Keys != null && Keys.gKey.wasPressedThisFrame;
        public static bool DropHeld => Keys != null && Keys.gKey.isPressed;
        public static bool UsePressed => Keys != null && Keys.fKey.wasPressedThisFrame;
        public static bool UseHeld => Keys != null && Keys.fKey.isPressed;
        public static bool StowPressed => Keys != null && Keys.qKey.wasPressedThisFrame;
        // 응급 처치(H 길게): 풀잎으로 감거나 모닥불로 지진다.
        public static bool TreatPressed => Keys != null && Keys.hKey.wasPressedThisFrame;
        public static bool TreatHeld => Keys != null && Keys.hKey.isPressed;

        public static bool FirePressed => Pointer != null && Pointer.leftButton.wasPressedThisFrame;
        public static bool AimPressed => Pointer != null && Pointer.rightButton.wasPressedThisFrame;
        public static bool AimHeld => Pointer != null && Pointer.rightButton.isPressed;

        // 마우스 이동량. 예전 GetAxis("Mouse X"/"Mouse Y")와 같은 방향과 크기.
        public static Vector2 Look => Pointer != null ? Pointer.delta.ReadValue() * MouseSensitivity : Vector2.zero;

        // 휠 한 칸이 1이 되게 자른다(플랫폼에 따라 120이 들어올 수 있음).
        public static float Scroll => Pointer != null ? Mathf.Clamp(Pointer.scroll.ReadValue().y, -1, 1) : 0;
    }
}
