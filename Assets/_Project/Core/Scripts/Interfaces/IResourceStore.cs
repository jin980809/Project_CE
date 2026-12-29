using System.Collections.Generic;

namespace ProjectCE.Core
{
    /// <summary>재료 보관함. 건설·사냥 기능은 인벤토리 구현을 몰라도 이 인터페이스로 재료를 쓰고 돌려줍니다.</summary>
    public interface IResourceStore
    {
        int Get(ResourceType type);

        /// <summary>가방에 들어가는 만큼만 넣고, 실제로 넣은 개수를 돌려줍니다(가방이 가득 차면 0).</summary>
        int Add(ResourceType type, int amount);

        /// <summary>쓰던 도구를 남은 내구도 그대로 넣습니다(던진 창 회수, 상자에서 꺼내기). durability 0은 새것.</summary>
        int Add(ResourceType type, int amount, int durability);

        /// <summary>지금 이 재료를 몇 개 더 넣을 수 있는지.</summary>
        int SpaceFor(ResourceType type);

        /// <summary>이 재료들이 한꺼번에 모두 들어가는지(종류마다 SpaceFor로 따로 보면 빈 칸 하나를 겹쳐 센다).</summary>
        bool FitsAll(IReadOnlyDictionary<ResourceType, int> loads);

        /// <summary>costs를 쓰고 나면 type이 amount개 들어가는지(제작). 재료를 다 써서 비는 칸까지 센다. 재료가 모자란지는 보지 않습니다.</summary>
        bool FitsAfterSpending(IReadOnlyList<ResourceCost> costs, ResourceType type, int amount);

        /// <summary>모두 있으면 한꺼번에 빼고 true, 하나라도 모자라면 아무것도 빼지 않고 부족분을 missing에 담습니다.</summary>
        bool TrySpend(IReadOnlyList<ResourceCost> costs, List<ResourceCost> missing);

        /// <summary>가진 재료를 모두 잃습니다(생존자 사망).</summary>
        void Clear();

        /// <summary>keep이 true인 종류만 제자리에 남기고 나머지를 잃습니다(기절에서 깨어남). 남은 것의 내구도는 그대로입니다.</summary>
        void KeepOnly(System.Predicate<ResourceType> keep);
    }
}
