using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 기믹 구조물 안의 정해진 자리(섬 생성이 구조물을 세울 때 채움). 다른 기능(사냥 등)이 그 자리에 무언가를 둘 때 읽는다.
    /// 예: 늑대 굴 안 둥지(새끼 늑대를 눕혀 둠, 12-17).
    /// </summary>
    public static class GimmickSpots
    {
        /// <summary>늑대 굴 안 둥지 바닥 가운데.</summary>
        public const string WolfDenNest = "wolfden.nest";

        private static readonly Dictionary<string, Vector3> Spots = new Dictionary<string, Vector3>();

        public static void Set(string key, Vector3 point) => Spots[key] = point;

        public static bool TryGet(string key, out Vector3 point) => Spots.TryGetValue(key, out point);

        // 생존자가 올라서지 못하는 구조물 겉면(12-17 사용자: 늑대 굴 위로 못 올라가게). 충돌체마다 구조물 가운데와 설 수 있는 가장 높은 발 높이(월드 y).
        private static readonly Dictionary<Collider, (Vector3 Center, float Top)> NoStands = new Dictionary<Collider, (Vector3, float)>();

        /// <summary>이 충돌체 위에서는 top(월드 y)보다 높이 서지 못하게 한다. 생존자는 center에서 바깥쪽으로 미끄러져 내려온다.</summary>
        public static void SetNoStand(Collider surface, Vector3 center, float top)
        {
            if (surface != null) NoStands[surface] = (center, top);
        }

        /// <summary>올라서지 못하는 면이면 true와 구조물 가운데, 설 수 있는 가장 높은 발 높이.</summary>
        public static bool TryGetNoStand(Collider surface, out Vector3 center, out float top)
        {
            if (surface != null && NoStands.TryGetValue(surface, out var v))
            {
                center = v.Center;
                top = v.Top;
                return true;
            }
            center = default;
            top = 0f;
            return false;
        }

        public static void Clear()
        {
            Spots.Clear();
            NoStands.Clear();
        }

        // 도메인 리로드를 끈 에디터에서도 이전 플레이의 섬 자리가 남지 않게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Clear();
    }
}
