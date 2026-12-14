using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 횃불을 꽂을 바닥·벽 찾기. 땅과 건축물은 충돌체로, 가까운 나무·바위는 보이는 모델의 삼각형으로 잰다.
    // 나무 충돌체는 밑동에 세운 캡슐이라 기울어진 야자에서는 줄기와 멀리 떨어져 있고, 그것에 붙이면 횃불이 공중에 뜬다.
    static class SurfaceProbe
    {
        internal struct Hit
        {
            public Vector3 Point, Normal;
            public float Distance;
            public Collider Collider;

            /// <summary>나무·바위 같은 자연물인지.</summary>
            public bool Natural => Collider != null && Collider.gameObject.layer == WorldLayers.Obstacle;
        }

        struct Part
        {
            public Collider Owner;
            public Renderer Renderer;
            public Vector3[] Positions;
            public int[][] Triangles;
            // 나무면 줄기로 쓰는 서브메시만 true. null이면 전부.
            public bool[] Use;
        }

        internal const int Mask = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);
        // 이 거리(m) 안의 나무·바위만 보이는 모양으로 잰다. 기울어진 줄기는 밑동이 조금 멀 수 있다.
        const float NearRadius = 6f;
        // 나무껍질·바위의 잔 굴곡에 방향이 튀지 않게 이 반지름(m) 안의 면을 평균한다.
        const float SmoothRadius = .25f;
        const string TrunkCollider = "TrunkCollider";
        static readonly string[] TrunkWords = { "bark", "trunk", "wood", "stem", "stalk" };

        // 물가에서 이만큼(m)까지는 물로 본다(자루 굵기와 물결만큼).
        const float ShoreMargin = .15f;

        /// <summary>섬의 물 지도. IslandField가 넣는다.</summary>
        internal static System.Func<IWaterMap> Water;

        /// <summary>그 자리가 바다나 연못 위(또는 속)인지. level은 서 있는 땅 높이: 연못은 이 높이와 비슷한 것만 본다.</summary>
        internal static bool OverWater(Vector3 at, float level)
        {
            if (at.y <= IslandField.ShoreHeight) return true;
            var map = Water?.Invoke();
            if (map == null) return false;
            return map.TryFindShore(new Vector3(at.x, Mathf.Min(at.y, level), at.z), ShoreMargin, out _, out _);
        }

        static readonly RaycastHit[] hits = new RaycastHit[64];
        static readonly Collider[] around = new Collider[64];
        static readonly List<Part> parts = new List<Part>();
        static readonly HashSet<Collider> replaced = new HashSet<Collider>();
        static readonly HashSet<Transform> seen = new HashSet<Transform>();

        /// <summary>ray가 처음 닿는 움직이지 않는 면. near 둘레의 나무·바위는 보이는 모양으로 잰다.</summary>
        internal static bool Cast(Vector3 near, Ray ray, float length, out Hit hit)
        {
            hit = new Hit { Distance = length };
            bool found = false;
            Gather(near);
            int count = Physics.RaycastNonAlloc(ray, hits, length, Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var c = hits[i].collider;
                if (hits[i].distance >= hit.Distance || replaced.Contains(c) || Moves(c)) continue;
                hit = new Hit { Point = hits[i].point, Normal = hits[i].normal, Distance = hits[i].distance, Collider = c };
                found = true;
            }
            int bestPart = -1;
            float side = 1;
            for (int p = 0; p < parts.Count; p++)
            {
                if (!parts[p].Renderer.bounds.IntersectRay(ray, out float enter) || enter >= hit.Distance) continue;
                if (!Trace(parts[p], ray, ref hit, ref side)) continue;
                bestPart = p;
                found = true;
            }
            if (bestPart >= 0) hit.Normal = Smooth(parts[bestPart], hit, ray.direction, side);
            parts.Clear();
            return found;
        }

        /// <summary>움직이는 것(사람, 동물, 문짝, 물리로 구르는 것).</summary>
        static bool Moves(Collider c) =>
            c is CharacterController || c.attachedRigidbody != null || c.GetComponentInParent<IMovingSurface>() != null;

        /// <summary>충돌체가 딸린 물건(나무 한 그루, 바위 하나).</summary>
        internal static Transform RootOf(Collider c)
        {
            var node = c.GetComponentInParent<ResourceNode>();
            if (node != null) return node.transform;
            if (c.name == TrunkCollider && c.transform.parent != null) return c.transform.parent;
            var group = c.GetComponentInParent<LODGroup>();
            return group != null ? group.transform : c.transform;
        }

        static void Gather(Vector3 near)
        {
            parts.Clear();
            replaced.Clear();
            seen.Clear();
            int count = Physics.OverlapSphereNonAlloc(near, NearRadius, around, 1 << WorldLayers.Obstacle, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var c = around[i];
                if (Moves(c)) continue;
                // 보이는 메시를 그대로 쓰는 충돌체는 이미 정확하다.
                if (c is MeshCollider exact && c.TryGetComponent<MeshFilter>(out var own) && own.sharedMesh == exact.sharedMesh) continue;
                var root = RootOf(c);
                if (!seen.Add(root)) { if (HasPart(root)) replaced.Add(c); continue; }
                if (AddParts(root, c)) replaced.Add(c);
            }
        }

        static bool HasPart(Transform root)
        {
            foreach (var part in parts)
                if (part.Renderer.transform.IsChildOf(root)) return true;
            return false;
        }

        static bool AddParts(Transform root, Collider owner)
        {
            // 가장 자세한 모양만 잰다(낮은 LOD·빌보드는 겹쳐 있고 모양이 다르다).
            var group = root.GetComponentInChildren<LODGroup>();
            var lods = group != null ? group.GetLODs() : null;
            var renderers = lods != null && lods.Length > 0 ? lods[0].renderers : root.GetComponentsInChildren<Renderer>();
            bool any = false;
            foreach (var renderer in renderers)
            {
                if (!(renderer is MeshRenderer) || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                if (!renderer.TryGetComponent<MeshFilter>(out var filter)) continue;
                if (!ModelGeometry.TryRead(filter.sharedMesh, out var positions, out var triangles)) continue;
                parts.Add(new Part { Owner = owner, Renderer = renderer, Positions = positions, Triangles = triangles, Use = TrunkOnly(renderer, triangles.Length) });
                any = true;
            }
            return any;
        }

        // 나무는 잎에 걸지 않고 줄기에만 건다. 줄기 재질을 못 찾으면(바위 등) 전부 쓴다.
        static bool[] TrunkOnly(Renderer renderer, int count)
        {
            var materials = renderer.sharedMaterials;
            bool[] use = null;
            for (int s = 0; s < count && s < materials.Length; s++)
            {
                if (materials[s] == null) continue;
                string name = materials[s].name.ToLowerInvariant();
                foreach (var word in TrunkWords)
                {
                    if (!name.Contains(word)) continue;
                    if (use == null) use = new bool[count];
                    use[s] = true;
                    break;
                }
            }
            return use;
        }

        // 모델 좌표로 옮긴 선과 삼각형의 교차. 방향을 정규화하지 않아 거리(t)는 월드 거리 그대로다.
        static bool Trace(Part part, Ray ray, ref Hit hit, ref float side)
        {
            var toLocal = part.Renderer.worldToLocalMatrix;
            Vector3 from = toLocal.MultiplyPoint3x4(ray.origin), dir = toLocal.MultiplyVector(ray.direction);
            var v = part.Positions;
            bool found = false;
            for (int s = 0; s < part.Triangles.Length; s++)
            {
                var t = part.Triangles[s];
                if (t == null || part.Use != null && !part.Use[s]) continue;
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 a = v[t[i]], ab = v[t[i + 1]] - a, ac = v[t[i + 2]] - a;
                    var h = Vector3.Cross(dir, ac);
                    float det = Vector3.Dot(ab, h);
                    if (det == 0) continue;
                    float inv = 1 / det;
                    var o = from - a;
                    float u = inv * Vector3.Dot(o, h);
                    if (u < 0 || u > 1) continue;
                    var q = Vector3.Cross(o, ab);
                    float w = inv * Vector3.Dot(dir, q);
                    if (w < 0 || u + w > 1) continue;
                    float distance = inv * Vector3.Dot(ac, q);
                    if (distance <= 0 || distance >= hit.Distance) continue;
                    hit = new Hit { Point = ray.GetPoint(distance), Distance = distance, Collider = part.Owner };
                    side = Vector3.Dot(WorldCross(part, a, ab, ac), ray.direction) < 0 ? 1 : -1;
                    found = true;
                }
            }
            return found;
        }

        static Vector3 WorldCross(Part part, Vector3 a, Vector3 ab, Vector3 ac)
        {
            var m = part.Renderer.localToWorldMatrix;
            return Vector3.Cross(m.MultiplyVector(ab), m.MultiplyVector(ac));
        }

        // 닿은 곳 둘레에서 이쪽을 보는 면들의 넓이 가중 평균 방향.
        static Vector3 Smooth(Part part, Hit hit, Vector3 direction, float side)
        {
            var m = part.Renderer.localToWorldMatrix;
            var v = part.Positions;
            var sum = Vector3.zero;
            for (int s = 0; s < part.Triangles.Length; s++)
            {
                var t = part.Triangles[s];
                if (t == null || part.Use != null && !part.Use[s]) continue;
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                    if ((m.MultiplyPoint3x4((a + b + c) / 3) - hit.Point).sqrMagnitude > SmoothRadius * SmoothRadius) continue;
                    var n = side * WorldCross(part, a, b - a, c - a);
                    if (Vector3.Dot(n, direction) < 0) sum += n;
                }
            }
            // 삼각형이 커서 가운데가 모두 멀면 선이 온 쪽을 본다.
            return sum.sqrMagnitude > 1e-12f ? sum.normalized : -direction;
        }
    }
}
