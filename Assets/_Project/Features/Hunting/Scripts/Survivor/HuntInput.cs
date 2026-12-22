using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Hunting
{
    // 사냥 조작을 한곳에서 읽는다. 팀 프로젝트는 새 Input System만 켜져 있어서(activeInputHandler 1)
    // 예전 Input 클래스를 부르면 Play 중 예외가 나기 때문에, 장치(Keyboard/Mouse)를 직접 읽는다.
    // 바꿀 수 있는 키는 GameKeys(설정의 조작 탭)로 읽는다. 아래 설명의 E·Z 같은 글자는 기본 키다.
    // 기본 키는 RabbitIsland와 같다. 나중에 팀 Input Actions로 옮길 때 이 파일만 바꾸면 된다.
    public static class HuntInput
    {
        // 예전 Input Manager의 "Mouse X/Y" 감도(0.1)와 같은 크기로 맞춘다.
        const float MouseSensitivity = .1f;

        // 기믹 카메라 연출 중에는 조작을 받지 않는다(키보드·마우스가 없는 것처럼, 12-16).
        // 채팅을 입력하는 동안에는 키보드와 마우스 버튼만 막고, 마우스 이동(시점 회전)은 그대로 둔다(12-21).
        static Keyboard Keys => GimmickCutscene.Playing || PlayerFocus.Typing ? null : Keyboard.current;
        static Mouse Pointer => GimmickCutscene.Playing ? null : Mouse.current;
        static Mouse Buttons => PlayerFocus.Typing ? null : Pointer;

        // WASD와 화살표: 예전 GetAxisRaw("Horizontal"/"Vertical")처럼 -1, 0, 1.
        public static Vector2 Move
        {
            get
            {
                var k = Keys;
                if (k == null) return Vector2.zero;
                float x = (GameKeys.Held(GameAction.Right) || k.rightArrowKey.isPressed ? 1 : 0) - (GameKeys.Held(GameAction.Left) || k.leftArrowKey.isPressed ? 1 : 0);
                float y = (GameKeys.Held(GameAction.Forward) || k.upArrowKey.isPressed ? 1 : 0) - (GameKeys.Held(GameAction.Back) || k.downArrowKey.isPressed ? 1 : 0);
                return new Vector2(x, y);
            }
        }

        // 연료통이나 동료를 두 손으로 들고 있으면 달리지 않는다(12-09).
        public static bool Run => Keys != null && GameKeys.Held(GameAction.Run) && !PlayerFocus.HandsFull;

#if UNITY_EDITOR
        // 테스트용(에디터에서만): F11 = HP 깎기. F10 시간 빨리 감기와 나란히 둔다.
        // 아이템 넣기·동물 소환은 키 대신 에디터 메뉴 ProjectCE > Test 창으로 한다(12-18).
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
                return k != null && (GameKeys.Pressed(GameAction.Forward) || GameKeys.Pressed(GameAction.Left) || GameKeys.Pressed(GameAction.Back) || GameKeys.Pressed(GameAction.Right)
                    || k.upArrowKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame);
            }
        }

        public static bool JumpPressed => Keys != null && GameKeys.Pressed(GameAction.Jump);
        public static bool DiveHeld => Keys != null && GameKeys.Held(GameAction.Dive);
        // 물속에서 Space를 누르고 있으면 위로 올라간다(땅에서는 JumpPressed로 점프).
        public static bool SwimUpHeld => Keys != null && GameKeys.Held(GameAction.Jump);

        // Alt를 누르고 있는 동안은 마우스 좌우가 쿼터뷰 카메라를 돌린다(조준은 멈춤). 왼쪽·오른쪽 Alt 둘 다.
        public static bool RotateHeld => Keys != null && (Keys.leftAltKey.isPressed || Keys.rightAltKey.isPressed);
        // Alt 누른 채 휠 클릭: 카메라 기본값. 휠 클릭만 하면 핑(나중)과 겹치므로 Alt와 함께 쓴다(FollowCamera가 Alt를 확인).
        public static bool ResetViewPressed => Buttons != null && Buttons.middleButton.wasPressedThisFrame;
        // V: 쿼터뷰 ↔ 3인칭 시점 전환.
        public static bool ViewTogglePressed => Keys != null && GameKeys.Pressed(GameAction.View);

        // E = 상호작용(기획서 조작표). 짧게 눌렀다 떼면 줍기·모닥불(고기 굽기/꺼내기, 장작 넣기), 길게 누르면 손질.
        // 짧게/길게를 가르려고 줍기는 뗄 때 일어난다. Tick을 매 프레임 한 번 불러야 한다(IslandField.Update 처음).
        public const float HoldSeconds = .3f;
        static float eHeld;
        static bool eWasDown, eLong;

        public static void Tick(float dt)
        {
            if (PlayerFocus.Typing)
            {
                // E를 누른 채 채팅을 열어도 "뗐다"로 세지 않게 비운다.
                tapped = holdStarted = eWasDown = eLong = false;
                eHeld = 0;
                return;
            }
            bool down = Keys != null && GameKeys.Held(GameAction.Interact);
            if (down && !eWasDown)
            {
                // 누른 순간 E가 누구 몫이었는지 기억한다. 연료통을 내려놓은 그 누름을 떼면서 사다리를 놓거나 동료를 업지 않게.
                eForAlly = PlayerFocus.AllyHeld || PlayerFocus.AllyTargeted;
                eForPose = PlayerFocus.PoseHeld && !PlayerFocus.HandsFull;
            }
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

        // 상태가 E를 차지하고 있으면(PlayerFocus.InteractTaken) 줍기·모닥불은 E를 못 받는다.
        static bool tapped, holdStarted, eForAlly, eForPose;
        public static bool InteractTapped { get => tapped && !PlayerFocus.InteractTaken; private set => tapped = value; }
        public static bool InteractHoldStarted { get => holdStarted && !PlayerFocus.InteractTaken; private set => holdStarted = value; }
        public static bool InteractHeld => Keys != null && GameKeys.Held(GameAction.Interact) && !PlayerFocus.InteractTaken;
        public static bool InteractPressed => Keys != null && GameKeys.Pressed(GameAction.Interact) && !PlayerFocus.InteractTaken;
        // 동료 구조(H-03)만 쓴다: 쓰러진 동료 앞에서는 InteractTaken으로 다른 E를 모두 막으므로, 막히지 않은 값을 따로 읽는다.
        internal static bool RescueTapped => tapped && eForAlly;
        internal static bool RescueHoldStarted => holdStarted && eForAlly;
        /// <summary>사다리에서 손 놓기·뗏목에서 내리기. 매달리거나 탄 채로 누른 E만 센다.</summary>
        internal static bool PoseTapped => tapped && eForPose && !PlayerFocus.CursorWanted;
        internal static bool RescueHeld => Keys != null && GameKeys.Held(GameAction.Interact);
        /// <summary>이번 프레임의 E 짧게 누르기를 한 곳이 썼다(텐트에 눕기). 같은 프레임에 모닥불·줍기가 또 쓰지 않게 한다.</summary>
        public static void ConsumeInteract() => tapped = false;

        public static bool DropPressed => Keys != null && GameKeys.Pressed(GameAction.Drop);
        public static bool DropHeld => Keys != null && GameKeys.Held(GameAction.Drop);
        // Z: 휴식(앉기 ↔ 일어나기). 눕기는 텐트(LieSpot)에서 E로 한다(IslandField.Tent).
        public static bool RestPressed => Keys != null && GameKeys.Pressed(GameAction.Rest);

        public static bool FirePressed => Buttons != null && Buttons.leftButton.wasPressedThisFrame;
        // 좌클릭을 누르고 있음(붕대·바닷물 치료는 누르고 있는 동안 이어진다).
        public static bool FireReleased => Buttons != null && Buttons.leftButton.wasReleasedThisFrame;
        public static bool FireHeld => Buttons != null && Buttons.leftButton.isPressed;
        // 연료통이나 동료를 두 손으로 들고 있으면 활·창을 겨누지 않는다.
        public static bool AimPressed => Buttons != null && Buttons.rightButton.wasPressedThisFrame && !PlayerFocus.HandsFull;
        public static bool AimHeld => Buttons != null && Buttons.rightButton.isPressed && !PlayerFocus.HandsFull;

        // 마우스 이동량. 예전 GetAxis("Mouse X"/"Mouse Y")와 같은 방향과 크기.
        // 설정의 마우스 감도(50 = 1배)를 곱한다(UI/UX 기획서 5.6 조작 탭).
        public static Vector2 Look => Pointer != null ? Pointer.delta.ReadValue() * (MouseSensitivity * GameSettings.SensitivityScale) : Vector2.zero;

        // 화면 위 마우스 커서 위치(픽셀, 왼쪽 아래가 0). 쿼터뷰에서 몸이 커서 쪽을 본다.
        public static Vector2 CursorPosition => Pointer != null ? Pointer.position.ReadValue() : new Vector2(Screen.width * .5f, Screen.height * .5f);
    }
}
