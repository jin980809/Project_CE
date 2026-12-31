using System;

namespace ProjectCE.Core
{
    /// <summary>
    /// 생존 HUD가 아이콘으로 띄우는 상태이상 8종(12-21 결정, 상태이상·HUD 변경 전달)과 좋은 상태인 포만감 상태.
    /// 출혈·중독은 HP 막대에, 나머지는 스태미나 막대에 나타난다. 여러 개가 함께 걸릴 수 있어 플래그로 둔다.
    /// </summary>
    [Flags]
    public enum SurvivalCondition
    {
        None = 0,
        Bleed = 1 << 0,
        Poison = 1 << 1,
        Fracture = 1 << 2,
        Cold = 1 << 3,
        Heat = 1 << 4,
        Fatigue = 1 << 5,
        Hunger = 1 << 6,
        Thirst = 1 << 7,
        /// <summary>포만감 상태(12-31): 포만감·수분이 모두 100 이상이라 회복이 빠르다. 나쁜 상태가 아니다.</summary>
        Sated = 1 << 8,
    }
}
