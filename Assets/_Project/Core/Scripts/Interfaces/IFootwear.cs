namespace ProjectCE.Core
{
    /// <summary>
    /// 신고 있는 신발을 닳게 하는 창구. 이동을 맡은 기능이 장비 칸 구현을 몰라도 크게 떨어진 것을 알립니다.
    /// 날마다 닳는 것은 장비 칸이 스스로 셉니다.
    /// </summary>
    public interface IFootwear
    {
        /// <summary>골절될 만큼 높은 곳에서 떨어졌습니다. 신발이 하루분 더 닳습니다. 이번에 부서졌으면 true.</summary>
        bool FellHard();
    }
}
