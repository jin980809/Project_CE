using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 작업대·보관 상자·모닥불처럼 바닥에 두는 가구의 자리 찾기(12-23). 1m 칸 가운데에만 놓던 것을 바꿔 좁은 집 안에서도 쉽게 놓이게 한다.
    /// - 벽을 가리키면 등을 벽에 붙이고 앞이 방 안쪽을 본다. 창밖이나 먼 곳을 가리키면 그쪽으로 손이 닿는 데까지만 간다.
    /// - 그 자리가 막혔으면 가까운 순서로 빈자리를 찾는다. 벽 너머로는 넘어가지 않는다.
    /// - 방향은 90° 단위(집이 x·z 축에 나란함), R로 더 돌린다.
    /// 놓을 수 있는지는 시설의 CheckSpot이 정한다.
    /// </summary>
    internal sealed class FurnitureSpot
    {
        private const float SearchRadius = 1.3f, SearchStep = .15f;
        // 빈자리를 새로 찾는 간격(초). 그 사이에는 찾아 둔 자리가 아직 되는지만 본다.
        private const float SearchGap = .05f;
        // 벽 너머인지 보는 높이(발 기준). 작업대(.8m)보다 높고 창 아래 벽 1단(1m)보다 낮다.
        private const float LookHeight = .92f;
        private const float WallGap = .03f;
        // 상자(.6m) 위에 얹히지 않게 하는 높이 차.
        private const float MaxRise = .5f;
        private const int Mask = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);
        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static readonly List<Vector2> Offsets = MakeOffsets();

        private bool _hasFacing, _found;
        private float _facing, _yaw, _nextSearch;
        private Vector3 _spot;
        private string _reason;

        public void Clear()
        {
            _hasFacing = _found = false;
            _nextSearch = 0f;
            _reason = null;
        }

        /// <summary>half: 가구의 반 크기(가로, 앞뒤).</summary>
        public bool Find(IFacilityBuilder builder, Ray ray, bool hasHit, in RaycastHit hit, Transform person, float turn, float reach, Vector2 half,
            out Vector3 spot, out Quaternion rotation, out string reason)
        {
            var feet = person.position;
            var target = Target(ray, hasHit, hit, person, reach, out var wall);
            float yaw = Facing(wall.sqrMagnitude > .01f ? wall : Planar(feet - target)) + turn;
            rotation = Quaternion.Euler(0f, yaw, 0f);
            if (wall.sqrMagnitude > .01f)
            {
                // 벽에서 가구 두께의 반만큼 떼어 등을 붙인다.
                float depth = Mathf.Abs(Vector3.Dot(wall, rotation * Vector3.right)) * half.x + Mathf.Abs(Vector3.Dot(wall, rotation * Vector3.forward)) * half.y;
                target += wall * (depth + WallGap);
            }

            if (Try(builder, target, rotation, person, reach, out spot, out reason)) return Keep(spot, yaw);
            if (Time.time < _nextSearch && Mathf.Approximately(yaw, _yaw))
            {
                if (_found && Planar(_spot - target).magnitude <= SearchRadius && Try(builder, _spot, rotation, person, reach, out spot, out _)) return true;
                if (!_found)
                {
                    spot = target;
                    reason = _reason;
                    return false;
                }
            }
            _nextSearch = Time.time + SearchGap;
            foreach (var offset in Offsets)
                if (Try(builder, target + new Vector3(offset.x, 0f, offset.y), rotation, person, reach, out spot, out _)) return Keep(spot, yaw);
            _found = false;
            _yaw = yaw;
            _reason = reason;
            spot = target;
            return false;
        }

        private bool Keep(Vector3 spot, float yaw)
        {
            _found = true;
            _spot = spot;
            _yaw = yaw;
            return true;
        }

        private static bool Try(IFacilityBuilder builder, Vector3 at, Quaternion rotation, Transform person, float reach, out Vector3 floor, out string reason)
        {
            floor = at;
            if (Planar(at - person.position).magnitude > reach)
            {
                reason = "너무 멀어요 (" + reach.ToString("0.#") + "m 안에 놓기)";
                return false;
            }
            if (!builder.CheckSpot(at, rotation, person, out floor, out reason)) return false;
            if (floor.y - person.position.y > MaxRise)
            {
                reason = "다른 물체 위에는 놓을 수 없어요";
                return false;
            }
            if (!Blocked(person, floor, out _)) return true;
            reason = "벽 너머에는 놓을 수 없어요";
            return false;
        }

        // 조준한 곳을 내 발 높이의 바닥 자리로 바꾼다. 벽이면 wall에 벽이 보는 쪽(수평)을 준다.
        private static Vector3 Target(Ray ray, bool hasHit, in RaycastHit hit, Transform person, float reach, out Vector3 wall)
        {
            var feet = person.position;
            wall = Vector3.zero;
            var ahead = Planar(ray.direction);
            ahead = ahead.sqrMagnitude > 1e-4f ? ahead.normalized : person.forward;
            Vector3 at;
            bool steep = hasHit && Mathf.Abs(hit.normal.y) < .7f;
            if (steep || hasHit && hit.point.y < feet.y + 1.2f)
            {
                at = hit.point;
                if (steep) wall = Planar(hit.normal).normalized;
            }
            // 지붕이나 하늘: 발 높이 바닥 어디를 가리키는지로 본다.
            else if (ray.direction.y < -.05f) at = ray.GetPoint((feet.y - ray.origin.y) / ray.direction.y);
            else at = feet + ahead * reach;

            var to = Planar(at - feet);
            float most = reach - .1f;
            if (to.magnitude > most)
            {
                to = to.normalized * most;
                wall = Vector3.zero;
            }
            at = new Vector3(feet.x + to.x, Mathf.Clamp(at.y, feet.y - .6f, feet.y + .6f), feet.z + to.z);
            if (steep) at.y = feet.y;
            // 나와 그 자리 사이에 벽이 있으면 그 벽 앞까지만.
            if (Blocked(person, at, out var block))
            {
                at = new Vector3(block.point.x, feet.y, block.point.z);
                wall = Planar(block.normal).normalized;
            }
            return at;
        }

        private static bool Blocked(Transform person, Vector3 at, out RaycastHit nearest)
        {
            nearest = default;
            var from = person.position + Vector3.up * LookHeight;
            var way = Planar(at - from);
            float length = way.magnitude, best = float.PositiveInfinity;
            if (length < .01f) return false;
            int count = Physics.RaycastNonAlloc(from, way / length, Hits, length, Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = Hits[i];
                // 비탈(윗면)은 벽이 아니다.
                if (hit.distance >= best || Mathf.Abs(hit.normal.y) >= .7f || hit.transform.IsChildOf(person) || hit.collider.attachedRigidbody != null && !hit.collider.attachedRigidbody.isKinematic) continue;
                best = hit.distance;
                nearest = hit;
            }
            return best < float.PositiveInfinity;
        }

        // 90° 단위 방향. 경계에서 왔다 갔다 하지 않게 55° 넘게 벗어나야 바꾼다.
        private float Facing(Vector3 front)
        {
            if (front.sqrMagnitude < 1e-4f) return _facing;
            float raw = Mathf.Atan2(front.x, front.z) * Mathf.Rad2Deg;
            if (!_hasFacing || Mathf.Abs(Mathf.DeltaAngle(raw, _facing)) > 55f) _facing = Mathf.Round(raw / 90f) * 90f;
            _hasFacing = true;
            return _facing;
        }

        private static Vector3 Planar(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private static List<Vector2> MakeOffsets()
        {
            var offsets = new List<Vector2>();
            int n = Mathf.CeilToInt(SearchRadius / SearchStep);
            for (int x = -n; x <= n; x++)
                for (int z = -n; z <= n; z++)
                {
                    var offset = new Vector2(x, z) * SearchStep;
                    if ((x != 0 || z != 0) && offset.magnitude <= SearchRadius) offsets.Add(offset);
                }
            offsets.Sort((a, b) => a.sqrMagnitude.CompareTo(b.sqrMagnitude));
            return offsets;
        }
    }
}
