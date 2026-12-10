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
        public static bool LeftClickTaken { get; set; }

        /// <summary>
        /// 들고 있는 도끼·곡괭이로 벨 나무·바위가 손 닿는 곳에 있거나 베는 중(채집 기능이 적음). 그동안 좌클릭은 채집 몫이라
        /// 사냥 쪽은 도끼·곡괭이로 휘둘러 공격하지 않는다(12-10).
        /// </summary>
        public static bool ChopTargeted { get; set; }

        /// <summary>건설 모드(B)라 화면 아래에 설계도 칸이 떠 있음. 퀵슬롯은 그동안 숨습니다.</summary>
        public static bool BuildMenuOpen { get; set; }

        /// <summary>작업대처럼 제작한 시설을 놓을 자리를 커서로 고르는 중. 좌클릭·우클릭은 그쪽 것입니다.</summary>
        public static bool Placing { get; set; }

        /// <summary>커서가 보여야 하는 UI(가방 창·건설 모드·시설 놓기)가 떠 있음. 사냥은 커서 잠금을 풀고 마우스 시점 회전·조준을 멈춥니다.</summary>
        public static bool CursorWanted => CursorNeeded || BuildMenuOpen || Placing;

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

        /// <summary>
        /// 이번 프레임의 E(상호작용)를 다른 기능이 가져감(연료통 줍기·내려놓기·기장에게 붓기).
        /// 사냥 줍기·모닥불·채집 줍기·보관 상자는 이때 E를 쓰지 않는다.
        /// </summary>
        public static bool InteractTaken { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            _cancelFrame = -10;
            TorchHeld = false;
            FuelCanHeld = false;
            InteractTaken = false;
            CursorNeeded = false;
            LeftClickTaken = false;
            ChopTargeted = false;
            BuildMenuOpen = false;
            Placing = false;
        }
    }
}
