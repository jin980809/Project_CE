using ProjectCE.Core;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 대기실 자리 칸(SeatView)과 그 뒤에 서는 캐릭터의 가로 위치. 둘이 어긋나면 이름과 캐릭터가 따로 놀아서 한곳에서 정한다.
    /// 값은 1920x1080 화면 가운데 기준. 6칸이 왼쪽 끝과 지도 사이에 들어가는 간격이다.
    /// </summary>
    public static class LobbySeatLayout
    {
        public const int Count = RoomLimits.MaxPlayers;

        private const float FirstX = -759f;
        private const float Spacing = 206f;

        // 씬과 배경 프리팹이 4칸일 때 구워진 간격. 그때 자리에서 새 자리를 계산하는 데 쓴다.
        private const float BakedSpacing = 216f;

        public static float X(int seat) => FirstX + Spacing * seat;

        /// <summary>4칸으로 구운 줄에서 0 = 첫 자리, 1 = <paramref name="bakedCount"/>번째 자리일 때 이 자리의 비율. 줄 밖이면 1을 넘는다.</summary>
        public static float BakedRatio(int seat, int bakedCount) => Spacing * seat / (BakedSpacing * (bakedCount - 1));
    }
}
