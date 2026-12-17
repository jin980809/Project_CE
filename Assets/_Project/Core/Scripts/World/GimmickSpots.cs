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

        public static void Clear() => Spots.Clear();

        // 도메인 리로드를 끈 에디터에서도 이전 플레이의 섬 자리가 남지 않게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Spots.Clear();
    }
}
