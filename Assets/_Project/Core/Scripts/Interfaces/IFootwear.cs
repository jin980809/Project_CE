namespace ProjectCE.Core
{
    /// <summary>
    /// 신고 있는 신발을 닳게 하는 창구. 이동을 맡은 기능이 장비 칸 구현을 몰라도 걸은 거리를 알립니다.
    /// </summary>
    public interface IFootwear
    {
        /// <summary>땅에서 metres만큼 걷거나 달렸습니다. 신발이 이번에 다 닳아 부서졌으면 true.</summary>
        bool Walked(float metres);
    }
}
