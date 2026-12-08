namespace ProjectCE.Core
{
    /// <summary>
    /// 퀵슬롯으로 손에 든 아이템을 좌클릭으로 쓰는 곳(모닥불에 장작 넣기, 붕대로 치료, 그릇으로 물 뜨기 등).
    /// 퀵슬롯(인벤토리)은 좌클릭 때 플레이어에 붙은 이것들에게 먼저 묻고, 아무도 안 쓰면 먹기·마시기·설치를 한다.
    /// 그래서 인벤토리는 사냥·모닥불 구현을 몰라도 된다.
    /// </summary>
    public interface IHeldItemUse
    {
        /// <summary>손에 든 type으로 지금 할 수 있는 일이 있으면 true와 화면 안내(예: "[좌클릭] 장작 넣기").</summary>
        bool CanUseHeld(ResourceType type, out string hint);

        /// <summary>좌클릭을 누른 순간. 했으면 true(그 클릭은 다른 곳에서 쓰지 않는다).</summary>
        bool UseHeld(ResourceType type);
    }
}
