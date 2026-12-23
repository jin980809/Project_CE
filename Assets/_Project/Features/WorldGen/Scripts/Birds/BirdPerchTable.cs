using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 나무마다 새가 앉는 가지 자리(12-22 기획 C36). 판다누스만 쓴다: 가지가 잎 밖으로 드러나 있어 작은 새가 밖에서 보인다.
    /// 참나무는 가지가 모두 잎에 가려 새가 보이지 않고, 야자는 앉을 가지가 없다.
    /// Blender에서 LOD0 가지 윗면 중 둘레에서 잘 보이는 곳을 골랐다. 값은 나무 기준 좌표(배율 1, m)다. Blender (x, y, z) → Unity (-x, z, -y).
    /// </summary>
    public static class BirdPerchTable
    {
        private static readonly Dictionary<string, Vector3[]> Seats = new Dictionary<string, Vector3[]>
        {
            ["PN_Pandanace1_Harvest"] = new[] { new Vector3(-2.29f, 2.90f, -0.74f) },
            ["PN_Pandanace2_Harvest"] = new[] { new Vector3(-1.91f, 3.00f, 0.96f) },
            ["PN_Pandanace3_Harvest"] = new[]
            {
                new Vector3(2.44f, 3.45f, 0.37f), new Vector3(2.02f, 3.53f, 1.51f), new Vector3(0.34f, 4.38f, -2.75f),
            },
        };

        public static bool TryGet(string prefab, out Vector3[] seats) => Seats.TryGetValue(prefab, out seats);
    }
}
