using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 섬 생성(WorldGen)이 놓은 바위를 줍거나 캘 수 있게 바꾸는 연결 고리(12-15).
    /// 섬 생성은 채집(Inventory)을 모르므로, 바위를 하나씩 여기에 내놓고 채집 쪽이 채집물로 만든다.
    /// 자리와 크기는 시드로 정해져 모든 PC에서 같은 바위가 같은 순서로 바뀐다(멀티 채집물 번호가 맞도록).
    /// </summary>
    public static class MineableRocks
    {
        /// <summary>채집 쪽이 정한다(바위, E로 줍는 작은 돌인지). 채집물로 만들었으면 true.</summary>
        public static System.Func<GameObject, bool, bool> Prepare;

        /// <summary>섬 생성이 바위를 내놓는다. pickup이면 E로 줍는 작은 돌, 아니면 곡괭이로 캐는 바위. 받는 쪽이 없으면 장식으로 남는다.</summary>
        public static bool Offer(GameObject rock, bool pickup) => rock != null && Prepare != null && Prepare(rock, pickup);
    }
}
