using ProjectCE.Core;
using ProjectCE.Features.Construction;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 섬에 다시 들어온 사람을 나갔던 자리에 세운다. 로컬 멀티(NetworkSurvivor.Return)가 부른다.
    public sealed partial class IslandField
    {
        // 나간 사이 그 자리가 막혔으면 둘레에서 빈 곳을 찾는 거리(m).
        static readonly float[] ReturnRings = { 0f, .7f, 1.2f, 1.8f, 2.5f, 3.5f, 5f };
        const int ReturnSpokes = 12;
        // 바닥을 찾아 내려다보기 시작하는 높이(m, 발에서). 뒤의 것은 그 자리에 집을 높게 지어 바닥이 발보다 위에 있을 때.
        static readonly float[] ReturnLifts = { 1f, 2.5f, 4f };
        static readonly RaycastHit[] returnHits = new RaycastHit[16];

        /// <summary>처음 선 자리를 기억했는지. 그 전에 옮기면 옮긴 자리가 거점으로 잡힌다.</summary>
        public bool StartKnown => spawnKnown && body != null;

        /// <summary>나갔던 자리(발 위치)와 보던 방향으로 옮긴다. 그 자리에 설 수 없으면 가까운 빈 곳, 그것도 없으면 깨어나는 자리.</summary>
        public void ReturnTo(Vector3 feet, float yaw)
        {
            var spot = TrySafeSpot(feet, out var safe) ? safe : WakePoint();
            knock = Vector3.zero;
            TeleportPlayer(spot);
            _player.rotation = Quaternion.Euler(0f, yaw, 0f);
            snapCamera = true;
        }

        // feet 자리 또는 바로 곁에서 설 수 있는 곳. 없으면 false.
        bool TrySafeSpot(Vector3 feet, out Vector3 spot)
        {
            // 방금 되살린 건축물의 충돌체까지 보이게 한다. 내 몸은 검사에 걸리지 않게 잠깐 끈다.
            Physics.SyncTransforms();
            body.enabled = false;
            bool found = FindSafeSpot(feet, out spot);
            body.enabled = true;
            return found;
        }

        bool FindSafeSpot(Vector3 feet, out Vector3 spot)
        {
            spot = feet;
            // 헤엄치던 자리면 그대로 물에 들어간다.
            if (DeepWaterAt(feet, out _)) return true;

            // 사다리·뗏목·점프 중이었으면 떨어져 다치지 않게 바로 아래 바닥에 세운다.
            if (!Physics.Raycast(feet + Vector3.up, Vector3.down, out var hit, 400f, standMask, QueryTriggerInteraction.Ignore))
                return false;
            if (DeepWaterAt(hit.point, out float surface))
            {
                spot = new Vector3(feet.x, surface - 1.2f, feet.z);
                return true;
            }
            // 예전에는 땅만 찾아, 마룻바닥 위에서는 옆으로 비키지 못하고 상자 위나 속에서 깨어났다(12-23 사용자).
            // 이제 지은 바닥도 찾고, 상자·작업대·침대 위와 모닥불 위에는 세우지 않는다. 벽을 넘지 않는 가까운 곳이 먼저다.
            var from = feet;
            // 사다리·점프 중이던 사람은 바로 아래 바닥 둘레에서 찾는다.
            if (hit.point.y < feet.y - 1f) from = hit.point;
            for (int pass = 0; pass < 2; pass++)
                foreach (float lift in ReturnLifts)
                    foreach (float ring in ReturnRings)
                        for (int spoke = 0; spoke < (ring > 0f ? ReturnSpokes : 1); spoke++)
                        {
                            var near = from + Quaternion.Euler(0f, spoke * 360f / ReturnSpokes, 0f) * Vector3.forward * ring;
                            if (!StandingFloor(near + Vector3.up * lift, lift + 2f, out var floor) || !BodyFits(floor)) continue;
                            // 가까이 내려다볼 때는 낮은 벽 꼭대기를 바닥으로 고르지 않는다.
                            if (lift <= 1f && floor.y > from.y + .6f) continue;
                            if (pass == 0 && ring > 0f && BoardBetween(from + Vector3.up, floor + Vector3.up)) continue;
                            spot = floor;
                            return true;
                        }
            return false;
        }

        // above에서 reach(m) 아래까지 가장 먼저 닿는 것이 설 만한 바닥이면 true.
        bool StandingFloor(Vector3 above, float reach, out Vector3 floor)
        {
            floor = default;
            if (!Physics.Raycast(above, Vector3.down, out var hit, reach, standMask, QueryTriggerInteraction.Ignore)) return false;
            floor = hit.point;
            if (hit.normal.y < Mathf.Cos(SlopeLimit * Mathf.Deg2Rad) || DeepWaterAt(floor, out _)) return false;
            // 가구 위에는 세우지 않는다(통나무 묶음만 바닥이 된다).
            var built = hit.collider.GetComponentInParent<IDemolishable>();
            if (built != null && !(built is PlacedBoard)) return false;
            foreach (var c in camps)
                if (c.Blocks(floor)) return false;
            return true;
        }

        // 두 점 사이를 통나무 벽·문·구조물이 막는지(가구는 지나쳐도 된다).
        static bool BoardBetween(Vector3 a, Vector3 b)
        {
            var way = b - a;
            float length = way.magnitude;
            if (length < 1e-3f) return false;
            int n = Physics.RaycastNonAlloc(a, way / length, returnHits, length, BuiltMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = returnHits[i].collider;
                if (IsBuilt(c) && (c.GetComponentInParent<PlacedBoard>() != null || c.GetComponentInParent<ConstructionSite>() != null)) return true;
            }
            return false;
        }

        // 발이 이 높이면 헤엄치는 깊이인지.
        bool DeepWaterAt(Vector3 feet, out float surface)
        {
            surface = 0f;
            return waterMap != null
                && (waterMap.TryGetPondColumn(feet, out surface, out float depth) || waterMap.TryGetWaterColumn(feet, out surface, out depth))
                && depth >= SwimExitDepth && surface - feet.y >= .75f;
        }

        // 바닥·벽에 살짝 닿은 것은 괜찮게 몸보다 조금 작게 잰다.
        bool BodyFits(Vector3 feet)
        {
            float radius = BodyRadius * .8f;
            return !Physics.CheckCapsule(feet + Vector3.up * (radius + .2f), feet + Vector3.up * (BodyHeight - radius), radius,
                _obstacleLayers | 1, QueryTriggerInteraction.Ignore);
        }
    }
}
