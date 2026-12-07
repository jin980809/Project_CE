using System.Collections.Generic;
using ProjectCE.Core;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 제작법 하나. 재료·시간·결과는 기획서 수치표(RecipeTable)가 나오기 전 임시 값입니다(기획서 5-2, 5-6, 5-8).
    /// 맨손 제작은 어디서나(가방 창), 작업대 제작은 작업대 가까이에서만 됩니다.
    /// </summary>
    public sealed class CraftingRecipe
    {
        public enum Place { Hand, Workbench }

        public string Name { get; }
        public Place Where { get; }
        public float Seconds { get; }
        public IReadOnlyList<ResourceCost> Costs { get; }
        // 결과 물건과 개수. PlacesWorkbench면 가방에 넣지 않고 고른 자리에 시설(Places: 작업대·보관 상자)을 놓습니다.
        public ResourceType Output { get; }
        public int OutputAmount { get; }
        public bool PlacesWorkbench { get; }
        public FacilityKind Places { get; }

        private CraftingRecipe(string name, Place where, float seconds, ResourceType output, int amount, bool placesWorkbench, params ResourceCost[] costs)
            : this(name, where, seconds, placesWorkbench ? FacilityKind.Workbench : FacilityKind.None, output, amount, costs)
        {
        }

        private CraftingRecipe(string name, Place where, float seconds, FacilityKind places, ResourceType output, int amount, params ResourceCost[] costs)
        {
            Name = name;
            Where = where;
            Seconds = seconds;
            Output = output;
            OutputAmount = amount;
            Places = places;
            PlacesWorkbench = places != FacilityKind.None;
            Costs = costs;
        }

        private static ResourceCost C(ResourceType type, int amount) => new ResourceCost(type, amount);

        // 소모품 2~3초, 장비·시설 10초(기획서 5-8). 맨손 제작은 기본 돌 도구(2~3초)와, 처음 작업대를 놓을 수 있게 작업대 자체.
        public static readonly IReadOnlyList<CraftingRecipe> All = new[]
        {
            new CraftingRecipe("돌도끼", Place.Hand, 2.5f, ResourceType.StoneAxe, 1, false,
                C(ResourceType.Stone, 2), C(ResourceType.Wood, 1), C(ResourceType.Herb, 1)),
            new CraftingRecipe("돌곡괭이", Place.Hand, 2.5f, ResourceType.StonePickaxe, 1, false,
                C(ResourceType.Stone, 3), C(ResourceType.Wood, 1), C(ResourceType.Herb, 1)),
            new CraftingRecipe("돌망치", Place.Hand, 2.5f, ResourceType.StoneHammer, 1, false,
                C(ResourceType.Stone, 2), C(ResourceType.Wood, 2), C(ResourceType.Herb, 1)),
            // 물그릇(docs/SURVIVAL_BALANCE.md 8장). 원래는 코코넛을 깨서 얻는 껍질인데, 섬에 코코넛 나무가 생기기 전까지 나무로 깎는다(임시).
            new CraftingRecipe("그릇 (임시)", Place.Hand, 2.5f, ResourceType.Bowl, 1, false,
                C(ResourceType.Wood, 1)),
            // 줄이 아직 없어서 풀잎으로 묶는다(다른 제작법과 같음).
            new CraftingRecipe("증류 장치", Place.Hand, 5f, ResourceType.DistillKit, 1, false,
                C(ResourceType.Bowl, 2), C(ResourceType.Wood, 2), C(ResourceType.Herb, 1)),
            new CraftingRecipe("작업대", Place.Hand, 10f, default, 0, true,
                C(ResourceType.Wood, 8), C(ResourceType.Stone, 4)),

            new CraftingRecipe("붕대", Place.Workbench, 2.5f, ResourceType.Bandage, 1, false,
                C(ResourceType.Cloth, 1), C(ResourceType.Herb, 2)),
            new CraftingRecipe("횃불", Place.Workbench, 2.5f, ResourceType.Torch, 1, false,
                C(ResourceType.Wood, 1), C(ResourceType.Herb, 1)),
            new CraftingRecipe("활", Place.Workbench, 10f, ResourceType.Bow, 1, false,
                C(ResourceType.Wood, 3), C(ResourceType.Herb, 2)),
            new CraftingRecipe("화살 10개", Place.Workbench, 3f, ResourceType.Arrow, 10, false,
                C(ResourceType.Wood, 2), C(ResourceType.Stone, 1)),
            new CraftingRecipe("모닥불 세트", Place.Workbench, 10f, ResourceType.CampfireKit, 1, false,
                C(ResourceType.Wood, 6), C(ResourceType.Stone, 6)),
            // 근접 무기. 칼만 있어도 싸울 수 있고, 방패가 있으면 우클릭으로 막는다. 방패에 손질에서 나온 가죽을 쓴다.
            new CraftingRecipe("돌칼", Place.Workbench, 10f, ResourceType.Sword, 1, false,
                C(ResourceType.Stone, 3), C(ResourceType.Wood, 2), C(ResourceType.Herb, 1)),
            new CraftingRecipe("나무 방패", Place.Workbench, 10f, ResourceType.Shield, 1, false,
                C(ResourceType.Wood, 5), C(ResourceType.Hide, 1)),
            // 보관 상자(16칸). 작업대처럼 놓을 자리를 고른 뒤 만든다. 수치 임시.
            new CraftingRecipe("보관 상자", Place.Workbench, 8f, FacilityKind.StorageChest, default, 0,
                C(ResourceType.Wood, 10)),
        };
    }
}
