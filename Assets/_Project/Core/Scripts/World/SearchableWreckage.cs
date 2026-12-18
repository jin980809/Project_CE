using System;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 섬 생성(WorldGen)이 놓은 화물 잔해를 E로 한 번 뒤질 수 있게 바꾸는 연결 고리.
    /// 섬 생성은 채집(Inventory)을 모르므로 잔해를 여기에 내놓고, 채집 쪽이 무엇이 나올지 정한다.
    /// </summary>
    public static class SearchableWreckage
    {
        /// <summary>채집 쪽이 정한다(잔해, 무엇이 나올지 정하는 값). 뒤질 수 있게 만들었으면 true.</summary>
        public static Func<GameObject, ulong, bool> Prepare;

        /// <summary>섬 생성이 잔해를 내놓는다. loot은 시드와 자리로 만든 값이라 모든 PC가 같다. 받는 쪽이 없으면 장식으로 남는다.</summary>
        public static bool Offer(GameObject wreckage, ulong loot) => wreckage != null && Prepare != null && Prepare(wreckage, loot);
    }
}
