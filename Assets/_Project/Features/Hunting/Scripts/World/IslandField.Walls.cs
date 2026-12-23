using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 동물이 플레이어가 지은 것(통나무 묶음·문·목책·판자·작업대·상자 등)에 막히게 하는 부분(12-22 사용자: 벽·목책을 뚫고 들어옴).
    // 동물 걸음은 자연물 레이어(HuntWorld.ObstacleMask)만 봐서, 기본 레이어(0)인 건축물은 없는 것처럼 지나갔다.
    // 기본 레이어에는 생존자·쓰러진 몸·떨어진 물건도 섞여 있어, 레이어가 아니라 건축물인지(컴포넌트)로 가린다.
    // 나무처럼 자연물 레이어로 옮기지 않은 것은 카메라 가림 숨기기·화살·채집이 그 레이어를 나무와 바위로 알기 때문이다.
    public sealed partial class IslandField
    {
        const int BuiltMask = 1;
        // 짐승 몸통을 세운 캡슐로 본다: 발에서 .3~1.2m. 목책 판자(0.43m·0.92m 높이)는 걸리고, 바닥에 깐 묶음은 넘어 걷는다.
        const float WallLow = .5f, WallHigh = 1f;
        static readonly RaycastHit[] wallHits = new RaycastHit[32];
        static readonly Collider[] wallOverlaps = new Collider[32];

        static bool IsBuilt(Collider c)
        {
            var part = c.GetComponentInParent<IConstructionTraversal>();
            return part != null ? part.IsSolidConstruction : c.GetComponentInParent<IDemolishable>() != null;
        }

        static bool AnyBuilt(int count)
        {
            for (int i = 0; i < count; i++)
                // 처음부터 겹쳐 있던 것(거리 0)은 막는 것으로 치지 않는다(끼인 짐승이 빠져나오게, LeavesWall이 다룸).
                if ((wallHits[i].distance > 0 || wallHits[i].point != Vector3.zero) && IsBuilt(wallHits[i].collider)) return true;
            return false;
        }

        static bool WallAhead(Vector3 feet, Vector3 way, float reach) =>
            AnyBuilt(Physics.CapsuleCastNonAlloc(feet + Vector3.up * WallLow, feet + Vector3.up * WallHigh, AnimalBody, way, wallHits, reach, BuiltMask, QueryTriggerInteraction.Ignore));

        // 이미 건축물에 몸이 걸쳐 있으면(동물 자리에 지은 경우 등) 더 파고드는 걸음만 막는다.
        static bool LeavesWall(Vector3 from, Vector3 to)
        {
            int n = Physics.OverlapCapsuleNonAlloc(from + Vector3.up * WallLow, from + Vector3.up * WallHigh, AnimalBody, wallOverlaps, BuiltMask, QueryTriggerInteraction.Ignore);
            Vector3 a = from + Vector3.up * WallLow, b = to + Vector3.up * WallLow;
            for (int i = 0; i < n; i++)
            {
                var c = wallOverlaps[i];
                if (!IsBuilt(c)) continue;
                if ((Near(c, b) - b).sqrMagnitude < (Near(c, a) - a).sqrMagnitude - 1e-5f) return false;
            }
            return true;
        }

        // 오목한 메시(목책 기둥)는 가까운 점을 못 재므로 감싸는 상자로 본다.
        static Vector3 Near(Collider c, Vector3 at) => c is MeshCollider mesh && !mesh.convex ? c.bounds.ClosestPoint(at) : c.ClosestPoint(at);

        // 이 땅에 선 짐승 몸이 건축물과 겹치면 true.
        static bool InWall(Vector3 ground)
        {
            int n = Physics.OverlapCapsuleNonAlloc(ground + Vector3.up * WallLow, ground + Vector3.up * WallHigh, AnimalBody, wallOverlaps, BuiltMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (IsBuilt(wallOverlaps[i])) return true;
            return false;
        }

        /// <summary>
        /// 두 사람·짐승의 발 자리 사이를 벽이 가로막는지. 낮은 상자·작업대 너머로는 물 수 있게, 무릎 높이와 가슴 높이가 모두 막혀야 벽으로 본다.
        /// 짐승이 벽에 붙어 있으면 한쪽에서 쏜 것이 그 벽을 못 보므로 양쪽에서 본다.
        /// </summary>
        internal bool WallBetween(Vector3 a, Vector3 b) => WallAt(a, b, WallLow) && WallAt(a, b, WallHigh);

        static bool WallAt(Vector3 a, Vector3 b, float height)
        {
            a.y += height;
            b.y += height;
            var way = b - a;
            float length = way.magnitude;
            if (length < 1e-3f) return false;
            way /= length;
            return AnyBuilt(Physics.SphereCastNonAlloc(a, .15f, way, wallHits, length, BuiltMask, QueryTriggerInteraction.Ignore))
                || AnyBuilt(Physics.SphereCastNonAlloc(b, .15f, -way, wallHits, length, BuiltMask, QueryTriggerInteraction.Ignore));
        }

        // 쥐·토끼처럼 작은 짐승: 바닥 가까이에서 앞을 본다(목책 판자 밑으로는 지나간다).
        static bool SmallWallAhead(Vector3 feet, Vector3 way, float reach)
        {
            way.y = 0;
            return way.sqrMagnitude > 1e-8f
                && AnyBuilt(Physics.SphereCastNonAlloc(feet + Vector3.up * .15f, .06f, way.normalized, wallHits, reach, BuiltMask, QueryTriggerInteraction.Ignore));
        }
    }
}
