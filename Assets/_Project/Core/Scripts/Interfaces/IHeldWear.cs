namespace ProjectCE.Core
{
    /// <summary>
    /// 손에 든 도구·무기를 닳게 하는 창구. 사냥·건설 기능이 인벤토리 구현을 몰라도 "이걸 썼다"고 알립니다.
    /// </summary>
    public interface IHeldWear
    {
        /// <summary>
        /// type을 amount만큼 닳게 합니다. 손에 든 것이 type이면 그것이, 그사이 바꿔 들었으면 가방의 같은 것이 닳습니다.
        /// 1보다 작은 양은 모아 두었다가 1이 되면 깎습니다. 다 닳아 부서졌으면 true.
        /// </summary>
        bool Wear(ResourceType type, float amount);

        /// <summary>손에 든 type의 남은 내구도. 들고 있지 않거나 닳지 않는 것이면 0.</summary>
        int HeldDurability(ResourceType type);

        /// <summary>가방에서 type 하나를 뺍니다(창 던지기). 여러 개면 남은 내구도가 durability에 가장 가까운 것, 같으면 손에 든 것. 없으면 false.</summary>
        bool TryTake(ResourceType type, int durability, out int taken);
    }
}
