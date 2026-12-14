namespace ProjectCE.Core
{
    /// <summary>
    /// 저장 칸을 되살리는 순서(<see cref="ISaveSection.Order"/>). 작을수록 먼저.
    /// 시간이 먼저 맞아야 재생성 시간 계산이 맞고, 상자가 있어야 상자 안 물건을 넣을 수 있다.
    /// </summary>
    public static class SaveOrder
    {
        /// <summary>날짜·시각·날씨.</summary>
        public const int Clock = 100;

        /// <summary>판 땅(지형 높이). 건물·바닥 아이템보다 먼저 땅 모양을 맞춰야 뜨거나 묻히지 않는다.</summary>
        public const int Terrain = 150;

        /// <summary>집·작업대·상자·모닥불. 칸끼리는 Id 순서로 되살아난다(build.boards → build.facilities → build.fires → build.ladders → build.sites → build.torches).</summary>
        public const int Build = 200;

        /// <summary>
        /// 다른 건축물 위에 얹히는 것(나중 스냅 건축: 벽에 거는 장식 등). 얹힌 곳(Build 칸)이 먼저 생겨야
        /// 저장된 번호(<see cref="BuildIds"/>, "on")로 찾을 수 있다.
        /// </summary>
        public const int BuildAttached = 250;

        /// <summary>채집물, 바닥 아이템, 동물, 연료통.</summary>
        public const int World = 300;

        /// <summary>플레이어 생존 수치·장비·가방.</summary>
        public const int Players = 400;

        /// <summary>기장, 비행기 수리·연료·탈출 진행도.</summary>
        public const int Escape = 500;
    }
}
