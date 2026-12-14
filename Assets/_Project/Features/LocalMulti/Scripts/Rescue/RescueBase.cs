using ProjectCE.Features.Construction;
using ProjectCE.Features.Hunting;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 기절한 동료를 깨울 수 있는 거점인지(방장 판정). 거점은 다 지은 쉼터(텐트) 둘레이고,
    /// 쉼터를 짓기 전에는 처음 자리 둘레다(솔로로 깨어나는 자리와 같은 규칙, K03).
    /// 거점 시스템(K-04, IBaseZone)이 생기면 그쪽 판정으로 바꾼다(docs/INVENTORY_INTERFACE.md 7장).
    /// </summary>
    internal static class RescueBase
    {
        private const string ShelterId = "tent";
        // 쉼터 가운데·처음 자리에서 거점으로 치는 거리(m). 처음 자리는 자리 번호만큼 옆으로 벌어져 있어 더 넓게 본다.
        private const float ShelterRadius = 6f, StartRadius = 10f;
        private const float HeightRange = 4f;

        internal static bool Contains(Vector3 point, IslandField field)
        {
            bool shelter = false;
            foreach (var site in ConstructionSite.All)
            {
                if (site == null || !site.IsComplete || site.Blueprint.Id != ShelterId) continue;
                shelter = true;
                if (Within(point, site.transform.position, ShelterRadius)) return true;
            }
            return !shelter && field != null && Within(point, field.StartPoint, StartRadius);
        }

        private static bool Within(Vector3 point, Vector3 center, float radius)
        {
            var gap = point - center;
            if (Mathf.Abs(gap.y) > HeightRange) return false;
            gap.y = 0f;
            return gap.sqrMagnitude <= radius * radius;
        }
    }
}
