using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Construction;
using ProjectCE.Features.Inventory;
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

        static bool IsBuilt(Collider c) => Shelter.IsBuilt(c);

        /// <summary>
        /// ray가 distance 안에서 처음 닿는 지은 것(벽·문·목책·상자 등). 화살과 던진 창이 여기에 박힌다(12-28 사용자: 구조물을 뚫고 지나감).
        /// 짓는 중인 부지와 사람·짐승은 지나친다.
        /// </summary>
        static bool BuiltOnWay(Ray ray, out RaycastHit hit, float distance)
        {
            hit = default;
            bool found = false;
            int n = Physics.RaycastNonAlloc(ray, wallHits, distance, BuiltMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (found && wallHits[i].distance >= hit.distance || !IsBuilt(wallHits[i].collider)) continue;
                hit = wallHits[i];
                found = true;
            }
            return found;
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

        /// <summary>
        /// 동물이 사람을 알아챌 수 있는지: 두 점 사이를 나무·바위도, 지은 것(벽·문·목책·작업대·상자 등)도 가리지 않으면 true(12-23 사용자).
        /// 뛰는 소리도 이것으로 막는다. 우두머리 도약처럼 넘어 다니는 길은 나무·바위만 보는 ClearLine을 그대로 쓴다.
        /// </summary>
        internal bool InSight(Vector3 eye, Vector3 chest) => ClearLine(eye, chest) && !BuiltBetween(eye, chest);

        /// <summary>
        /// feet에 선 동물이 person에 선 사람을 알아챌 수 있는지. 사이로 보여도 지나갈 수 없는 목책·벽이 가로막으면 없는 사람으로 친다
        /// (12-23 사용자: 가둔 동물이 사람 쪽으로 밀거나 달아나다 목책에 끼였다). eye: 동물 눈높이.
        /// </summary>
        internal bool Aware(Vector3 feet, float eye, Vector3 person) =>
            InSight(feet + Vector3.up * eye, person + Vector3.up * 1.2f) && !Barred(feet, person);

        /// <summary>
        /// 두 발 자리 사이를 목책·벽·높은 가구가 가로막아 지나갈 수 없는지. 허리 높이(.65~1.1m)를 세로로 넓게 훑어,
        /// 비탈에서 목책 판자(.92m)가 조금 위아래로 어긋나도 잡는다. 낮은 상자·모닥불은 막는 것으로 치지 않는다.
        /// </summary>
        internal static bool Barred(Vector3 a, Vector3 b)
        {
            var way = b - a;
            float length = way.magnitude;
            if (length < 1e-3f) return false;
            way /= length;
            return BarredFrom(a, way, length) || BarredFrom(b, -way, length);
        }

        static bool BarredFrom(Vector3 feet, Vector3 way, float length) =>
            AnyBuilt(Physics.CapsuleCastNonAlloc(feet + Vector3.up * .75f, feet + Vector3.up * 1f, .1f, way, wallHits, length, BuiltMask, QueryTriggerInteraction.Ignore));

        // ---- 길을 막은 것 부수기 (12-23 사용자: 대머리 멧돼지와 우두머리 늑대는 앞을 막는 것을 부순다) ----
        // 걸음을 막는 것(WallAhead)과 같은 몸통 캡슐로 앞을 본다. 나무·바위는 부수지 않는다(박치기 바위 기믹, 돌진 뒤 휘청임이 그것으로 돌아간다).
        // 방장만 짐승을 움직이므로 방장에서만 불린다. 없어진 것은 회수와 같은 길(LocalBuildSync 등)로 모두에게 퍼진다.

        /// <summary>way 쪽 reach(m) 안에서 몸을 막는, 부술 수 있는 가장 가까운 지은 것.</summary>
        internal static bool FindSmash(Vector3 feet, Vector3 way, float reach, out MonoBehaviour target, out Vector3 at)
        {
            target = null;
            at = feet;
            way.y = 0;
            if (way.sqrMagnitude < 1e-6f) return false;
            way.Normalize();
            float nearest = float.MaxValue;
            var low = feet + Vector3.up * WallLow;
            int n = Physics.CapsuleCastNonAlloc(low, feet + Vector3.up * WallHigh, AnimalBody, way, wallHits, reach, BuiltMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var hit = wallHits[i];
                if (hit.distance >= nearest) continue;
                var point = hit.point;
                if (hit.distance <= 0 && point == Vector3.zero)
                {
                    // 이미 몸이 닿아 있는 것은 앞쪽에 있을 때만.
                    point = Near(hit.collider, low);
                    if (Vector3.Dot(point - low, way) <= 0) continue;
                }
                var found = Breakable(hit.collider);
                if (found == null) continue;
                nearest = hit.distance;
                target = found;
                at = point;
            }
            return target != null;
        }

        static MonoBehaviour Breakable(Collider c)
        {
            var site = c.GetComponentInParent<ConstructionSite>();
            if (site != null) return site.IsSolidConstruction ? site : null;
            // 누가 타고 있는 뗏목은 회수도 안 되므로 부수지 않는다.
            if (c.GetComponentInParent<FieldRaft>() is FieldRaft raft && raft != null && raft.Occupied) return null;
            return c.GetComponentInParent<IDemolishable>() as MonoBehaviour;
        }

        /// <summary>way 쪽 reach(m) 안에서 길을 막은 것 하나를 부순다. 재료는 돌려주지 않고, 상자 안의 물건은 바닥에 쏟아진다.</summary>
        internal static bool Smash(Vector3 feet, Vector3 way, float reach)
        {
            if (!FindSmash(feet, way, reach, out var target, out var at)) return false;
            var look = target.GetComponentInChildren<Renderer>();
            if (look != null) StrikeChips.Burst(at, way, look.sharedMaterial, 14, .12f);
            if (target is ConstructionSite site) BreakSite(site);
            else ((IDemolishable)target).Demolish();
            return true;
        }

        /// <summary>보통 늑대·멧돼지가 하나를 부수는 데 걸리는 시간(초, GDD 6-3)과, 막힌 채 부술 것도 못 찾으면 포기하는 시간.</summary>
        internal const float GnawSeconds = 20f, GnawIdle = 10f;

        /// <summary>길을 막은 것을 조금씩 부수는 시간. 물거나 들이받을 때마다 Strike를 부르고, true면 그때 부순다(Smash).</summary>
        internal struct GnawWatch
        {
            // 물기와 물기 사이가 이보다 벌어지면 처음부터 다시 센다(초).
            const float Break = 5f;
            float start, last;
            bool on;

            internal bool Strike(float now)
            {
                if (!on || now - last > Break) start = now;
                on = true;
                last = now;
                if (now - start < GnawSeconds) return false;
                on = false;
                return true;
            }
        }

        /// <summary>아직 부서지지 않은 것을 물거나 들이받을 때 조각을 조금 튀긴다.</summary>
        internal static void ChipWall(Vector3 feet, Vector3 way, float reach)
        {
            if (!FindSmash(feet, way, reach, out var target, out var at)) return;
            var look = target.GetComponentInChildren<Renderer>();
            if (look != null) StrikeChips.Burst(at, way, look.sharedMaterial, 4, .06f);
        }

        // 위에 얹힌 부품이 공중에 남지 않게 먼저 부순다. 목책은 붙은 판자까지 같이 없어진다(RemoveForPeer).
        static void BreakSite(ConstructionSite site)
        {
            foreach (var above in new List<ConstructionSite>(ConstructionSite.All))
                if (above != null && above != site && above.isActiveAndEnabled && above.Support == site) BreakSite(above);
            var controller = FindFirstObjectByType<ConstructionController>();
            if (controller != null) controller.RemoveForPeer(site, new List<ResourceCost>());
        }

        /// <summary>막힌 채 이만큼(초) 쫓거나 달아났으면 포기하고, 그 뒤 CalmAfter초 동안은 같은 사람에게 반응하지 않는다.</summary>
        internal const float GiveUpAfter = 3f, CalmAfter = 5f;
        // 달아나는데 이 반지름(m) 안을 GiveUpAfter초 동안 못 벗어나면 갇히거나 구석에 몰린 것이다. 트인 곳이면 어느 동물이든 이보다 멀리 간다.
        const float CornerRadius = 4f;

        internal struct CornerWatch
        {
            Vector3 anchor;
            float clock;
            bool on;

            internal void Reset() => on = false;

            /// <summary>달아나는 동안 매 프레임 부른다. 갇혀서 더 못 달아나면 true.</summary>
            internal bool Cornered(Vector3 at, float dt)
            {
                var gap = at - anchor;
                gap.y = 0;
                if (!on || gap.sqrMagnitude > CornerRadius * CornerRadius)
                {
                    on = true;
                    anchor = at;
                    clock = 0;
                    return false;
                }
                if ((clock += dt) < GiveUpAfter) return false;
                on = false;
                return true;
            }
        }

        /// <summary>두 점 사이를 지은 것이 가리면 true. 한쪽이 그 안에 있어도 보이게 양쪽에서 쏜다.</summary>
        internal static bool BuiltBetween(Vector3 a, Vector3 b)
        {
            var way = b - a;
            float length = way.magnitude;
            if (length < 1e-3f) return false;
            way /= length;
            return AnyBuilt(Physics.RaycastNonAlloc(a, way, wallHits, length, BuiltMask, QueryTriggerInteraction.Ignore))
                || AnyBuilt(Physics.RaycastNonAlloc(b, -way, wallHits, length, BuiltMask, QueryTriggerInteraction.Ignore));
        }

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
