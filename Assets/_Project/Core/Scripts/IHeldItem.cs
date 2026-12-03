namespace ProjectCE.Core
{
    /// <summary>
    /// 지금 손에 든 물건(퀵슬롯). 사냥(활)·채집(도끼·곡괭이) 같은 기능이 인벤토리 구현을 몰라도 이것으로 확인합니다.
    /// </summary>
    public interface IHeldItem
    {
        /// <summary>손에 든 것이 있으면 true와 그 종류. 맨손이면 false.</summary>
        bool TryGetHeld(out ResourceType type);

        /// <summary>손에 든 것을 넣고 맨손이 된다(횃불을 들 때).</summary>
        void PutAway();
    }
}
