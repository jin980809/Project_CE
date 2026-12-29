using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 어떤 자리가 지붕 아래인지, 쉼터(지붕 + 둘레 3면 이상, GDD 7-1)인지 본다. 생존자·모닥불·횃불이 같은 기준을 쓴다.
    /// 지은 것(기본 레이어의 움직이지 않는 것)과 땅(굴·바위 처마)만 막아 준다. 나무 같은 자연물은 비가 새므로 뺀다.
    /// </summary>
    public static class WeatherCover
    {
        // 지붕으로 치는 높이, 벽으로 치는 거리(m). 6m 폭 집 한쪽 끝에 서도 맞은편 벽이 잡히게 한다.
        private const float RoofHeight = 6f, WallReach = 8f;
        // 선 하나로 보면 지붕 틈이나 벽 이음새에 걸릴 수 있어 조금씩 옆에서도 본다.
        private const float RoofSpread = .3f;
        private const int RoofNeeded = 3, SidesNeeded = 3;
        // 벽은 한 면을 여러 갈래로 나눠 보고, 갈래마다 낮은 곳·허리·위쪽 셋 중 둘이 막혀야 막힌 것으로 친다.
        // 그래서 창문은 벽으로 치고, 문 구멍(위만 막힘)이나 낮은 가구·울타리(아래만 막힘)는 벽으로 치지 않는다.
        private const int FanSteps = 2, FanNeeded = 3, HeightsNeeded = 2;
        private const float FanAngle = 18f, LowDrop = .8f, HighRise = 1.1f, RoofGap = .4f;
        private const int Mask = 1 | (1 << WorldLayers.Ground);

        private static readonly Vector3[] Sides = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        /// <summary>
        /// at의 자리. roofFrom은 at에서 지붕을 보기 시작하는 높이, wallFrom은 벽을 보는 가운데(허리) 높이(m). self 밑의 충돌체는 세지 않는다.
        /// </summary>
        public static CoverKind At(Vector3 at, float roofFrom, float wallFrom, Transform self = null)
        {
            var head = at + Vector3.up * roofFrom;
            int covered = 0;
            float roof = float.MaxValue;
            for (int i = -1; i < Sides.Length; i++)
            {
                if (!Blocked(head + (i < 0 ? Vector3.zero : Sides[i] * RoofSpread), Vector3.up, RoofHeight, self, out float up)) continue;
                covered++;
                roof = Mathf.Min(roof, roofFrom + up);
            }
            if (covered < RoofNeeded) return CoverKind.Open;

            // 지붕이 낮으면 지붕 위에서 벽을 찾지 않게 그 밑에서 본다.
            float middle = Mathf.Min(wallFrom, roof - RoofGap), high = Mathf.Min(wallFrom + HighRise, roof - RoofGap);
            var waist = at + Vector3.up * middle;
            var low = at + Vector3.up * (middle - LowDrop);
            var top = at + Vector3.up * high;
            int closed = 0;
            foreach (var side in Sides)
            {
                int walls = 0;
                for (int k = -FanSteps; k <= FanSteps; k++)
                {
                    var way = Quaternion.Euler(0f, k * FanAngle, 0f) * side;
                    int heights = 0;
                    if (Blocked(low, way, WallReach, self, out _)) heights++;
                    if (Blocked(waist, way, WallReach, self, out _)) heights++;
                    if (Blocked(top, way, WallReach, self, out _)) heights++;
                    if (heights >= HeightsNeeded) walls++;
                }
                if (walls >= FanNeeded) closed++;
            }
            return closed >= SidesNeeded ? CoverKind.Shelter : CoverKind.Roof;
        }

        private static bool Blocked(Vector3 from, Vector3 direction, float distance, Transform self, out float nearest)
        {
            nearest = float.MaxValue;
            int count = Physics.RaycastNonAlloc(from, direction, Hits, distance, Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (Hits[i].distance < nearest && Solid(Hits[i].collider, self)) nearest = Hits[i].distance;
            return nearest < float.MaxValue;
        }

        // 사람·동물·굴러다니는 물건은 비바람을 막아 주지 않는다.
        private static bool Solid(Collider hit, Transform self) =>
            hit != null && hit.attachedRigidbody == null && !(hit is CharacterController) && (self == null || !hit.transform.IsChildOf(self))
            && hit.GetComponentInParent<CharacterController>() == null && hit.GetComponentInParent<Animator>() == null;
    }
}
