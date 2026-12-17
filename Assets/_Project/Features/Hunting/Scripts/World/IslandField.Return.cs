using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 섬에 다시 들어온 사람을 나갔던 자리에 세운다. 로컬 멀티(NetworkSurvivor.Return)가 부른다.
    public sealed partial class IslandField
    {
        // 나간 사이 그 자리가 막혔으면 둘레에서 빈 곳을 찾는 거리(m).
        static readonly float[] ReturnRings = { 1f, 2f, 3.5f };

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
            spot = hit.point;
            if (BodyFits(spot)) return true;

            foreach (float ring in ReturnRings)
                for (int turn = 0; turn < 360; turn += 45)
                {
                    var near = hit.point + Quaternion.Euler(0f, turn, 0f) * Vector3.forward * ring;
                    if (GroundAt(near, out var ground) && Mathf.Abs(ground.y - hit.point.y) < 2f && BodyFits(ground))
                    {
                        spot = ground;
                        return true;
                    }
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
