using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 여러 기능이 같은 마우스를 나눠 쓸 때 서로 알리는 곳. 기능끼리 직접 참조하지 않으려고 Core에 둡니다.
    /// 각 기능이 매 프레임(또는 바뀔 때) 자기 상태를 적고, 다른 기능은 읽기만 합니다.
    /// </summary>
    public static class PlayerFocus
    {
        /// <summary>가방 창처럼 커서로 눌러야 하는 창이 열려 있음. 사냥은 커서 잠금을 풀고 시점·조준을 멈춥니다.</summary>
        public static bool CursorNeeded { get; set; }

        /// <summary>건설 배치·철거처럼 좌클릭을 다른 기능이 쓰는 중. 채집은 좌클릭을 쓰지 않습니다.</summary>
        public static bool LeftClickTaken
        {
            get => _leftClickTaken || Typing;
            set => _leftClickTaken = value;
        }

        private static bool _leftClickTaken;

        /// <summary>
        /// 채팅을 입력하는 중(채팅 기능이 적음). 누르는 키가 모두 글자이므로 이동·상호작용·단축키·공격을 받지 않는다. 시점 회전은 된다.
        /// 창을 닫은 Enter·Esc를 같은 프레임에 다른 기능이 또 쓰지 않게, 끝낸 프레임과 그다음 프레임에도 true이다.
        /// </summary>
        public static bool Typing
        {
            get => _typing || Time.frameCount - _typingEndFrame <= 1;
            set
            {
                if (_typing && !value) _typingEndFrame = Time.frameCount;
                _typing = value;
            }
        }

        private static bool _typing;
        private static int _typingEndFrame = -10;

        /// <summary>
        /// 들고 있는 도끼·곡괭이로 조준점이 벨 나무·캘 바위를 가리키거나 베는 중(채집 기능이 적음).
        /// 12-11: 도구 좌클릭은 짧게 = 공격, 길게 = 작업(마인크래프트처럼). 이게 true인 동안 사냥 쪽은 누른 순간 휘두르지 않고,
        /// 채집 쪽이 짧게 뗀 것을 알리면(<see cref="RequestToolTap"/>) 그때 휘두른다.
        /// </summary>
        public static bool ChopTargeted { get; set; }

        /// <summary>삽을 들고 팔 수 있는 땅 앞이거나 파는 중(삽 기능이 적음). 뜻은 <see cref="ChopTargeted"/>와 같다.</summary>
        public static bool DigTargeted { get; set; }

        /// <summary>작업 대상 앞에서 좌클릭을 이만큼(초) 누르고 있으면 작업, 그 전에 떼면 공격(12-11).</summary>
        public const float ToolHoldSeconds = .25f;

        /// <summary>
        /// 작업 대상 앞에서 도구 좌클릭을 짧게 눌렀다 뗐음 → 사냥 쪽이 한 번 휘두른다. 기능 Update 순서가 달라도 놓치지 않게
        /// 알린 프레임과 그다음 프레임 동안 true이고, 휘두른 쪽이 <see cref="ConsumeToolTap"/>으로 지운다.
        /// </summary>
        public static bool ToolTapRequested => Time.frameCount - _tapFrame <= 1;

        public static void RequestToolTap() => _tapFrame = Time.frameCount;

        public static void ConsumeToolTap() => _tapFrame = -10;

        private static int _tapFrame = -10;


        /// <summary>건설 모드(B)라 화면 아래에 설계도 칸이 떠 있음. 퀵슬롯은 그동안 숨습니다.</summary>
        public static bool BuildMenuOpen { get; set; }

        /// <summary>퀵슬롯에 든 설치물의 미리보기가 떠 있음(12-18부터 마인크래프트처럼 움직이며 조준점으로 고르고, 커서를 풀지 않습니다).</summary>
        public static bool Placing { get; set; }

        /// <summary>커서가 보여야 하는 UI(가방 창·건설 모드)가 떠 있음. 사냥은 커서 잠금을 풀고 마우스 시점 회전·조준을 멈춥니다.</summary>
        public static bool CursorWanted => CursorNeeded || BuildMenuOpen || ReviveShown;

        /// <summary>부활 버튼이 떠 있음(UI 기능이 적음). 커서는 풀리지만 창이 열린 것은 아니라서 채팅과 Esc 메뉴는 그대로 열린다(12-22).</summary>
        public static bool ReviveShown { get; set; }

        /// <summary>큰 지도(N)가 떠 있음(지도 기능이 적음). 지도를 끌려고 커서를 켜지만, 지도를 보면서도 걷고 헤엄칠 수 있다(12-21).</summary>
        public static bool MapOpen { get; set; }

        /// <summary>Esc 메뉴가 떠 있음(UI 기능이 적음). 시간은 흐르고(12-21) 내 캐릭터만 멈춘다.</summary>
        public static bool MenuOpen { get; set; }

        /// <summary>
        /// 이동(걷기·헤엄·사다리·뗏목)을 막아야 하는 커서 UI가 떠 있음. 큰 지도만 떠 있으면 막지 않는다.
        /// 클릭·상호작용·시점 회전은 지도가 떠 있어도 <see cref="CursorWanted"/>로 막는다.
        /// </summary>
        public static bool MoveBlocked => CursorWanted && !(MapOpen && !BuildMenuOpen);

        /// <summary>
        /// 작업(제작·건설·나무 베기·손질 등) 중에 이동 키를 새로 눌러 "그만두고 움직이겠다"고 한 순간.
        /// 생존자 쪽이 RequestCancelWork로 알리고, 작업을 가진 기능은 CancelWorkRequested를 보고 스스로 멈춥니다.
        /// 기능마다 Update 순서가 달라도 놓치지 않게 알린 프레임과 그다음 프레임 동안 true입니다.
        /// </summary>
        public static bool CancelWorkRequested => Time.frameCount - _cancelFrame <= 1;

        public static void RequestCancelWork() => _cancelFrame = Time.frameCount;

        private static int _cancelFrame = -10;

        /// <summary>손에 횃불을 들고 있음(사냥 쪽이 적음). 그동안 퀵슬롯 도구는 들 수 없습니다.</summary>
        public static bool TorchHeld { get; set; }

        /// <summary>
        /// 연료통을 두 손으로 들고 있음(탈출 기능이 적음). 그동안 퀵슬롯 아이템을 들 수 없고, 활을 겨눌 수 없고, 이동이 느려진다(시트 Item 6101).
        /// </summary>
        public static bool FuelCanHeld { get; set; }

        /// <summary>요리를 두 손으로 들고 있거나 드는 중(사냥 쪽이 적음). 연료통과 같은 것들이 막히고 같은 만큼 느려진다(12-31).</summary>
        public static bool DishHeld { get; set; }

        /// <summary>연료통이나 요리를 두 손으로 들고 있음.</summary>
        public static bool LoadHeld => FuelCanHeld || DishHeld;

        /// <summary>내가 헤엄치는 깊이의 물에 있음(사냥 쪽이 적음). 연료통을 든 채로는 헤엄칠 수 없어 통을 놓친다(GDD 4-1).</summary>
        public static bool Swimming { get; set; }

        /// <summary>기절한 동료를 업고 있음(사냥 쪽이 적음). 연료통과 같은 것들이 막히고 이동이 느려진다(H-03).</summary>
        public static bool AllyHeld { get; set; }

        /// <summary>쓰러진 동료가 손 닿는 앞에 있거나 깨우는 중(사냥 쪽이 적음). 그동안 E는 동료 구조 것이다.</summary>
        public static bool AllyTargeted { get; set; }

        /// <summary>연료통·요리나 동료를 들어 두 손이 다 찼음. 퀵슬롯·조준·점프·채집을 하지 않는다(달리기는 연료통·요리면 된다).</summary>
        public static bool HandsFull => LoadHeld || AllyHeld;

        /// <summary>사다리에 매달림·뗏목에 탐·누움(사냥 쪽이 적음). 그동안 다른 대상은 E를 받지 않는다.</summary>
        public static bool PoseHeld { get; set; }

        /// <summary>
        /// 지금 상태가 E를 차지했거나(업음·연료통 듦·사다리·뗏목·누움·창 열림·채팅 입력) 쓰러진 동료가 앞에 있음.
        /// 그동안 <see cref="InteractArbiter"/>는 다른 E 대상을 고르지 않는다. set은 연료통을 줍는 동작처럼 위에 없는 순간에 쓴다.
        /// </summary>
        public static bool InteractTaken
        {
            get => _interactTaken || AllyHeld || AllyTargeted || LoadHeld || PoseHeld || CursorWanted || Typing;
            set => _interactTaken = value;
        }

        private static bool _interactTaken;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            // 창이나 부활 판자가 떠 있으면 알림이 그 아래로 비킨다. Shared는 창을 몰라서 여기서 넣어 준다(12-28).
            ProjectCE.Shared.UI.GameNotice.WindowOpen = () => CursorWanted || FaintScreen.Current.Dead;
            _cancelFrame = -10;
            TorchHeld = false;
            FuelCanHeld = false;
            DishHeld = false;
            Swimming = false;
            InteractTaken = false;
            AllyHeld = false;
            AllyTargeted = false;
            PoseHeld = false;
            CursorNeeded = false;
            LeftClickTaken = false;
            _typing = false;
            _typingEndFrame = -10;
            ChopTargeted = false;
            DigTargeted = false;
            _tapFrame = -10;
            BuildMenuOpen = false;
            ReviveShown = false;
            Placing = false;
        }
    }
}
