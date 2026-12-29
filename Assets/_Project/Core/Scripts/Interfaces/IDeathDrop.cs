using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 생존자가 죽을 때 가진 것을 죽은 자리 바닥에 쏟는 가방(기획서 5-2 "사망 → 가방이 떨어짐"). 사냥 쪽이 인벤토리 구현을 몰라도
    /// 이것으로 떨어뜨립니다. 떨어진 것은 seconds 동안 남아 있고, 다시 가서 주울 수 있습니다.
    /// </summary>
    public interface IDeathDrop
    {
        /// <summary>가방을 모두 비워 at 둘레 바닥에 떨어뜨리고, 떨어뜨린 칸 수를 돌려줍니다.</summary>
        int DropAll(Vector3 at, float seconds);

        /// <summary>keep이 true인 종류만 제자리에 남기고 나머지를 at 둘레 바닥에 떨어뜨린다(기절에서 깨어남). 떨어뜨린 칸 수를 돌려준다.</summary>
        int DropExcept(Vector3 at, System.Predicate<ResourceType> keep, float seconds);
    }
}
