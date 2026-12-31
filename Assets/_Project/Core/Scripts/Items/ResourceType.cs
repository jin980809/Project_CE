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
        // 돌망치: 12-23 삭제. 번호 자리만 남긴다.
        [System.Obsolete("게임에서 삭제한 아이템. 번호 자리만 남겨 둔 것이라 쓰지 않습니다.")]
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
        // 돌칼(근접 무기): 12-08 돌 창으로 바꾸며 삭제. 번호 자리만 남긴다.
        [System.Obsolete("게임에서 삭제한 아이템. 번호 자리만 남겨 둔 것이라 쓰지 않습니다.")]
        Sword,
        // 나무 방패: 12-08 게임에서 삭제(수치표·제작법 없음). 뒤 번호가 밀리면 저장된 데이터가 깨지므로 자리만 남겨 둔다.
        // [Obsolete]면 수치표 가져오기가 items.json에 줄이 없어도 넘어간다.
        [System.Obsolete("게임에서 삭제한 아이템. 번호 자리만 남겨 둔 것이라 쓰지 않습니다.")]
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
        // 아직 섬에 스폰되지 않는다(R-06 채집물 스폰은 월드 담당).
        // 저장된 값이 밀리지 않게 항상 맨 뒤에 추가한다.
        Berry,
        PoisonBerry,
        // 버섯(12-28 GDD에서 삭제): 저장된 번호가 밀리지 않게 자리만 남긴다.
        [System.Obsolete("게임에서 뺀 아이템")] Mushroom,
        [System.Obsolete("게임에서 뺀 아이템")] PoisonMushroom,
        WorkbenchKit,
        StorageChestKit,
        // 텐트: 12-23 침대(BedKit)로 바꾸며 삭제. 번호 자리만 남긴다.
        [System.Obsolete("게임에서 삭제한 아이템. 번호 자리만 남겨 둔 것이라 쓰지 않습니다.")]
        TentKit,
        FencePostKit,
        FencePanelKit,
        // 돌 창(12-08): 물가에서 물고기를 찌르고, 땅에서는 근접 무기(돌칼 대신).
        Spear,
        // 창 낚시로 잡는 물고기. 날것은 모닥불 꼬챙이에 구워 먹는다.
        Fish,
        RoastFish,
        // 나무 낚시대(12-08): 물가에서 던져 찌가 흔들릴 때 당겨 물고기를 낚는다.
        FishingRod,
        // 사다리(12-09): 작업대에서 만들어 벽·절벽 앞에 세우고, E로 잡고 W·S로 오르내린다.
        LadderKit,
        // 삽(12-10): 들고 좌클릭을 누르고 있으면 몸 앞 땅을 판다(반 미터씩 비탈지게 내리고 윗면을 흙으로).
        Shovel,
        // 통나무 묶음(12-10, 이름은 처음 판자였던 때 그대로): 작업대에서 나무 2로 만든다(12-18). 1m×1m 묶음을 1m 격자로 눕히거나(바닥) 세운다(벽). T로 전환.
        BoardKit,
        // 문(12-10): 작업대에서 나무 4로 만든다. 폭 1m·높이 3m로 통나무 벽 자리에 세우고 E로 여닫는다.
        DoorKit,
        // 집 설계도(12-10): 작업대에서 나무로 만든다. 평평한 땅에 놓고 망치질하면 6m×6m 통나무 집이 통나무 묶음·문 부품으로 한 번에 선다.
        HousePlan,
        // 덤불 가지(12-10): 맨손으로 덤불을 좌클릭하면 풀잎과 함께 얻는다. 줄의 재료.
        Twig,
        // 줄(12-10): 덤불 가지와 풀잎을 꼬아 맨손으로 만든다.
        Rope,
        Sneakers,
        Splint,
        MedicalSaline,
        EmergencyAxe,
        StoneKnife,
        IslandFedora,
        HawaiianShirt,
        CottonShorts,
        RaftKit,
        LookoutKit,
        RaftSailKit,
        // 코코넛(12-21): 야자수가 쓰러질 때 나온다. 바닥에 두고 도끼·돌칼로 깨면 과육과 껍데기가 된다.
        Coconut,
        CoconutFlesh,
        // 코코넛 껍데기: 빈 그릇처럼 물을 담는다. 담긴 물은 마신 뒤 껍데기로 남게 따로 둔다(WaterVessels).
        CoconutShell,
        ShellSeaWater,
        ShellPondWater,
        ShellBoiledWater,
        // 흙(12-22): 삽으로 한 번 파면 1개 나온다. 들고 좌클릭을 누르고 있으면 몸 앞 땅을 쌓는다(삽과 반대).
        Soil,
        // 풀 침대(12-23): 작업대에서 나무·풀잎·줄로 만든다. 누우면 피로가 풀리고, 밤에 모두 누우면 아침이 된다.
        BedKit,
        // 바나나(12-28): 바나나 나무에서 E로 따거나 베면 2개 나온다.
        Banana,
        // 돌 냄비(12-28): 작업대에서 돌로 만든다. 들고 모닥불에 E를 누르면 요리한다(12-29부터 불에 걸지 않음, Meal).
        StonePot,
        // 상한 음식(12-28): 날고기·날생선이 밤을 넘기면 바뀐다(Spoilage). 먹으면 반드시 중독되고, 땔감으로 쓸 수 있다.
        SpoiledFood,
        // 코코넛 껍데기에 담긴 정제수·소금물(12-29): 껍데기도 그릇이 하는 일을 모두 한다. 쓰고 나면 껍데기가 남는다(WaterVessels).
        ShellPureWater,
        ShellMedicalSaline,
        // 선착장 기념품점에서 사는 것(12-29). 이름과 모양만 다르고 하는 일은 돌칼·돌 냄비·구운 고기·그릇과 같다(Souvenirs, WaterVessels).
        SwissKnife,
        TinPot,
        ChocoBar,
        Bottle,
        BottleSeaWater,
        BottlePondWater,
        BottleBoiledWater,
        BottlePureWater,
        BottleMedicalSaline,
        // 짐승·물고기 종류별 날고기 11종(12-29). 이름과 모양만 다르고 굽기·수치는 원래 날것과 같다(RawMeats).
        RabbitMeat,
        Venison,
        BoarMeat,
        WolfMeat,
        BirdMeat,
        ChickenMeat,
        SharkMeat,
        // 게는 살을 바르지 않고 통째로 줍고 통째로 굽는다(12-29 사용자).
        Crab,
        Perch,
        Pike,
        Salmon,
        RoastCrab,
        // 종류별 구운 고기·생선(12-29). 수치는 원래 구운 고기·구운 생선과 같다(RawMeats).
        RoastRabbit,
        RoastVenison,
        RoastBoar,
        RoastWolf,
        RoastBird,
        RoastChicken,
        RoastShark,
        RoastPerch,
        RoastPike,
        RoastSalmon,
        // 프라이팬(12-29): 기념품점에서만 산다. 냄비처럼 들고 모닥불에서 쓰고, 물 없이 대표 요리를 굽는다(Meal, SignatureDishes).
        FryingPan,
        // 농사와 목축(12-29): 괭이로 밭을 갈아 씨앗을 심고, 올가미로 잡은 초식동물을 목책 안에 풀어 기른다(Crops, Features/Farming).
        Hoe,
        CarrotSeed,
        TomatoSeed,
        PotatoSeed,
        Carrot,
        Tomato,
        Potato,
        TroughKit,
        Lasso,
        // 올가미로 잡은 살아 있는 동물. 들고 좌클릭하면 내려놓는다.
        CaughtRabbit,
        CaughtChicken,
        CaughtDeer,
        // ▲ 새 아이템은 여기(위 줄 바로 다음)에 번호 없이 추가한다. 아래 색 옷 뒤에 붙이면 번호가 6900번대로 이어진다.

        // 색·무늬만 다른 옷(12-16). 일반 아이템 번호와 섞이지 않게 6901번부터, 부위마다 20칸씩 쓴다.
        // 짝이 되는 원래 옷은 CosmeticItems에 적는다.
        HatRed = 6901,
        HatNavy,
        HatWhite,
        HatDark,
        // 기념품점에서만 파는 모자(12-29).
        HatSouvenir,
        ShirtSunsetPalm = 6921,
        ShirtNavyWave,
        ShirtCreamLeaf,
        ShirtMintPineapple,
        ShortsNavy = 6941,
        ShortsOlive,
        ShortsBrick,
        ShortsStripe,
        SneakersWhite = 6961,
        SneakersBlack,
        SneakersRed,
        SneakersNavy,
    }
}
