using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 기믹 구조물 안의 정해진 자리(섬 생성이 구조물을 세울 때 채움). 다른 기능(사냥 등)이 그 자리에 무언가를 둘 때 읽는다.
    /// 예: 늑대 굴 안 둥지(새끼 늑대를 눕혀 둠, 12-17).
    /// </summary>
    public static class GimmickSpots
    {
        /// <summary>늑대 굴 안 둥지 바닥 가운데.</summary>
        public const string WolfDenNest = "wolfden.nest";

        private static readonly Dictionary<string, Vector3> Spots = new Dictionary<string, Vector3>();

        public static void Set(string key, Vector3 point) => Spots[key] = point;

        public static bool TryGet(string key, out Vector3 point) => Spots.TryGetValue(key, out point);

        // 생존자가 올라서지 못하는 구조물 겉면(12-17 사용자: 늑대 굴 위로 못 올라가게). 충돌체마다 구조물 가운데와 설 수 있는 가장 높은 발 높이(월드 y).
        private static readonly Dictionary<Collider, (Vector3 Center, float Top)> NoStands = new Dictionary<Collider, (Vector3, float)>();

        /// <summary>
        /// 이 충돌체 위에서는 top(월드 y)보다 높이 서지 못하게 한다. 생존자는 center에서 바깥쪽으로 미끄러져 내려온다.
        /// 같은 충돌체의 천장 밑(굴 안, UnderRoof)은 top보다 높아도 선다. 짐승은 속 빈 안쪽을 땅으로 걷는다(TryGetHollowFloor).
        /// </summary>
        public static void SetNoStand(Collider surface, Vector3 center, float top)
        {
            if (surface != null) NoStands[surface] = (center, top);
        }

        /// <summary>올라서지 못하는 면이면 true와 구조물 가운데, 설 수 있는 가장 높은 발 높이.</summary>
        public static bool TryGetNoStand(Collider surface, out Vector3 center, out float top)
        {
            if (surface != null && NoStands.TryGetValue(surface, out var v))
            {
                center = v.Center;
                top = v.Top;
                return true;
            }
            center = default;
            top = 0f;
            return false;
        }

        // 천장을 찾으려고 위로 재는 거리(m). 늑대 굴 천장은 굴 바닥에서 1.6~3.8m.
        private const float RoofReach = 8f;
        // 속 빈 구조물 안 바닥이 지형보다 높을 수 있는 한도(m). 늑대 굴 바닥 판 윗면은 지형에서 0.05~0.5m.
        private const float HollowFloorRise = .6f;

        /// <summary>
        /// feet(발 높이) 바로 위에 같은 구조물의 천장 밑면이 headroom(m)보다 높이 있으면 true(굴 안·입구 밑).
        /// 겉면(지붕·옆 비탈) 위에서는 위에 그 구조물이 없다. 굴 안 바닥은 높이와 상관없이 서게 할 때 쓴다(12-18).
        /// </summary>
        public static bool UnderRoof(Collider surface, Vector3 feet, float headroom)
        {
            if (surface == null || !surface.enabled) return false;
            var ray = new Ray(feet + Vector3.up * .05f, Vector3.up);
            return surface.Raycast(ray, out var roof, RoofReach) && roof.normal.y < 0f && roof.distance >= headroom;
        }

        /// <summary>
        /// ground(짐승이 땅으로 보는 지형 높이)가 올라서지 못하게 한 속 빈 구조물(늑대 굴) 안이면 true와 그 안 바닥(바닥 판 윗면)과 법선.
        /// 짐승은 지형만 땅으로 보므로 굴 안에서는 지형이 굴 바닥 판 속에 있고, 위를 덮은 지붕 때문에 바위 속으로 여겨 한 걸음도 못 갔다
        /// (12-18 사용자: 우두머리가 굴에 계속 낌). 위로 쏜 선이 천장 밑면에 닿고, 천장 밑에서 아래로 쏜 선이 ground 가까이에서 바닥에 닿으면
        /// 빈 굴 안이다. 벽(꽉 찬 곳) 속에서 쏘면 안쪽에서 겉면을 보게 되어(뒷면은 맞지 않음) 닿지 않는다. 천장까지 headroom(m)이 안 되면 빼놓는다.
        /// </summary>
        public static bool TryGetHollowFloor(Vector3 ground, float headroom, out Vector3 floor, out Vector3 normal)
        {
            floor = ground;
            normal = Vector3.up;
            foreach (var pair in NoStands)
            {
                var c = pair.Key;
                if (c == null || !c.enabled) continue;
                var b = c.bounds;
                if (ground.x < b.min.x || ground.x > b.max.x || ground.z < b.min.z || ground.z > b.max.z) continue;
                if (ground.y > b.max.y || ground.y < b.min.y - HollowFloorRise) continue;
                if (!c.Raycast(new Ray(ground + Vector3.up * .02f, Vector3.up), out var roof, b.max.y - ground.y + 1f) || roof.normal.y >= 0f) continue;
                float down = roof.point.y - ground.y + HollowFloorRise;
                if (!c.Raycast(new Ray(roof.point + Vector3.down * .02f, Vector3.down), out var bottom, down) || bottom.normal.y <= .5f) continue;
                if (bottom.point.y > ground.y + HollowFloorRise || roof.point.y - bottom.point.y < headroom) continue;
                // 지형이 바닥 판보다 높으면(바닥이 땅에 묻힘) 지형을 그대로 쓴다.
                if (bottom.point.y > ground.y)
                {
                    floor = new Vector3(ground.x, bottom.point.y, ground.z);
                    normal = bottom.normal;
                }
                return true;
            }
            return false;
        }

        public static void Clear()
        {
            Spots.Clear();
            NoStands.Clear();
        }

        // 도메인 리로드를 끈 에디터에서도 이전 플레이의 섬 자리가 남지 않게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Clear();
    }
}
