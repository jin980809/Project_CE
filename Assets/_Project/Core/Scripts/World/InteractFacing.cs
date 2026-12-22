using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// E·좌클릭 상호작용 대상을 캐릭터 정면 기준으로 고르는 공용 판정(12-11).
    /// 예전에는 방향 상관없이 가장 가까운 것(또는 카메라가 가리키는 것)을 골라서, 몸이 뒤돌아 있어도 뒤의 물건에 안내가 떴다.
    /// 내 몸(<see cref="SetBody"/>, 사냥 IslandField가 등록)이 보는 쪽 <see cref="Angle"/>도 안에 있어야 대상이 된다.
    /// 바로 붙어 있으면(가장자리까지 <see cref="TouchGap"/>m 안) 더 넓게(<see cref="TouchAngle"/>도) 본다. 큰 물건 옆에 서면 가운데가 옆으로 가기 때문.
    /// 판정 자리(position)가 내 몸 자리가 아니면(방장이 다른 사람 자리로 재는 것 등) 막지 않는다.
    /// </summary>
    public static class InteractFacing
    {
        /// <summary>몸이 보는 방향에서 좌우로 이만큼(도) 안이면 정면으로 본다.</summary>
        public const float Angle = 70f;

        /// <summary>바로 붙어 있을 때 정면으로 보는 각(도).</summary>
        public const float TouchAngle = 110f;

        /// <summary>가장자리까지 이만큼(m) 안이면 붙어 있다고 본다.</summary>
        public const float TouchGap = .6f;

        // 판정 자리가 내 몸에서 이만큼(m) 넘게 떨어져 있으면 내 판정이 아니라고 본다.
        const float SelfTolerance = .75f;

        static Transform body;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => body = null;

        /// <summary>이 PC에서 조작하는 몸(없으면 null). 기믹 연출처럼 내 생존자 자리가 필요한 곳이 읽는다.</summary>
        public static Transform Body => body;

        /// <summary>이 PC에서 조작하는 몸. 없으면(등록 전) 방향을 보지 않는다.</summary>
        public static void SetBody(Transform t) => body = t;

        public static void ClearBody(Transform t)
        {
            if (body == t) body = null;
        }

        /// <summary>
        /// position(내 몸 자리)에서 target이 정면에 있는지. gap은 target 물건 가장자리까지 거리(m, 모르면 음수 → 붙어 있지 않다고 봄).
        /// 몸이 거의 target 위에 있으면 true.
        /// </summary>
        public static bool Faces(Vector3 position, Vector3 target, float gap = -1f)
        {
            if (body == null) return true;
            var at = body.position;
            var self = position - at;
            self.y = 0f;
            if (self.sqrMagnitude > SelfTolerance * SelfTolerance) return true;
            var forward = body.forward;
            forward.y = 0f;
            var toward = target - at;
            toward.y = 0f;
            if (forward.sqrMagnitude < 1e-6f || toward.sqrMagnitude < .04f) return true;
            float limit = gap >= 0f && gap <= TouchGap ? TouchAngle : Angle;
            return Vector3.Angle(forward, toward) <= limit;
        }

        /// <summary>몸이 보는 방향과 target 방향 사이의 각(도). 몸이 거의 target 위에 있으면 0(<see cref="Faces"/>와 같은 기준).</summary>
        public static float AngleTo(Vector3 target)
        {
            if (body == null) return 0f;
            var forward = body.forward;
            forward.y = 0f;
            var toward = target - body.position;
            toward.y = 0f;
            return forward.sqrMagnitude < 1e-6f || toward.sqrMagnitude < .04f ? 0f : Vector3.Angle(forward, toward);
        }

        /// <summary>내 몸에서 target까지 수평 거리(m).</summary>
        public static float DistanceTo(Vector3 target)
        {
            if (body == null) return 0f;
            var gap = target - body.position;
            gap.y = 0f;
            return gap.magnitude;
        }
    }
}
