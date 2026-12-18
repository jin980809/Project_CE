using System;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 구조물에서 떨어진 것(둥지 등)이 땅에 부딪힌 자리. 사냥(생존자)이 받아 그 둘레의 내 생존자에게 피해를 준다.
    /// 떨어지는 일 자체는 모든 PC에서 같이 일어나므로 각 PC가 자기 생존자만 본다(방장에게 묻지 않음).
    /// </summary>
    public static class WorldHazards
    {
        /// <summary>point 둘레 radius(m) 안에 있으면 damage만큼 다친다.</summary>
        public static event Action<Vector3, float, float> Impact;

        public static void RaiseImpact(Vector3 point, float radius, float damage) => Impact?.Invoke(point, radius, damage);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Impact = null;
    }
}
