using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 열매·가지·잎을 다 따서 잠시 사라진 덤불 자리(12-11). 사냥(덤불)이 적고, 땅 파기(WorldGen)는 읽기만 한다.
    /// 덤불은 지형 나무라 사라져도 지형 데이터에는 크기 0으로 남아 있어서, 땅 파기가 "덤불이 있어서 못 판다"고 하지 않게 여기서 뺀다.
    /// 자리는 수평 위치를 4배 해 반올림한 칸(0.25m)으로 기억한다(덤불 이름과 같은 반올림).
    /// </summary>
    public static class ClearedBushes
    {
        static readonly HashSet<Vector2Int> cleared = new HashSet<Vector2Int>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => cleared.Clear();

        public static void Set(float x, float z, bool isCleared)
        {
            var key = KeyOf(x, z);
            if (isCleared) cleared.Add(key);
            else cleared.Remove(key);
        }

        /// <summary>그 자리(월드 x·z)의 덤불이 지금 사라져 있는지.</summary>
        public static bool Contains(float x, float z) => cleared.Count > 0 && cleared.Contains(KeyOf(x, z));

        public static void Clear() => cleared.Clear();

        static Vector2Int KeyOf(float x, float z) => new Vector2Int(Mathf.RoundToInt(x * 4f), Mathf.RoundToInt(z * 4f));
    }
}
