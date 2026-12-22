using System;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 재료를 바닥 아이템으로 떨어뜨리는 연결 고리(12-22). 사냥 쪽(덤불 가지 꺾기)은 채집(Inventory)의 바닥 아이템을 직접 만들지 않고 여기에 부탁한다.
    /// 떨어진 것은 나무·돌과 똑같이 자동으로 주워진다.
    /// </summary>
    public static class GroundDrops
    {
        /// <summary>채집 쪽이 정한다(재료, 자리, 튀어나가는 속도). 바닥 아이템 1개를 만든다.</summary>
        public static Action<ResourceType, Vector3, Vector3> Handler;

        /// <summary>at에서 1개를 떨어뜨린다. 바닥 아이템을 줍는 기능이 없는 씬이면 false(부르는 쪽이 가방에 바로 넣는다).</summary>
        public static bool TryDrop(ResourceType type, Vector3 at, Vector3 velocity)
        {
            if (Handler == null) return false;
            Handler(type, at, velocity);
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Handler = null;
    }
}
