using System.Collections.Generic;

namespace ProjectCE.Core
{
    /// <summary>재료 보관함. 건설·사냥 기능은 인벤토리 구현을 몰라도 이 인터페이스로 재료를 쓰고 돌려줍니다.</summary>
    public interface IResourceStore
    {
        int Get(ResourceType type);
        void Add(ResourceType type, int amount);

        /// <summary>모두 있으면 한꺼번에 빼고 true, 하나라도 모자라면 아무것도 빼지 않고 부족분을 missing에 담습니다.</summary>
        bool TrySpend(IReadOnlyList<ResourceCost> costs, List<ResourceCost> missing);

        /// <summary>가진 재료를 모두 잃습니다(생존자 사망).</summary>
        void Clear();
    }
}
