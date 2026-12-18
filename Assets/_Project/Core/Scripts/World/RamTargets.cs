using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 돌진하는 멧돼지가 들이받을 수 있는 구조물(박치기 바위, GDD 4-1). 섬 생성이 바위를 등록하고,
    /// 사냥(멧돼지)이 돌진할 때마다 <see cref="TryRam"/>으로 앞에 있는지 묻는다. 멧돼지는 방장 PC에서만 움직이므로 방장에서만 불린다.
    /// </summary>
    public static class RamTargets
    {
        public interface ITarget
        {
            /// <summary>바닥 가운데(월드).</summary>
            Vector3 Center { get; }

            /// <summary>들이받히는 둘레 반지름(m, 수평).</summary>
            float Radius { get; }

            /// <summary>멧돼지가 from에서 heading 쪽으로 들이받았다.</summary>
            void Rammed(Vector3 from, Vector3 heading);
        }

        private static readonly List<ITarget> Targets = new List<ITarget>();

        public static void Add(ITarget target)
        {
            if (target != null && !Targets.Contains(target)) Targets.Add(target);
        }

        public static void Remove(ITarget target) => Targets.Remove(target);

        /// <summary>point에서 평면 거리 range 안에 들이받을 구조물이 있으면 true. 그 서식지 멧돼지를 대머리 멧돼지로 낼지 정할 때 쓴다(12-17).</summary>
        public static bool AnyNear(Vector3 point, float range)
        {
            foreach (var t in Targets)
            {
                var d = t.Center - point;
                d.y = 0;
                if (d.sqrMagnitude <= range * range) return true;
            }
            return false;
        }

        /// <summary>
        /// 주둥이(nose)가 heading(수평) 쪽 구조물 둘레에서 reach(m) 안에 닿았으면 그 구조물에 들이받았다고 알리고 true.
        /// 비스듬히 스치는 것(앞이 아닌 쪽)은 들이받은 것으로 보지 않는다.
        /// </summary>
        public static bool TryRam(Vector3 nose, Vector3 heading, float reach)
        {
            heading.y = 0f;
            if (heading.sqrMagnitude < 1e-6f || Targets.Count == 0) return false;
            heading.Normalize();
            foreach (var t in Targets)
            {
                var to = t.Center - nose;
                to.y = 0f;
                float gap = to.magnitude - t.Radius;
                if (gap > reach || Vector3.Dot(to.normalized, heading) < .6f) continue;
                t.Rammed(nose, heading);
                return true;
            }
            return false;
        }

        /// <summary>
        /// 유도 판정: 돌진하는 멧돼지 주둥이(nose)가 앞쪽(heading에서 maxAngle° 안) 구조물 둘레에서 commitGap(m) 안으로 들어왔을 때,
        /// 생존자(player)가 아직 그 구조물 둘레에서 playerNear(m) 안에 있으면 그 구조물 가운데(center)를 돌려주고 true.
        /// 멧돼지는 이때부터 구조물을 노려 끝까지 들이받는다(생존자가 막판에 비켜도 박음). 생존자가 그보다 먼저 멀리 비켰으면 false.
        /// </summary>
        public static bool TryLure(Vector3 nose, Vector3 heading, Vector3 player, float commitGap, float playerNear, float maxAngle, out Vector3 center)
        {
            center = default;
            heading.y = 0f;
            if (heading.sqrMagnitude < 1e-6f || Targets.Count == 0) return false;
            heading.Normalize();
            float minDot = Mathf.Cos(maxAngle * Mathf.Deg2Rad);
            foreach (var t in Targets)
            {
                var to = t.Center - nose;
                to.y = 0f;
                float gap = to.magnitude - t.Radius;
                if (gap > commitGap || Vector3.Dot(to.normalized, heading) < minDot) continue;
                var fromRock = player - t.Center;
                fromRock.y = 0f;
                if (fromRock.magnitude - t.Radius > playerNear) continue;
                center = t.Center;
                return true;
            }
            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Targets.Clear();
    }
}
