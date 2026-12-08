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
        // 근접 무기(기획서 6장 장비).
        Sword,
        // 나무 방패: 12-08 게임에서 삭제(수치표·제작법 없음). 뒤 번호가 밀리면 저장된 데이터가 깨지므로 자리만 남겨 둔다.
        Shield,
        // 물(docs/SURVIVAL_BALANCE.md 1장). 물은 그릇 1잔 단위로 들고 다니고, 마시면 빈 그릇이 남는다.
        Bowl,
        SeaWater,
        PondWater,
        BoiledWater,
        PureWater,
        Salt,
        // 모닥불 옆에서 바닷물을 증류하는 장치(8장). 가방에 있으면 모닥불에서 증류할 수 있다.
        DistillKit,
        // 채집 음식(통합기획서 6-2). 독 있는 종류는 먹으면 100% 중독(6-4, I-06).
        // 아직 섬에 스폰되지 않는다(R-06 채집물 스폰은 월드 담당). 지금은 F9 치트로만 얻는다.
        // 저장된 값이 밀리지 않게 항상 맨 뒤에 추가한다.
        Berry,
        PoisonBerry,
        Mushroom,
        PoisonMushroom,
        WorkbenchKit,
        StorageChestKit,
        TentKit,
        FencePostKit,
        FencePanelKit,
    }
}
