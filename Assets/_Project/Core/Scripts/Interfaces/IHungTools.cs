namespace ProjectCE.Core
{
    /// <summary>
    /// 퀵슬롯 도구가 지금 배낭·허리에 걸려 보이는지(12-23). 활처럼 다른 기능이 그리는 도구가 인벤토리 구현을 몰라도 자리를 맞추게 한다.
    /// </summary>
    public interface IHungTools
    {
        /// <summary>이 도구가 지금 제 자리에 걸려 보이는지. 같은 자리에 다른 도구가 걸려 있거나 손에 들고 있으면 false.</summary>
        bool Hangs(ResourceType type);

        /// <summary>퀵슬롯 10칸 안에 있는지. 버리거나 부서지거나 가방으로 옮기면 false.</summary>
        bool InQuickbar(ResourceType type);
    }
}
