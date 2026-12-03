namespace ProjectCE.Core
{
    /// <summary>가방에 담기는 것의 종류: 재료(건설·제작·응급 처치)와 제작한 물건. 인벤토리와 건설·사냥·제작이 같이 쓰도록 Core에 둡니다.</summary>
    /// <remarks>씬·에셋에 번호로 저장되므로 새 종류는 항상 맨 뒤에 추가합니다.</remarks>
    public enum ResourceType
    {
        Wood,
        Stone,
        Cloth,
        Herb,
        // 아래부터 제작한 물건
        StoneAxe,
        StonePickaxe,
        StoneHammer,
        Bandage,
        Torch,
        Arrow,
        Bow,
        // 사냥감 손질·요리(예전에는 사냥 쪽 Camp가 따로 세던 것)
        Meat,
        SmallMeat,
        Hide,
        Feather,
        RoastMeat,
        SmallRoastMeat,
        BurntMeat,
        // 작업대에서 만들어 들고 가서 피우는 새 모닥불 재료 묶음(기획서 5-3)
        CampfireKit,
        // 근접 무기(기획서 6장 장비). 칼을 퀵슬롯으로 들면 가방에 방패가 있을 때 왼손에 같이 든다.
        Sword,
        Shield,
    }
}
