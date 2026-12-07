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

#if UNITY_EDITOR
        // 테스트용(에디터에서만): F11 = HP 깎기. F9 물건 묶음, F10 시간 빨리 감기와 나란히 둔다.
        public static bool DebugHurtPressed => Keys != null && Keys.f11Key.wasPressedThisFrame;
        // F12 = 날씨 바꾸기(맑음 → 비 → 폭풍우). 날씨 시스템(S-03)이 생기기 전 체온 테스트용.
        public static bool DebugWeatherPressed => Keys != null && Keys.f12Key.wasPressedThisFrame;
#endif
        // 이동 키를 이번 프레임에 새로 눌렀는지. 작업(제작·건설·손질 등)을 그만두고 움직일 때 쓴다.
        public static bool MovePressed
        {
            get
            {
                var k = Keys;
                return k != null && (k.wKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame
                    || k.upArrowKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame);
            }
        }

        public static bool JumpPressed => Keys != null && Keys.spaceKey.wasPressedThisFrame;
        public static bool DiveHeld => Keys != null && Keys.leftCtrlKey.isPressed;
        // 물속에서 Space를 누르고 있으면 위로 올라간다(땅에서는 JumpPressed로 점프).
        public static bool SwimUpHeld => Keys != null && Keys.spaceKey.isPressed;

        // Alt를 누르고 있는 동안은 마우스 좌우가 쿼터뷰 카메라를 돌린다(조준은 멈춤). 왼쪽·오른쪽 Alt 둘 다.
        public static bool RotateHeld => Keys != null && (Keys.leftAltKey.isPressed || Keys.rightAltKey.isPressed);
        // Alt 누른 채 휠 클릭: 카메라 기본값. 휠 클릭만 하면 핑(나중)과 겹치므로 Alt와 함께 쓴다(FollowCamera가 Alt를 확인).
        public static bool ResetViewPressed => Pointer != null && Pointer.middleButton.wasPressedThisFrame;
        // V: 쿼터뷰 ↔ 3인칭 시점 전환.
        public static bool ViewTogglePressed => Keys != null && Keys.vKey.wasPressedThisFrame;

        // E = 상호작용(기획서 조작표). 짧게 눌렀다 떼면 줍기·모닥불(고기 굽기/꺼내기, 장작 넣기), 길게 누르면 손질.
        // 짧게/길게를 가르려고 줍기는 뗄 때 일어난다. Tick을 매 프레임 한 번 불러야 한다(IslandField.Update 처음).
        public const float HoldSeconds = .3f;
        static float eHeld;
        static bool eWasDown, eLong;

        public static void Tick(float dt)
        {
            bool down = Keys != null && Keys.eKey.isPressed;
            InteractTapped = eWasDown && !down && !eLong;
            InteractHoldStarted = false;
            if (down)
            {
                eHeld += dt;
                if (!eLong && eHeld >= HoldSeconds) eLong = InteractHoldStarted = true;
            }
            else
            {
                eHeld = 0;
                eLong = false;
            }
            eWasDown = down;
        }

        public static bool InteractTapped { get; private set; }
        public static bool InteractHoldStarted { get; private set; }
        public static bool InteractHeld => Keys != null && Keys.eKey.isPressed;
        public static bool InteractPressed => Keys != null && Keys.eKey.wasPressedThisFrame;
        public static bool DropPressed => Keys != null && Keys.gKey.wasPressedThisFrame;
        public static bool DropHeld => Keys != null && Keys.gKey.isPressed;
        // F: 횃불 들기/넣기(기획서 조작표).
        public static bool TorchPressed => Keys != null && Keys.fKey.wasPressedThisFrame;
        public static bool StowPressed => Keys != null && Keys.qKey.wasPressedThisFrame;
        // Z: 휴식(앉기 → 한 번 더 누르면 눕기 → 한 번 더 누르면 일어남). 통합기획서 9-1 조작표.
        public static bool RestPressed => Keys != null && Keys.zKey.wasPressedThisFrame;
        // 출혈 치료(H 길게): 붕대로 감거나 바닷물로 씻는다.
        public static bool TreatPressed => Keys != null && Keys.hKey.wasPressedThisFrame;
        public static bool TreatHeld => Keys != null && Keys.hKey.isPressed;

        public static bool FirePressed => Pointer != null && Pointer.leftButton.wasPressedThisFrame;
        public static bool AimPressed => Pointer != null && Pointer.rightButton.wasPressedThisFrame;
        public static bool AimHeld => Pointer != null && Pointer.rightButton.isPressed;

        // 마우스 이동량. 예전 GetAxis("Mouse X"/"Mouse Y")와 같은 방향과 크기.
        public static Vector2 Look => Pointer != null ? Pointer.delta.ReadValue() * MouseSensitivity : Vector2.zero;

        // 화면 위 마우스 커서 위치(픽셀, 왼쪽 아래가 0). 쿼터뷰에서 몸이 커서 쪽을 본다.
        public static Vector2 CursorPosition => Pointer != null ? Pointer.position.ReadValue() : new Vector2(Screen.width * .5f, Screen.height * .5f);

        // 휠 한 칸이 1이 되게 자른다(플랫폼에 따라 120이 들어올 수 있음).
        public static float Scroll => Pointer != null ? Mathf.Clamp(Pointer.scroll.ReadValue().y, -1, 1) : 0;
    }
}
