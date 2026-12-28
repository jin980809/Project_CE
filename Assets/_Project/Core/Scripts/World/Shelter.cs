using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 쉼터 안인지 본다(GDD 7-1): 머리 위에 지붕이 있고 둘레 4면 중 3면 이상이 플레이어가 지은 것으로 막힌 곳.
    /// 체온(쉼터 +1.0°C), 침대 놓기, 동료 살리기(HP 100%)가 함께 쓴다. 나무·바위 밑은 쉼터가 아니다.
    /// </summary>
    public static class Shelter
    {
        // 건축물은 기본 레이어(0)에 있다.
        private const int BuiltMask = 1;
        private const float ChestHeight = 1f, RoofReach = 8f, WallReach = 8f;
        // 1m 벽 두 단이 모두 있어야 막힌 면이다. 한 단짜리 울타리는 벽이 아니다.
        private const float LowWall = .5f, HighWall = 1.4f;
        // 면마다 세 갈래로 보아 두 갈래가 막히면 막힌 면으로 친다(문틈·창 앞에 서도 판정이 흔들리지 않게).
        private const float Spread = 20f;
        private const int SidesNeeded = 3;

        private static readonly RaycastHit[] Hits = new RaycastHit[32];

        /// <summary>feet(바닥 점)에 선 사람이 쉼터 안에 있는지.</summary>
        public static bool Inside(Vector3 feet)
        {
            if (!Blocked(feet + Vector3.up * ChestHeight, Vector3.up, RoofReach)) return false;
            int open = 0;
            for (int side = 0; side < 4; side++)
                if (!Walled(feet, side * 90f) && ++open > 4 - SidesNeeded) return false;
            return true;
        }

        /// <summary>플레이어가 지은 것(다 지은 건설 부품이나 회수할 수 있는 시설)의 충돌체인지.</summary>
        public static bool IsBuilt(Collider c)
        {
            var part = c.GetComponentInParent<IConstructionTraversal>();
            return part != null ? part.IsSolidConstruction : c.GetComponentInParent<IDemolishable>() != null;
        }

        private static bool Walled(Vector3 feet, float yaw)
        {
            int blocked = 0;
            for (int i = -1; i <= 1; i++)
            {
                var way = Quaternion.Euler(0f, yaw + i * Spread, 0f) * Vector3.forward;
                if (Blocked(feet + Vector3.up * LowWall, way, WallReach) && Blocked(feet + Vector3.up * HighWall, way, WallReach)) blocked++;
            }
            return blocked >= 2;
        }

        private static bool Blocked(Vector3 from, Vector3 way, float reach)
        {
            int n = Physics.RaycastNonAlloc(from, way, Hits, reach, BuiltMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (IsBuilt(Hits[i].collider)) return true;
            return false;
        }
    }
}
