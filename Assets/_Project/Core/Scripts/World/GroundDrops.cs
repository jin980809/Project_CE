using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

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

        // 회수한 것은 줍는 사람에게서 이만큼(m)까지만 떨어진다. 더 멀면(높은 벽·물 위 뗏목) 손이 닿지 않는 곳에 떨어질 수 있다.
        private const float ScatterReach = 1.5f;

        /// <summary>
        /// 회수한 재료를 치운 물건과 줍는 사람 사이 바닥에 하나씩 떨어뜨린다(12-23 사용자: 도끼로 회수한 것은 바닥에 떨어지고 주워서 얻게).
        /// 바닥 아이템을 줍는 기능이 없는 씬이면 false(부르는 쪽이 가방에 바로 넣는다).
        /// </summary>
        public static bool TryScatter(IReadOnlyList<ResourceCost> costs, Vector3 target, Vector3 picker)
        {
            if (Handler == null) return false;
            Scatter(costs, target, picker, Handler);
            return true;
        }

        /// <summary>TryScatter와 같은 자리·모양으로 떨어뜨리되, 하나를 만드는 일은 drop이 한다(방장이 참가자 몫을 만들 때).</summary>
        public static void Scatter(IReadOnlyList<ResourceCost> costs, Vector3 target, Vector3 picker, Action<ResourceType, Vector3, Vector3> drop)
        {
            var toTarget = target - picker;
            toTarget.y = 0;
            float gap = toTarget.magnitude;
            var dir = gap > .01f ? toTarget / gap : Vector3.forward;
            var at = picker + dir * Mathf.Min(gap, ScatterReach) + Vector3.up;
            foreach (var cost in costs)
                for (int i = 0; i < cost.Amount; i++)
                {
                    var side = Quaternion.Euler(0, Random.Range(0f, 360f), 0) * Vector3.forward;
                    drop(cost.Type, at, side * Random.Range(.3f, .9f) + Vector3.up * Random.Range(1.5f, 2.5f));
                }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Handler = null;
    }
}
