using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 벨 수 있는 나무의 충돌체를 보이는 줄기 모양 그대로 만든다(12-14 사용자 요청).
    /// 밑동에 세운 캡슐(ColliderFit)은 기울어진 야자에서 줄기와 벌어져, 화살·횃불이 허공에 박히고 정작 줄기는 통과했다.
    /// 게임을 시작할 때 만들어서 씬에 미리 놓아 둔 섬에도 똑같이 적용되고, 씬 파일에는 메시가 저장되지 않는다.
    /// 줄기 재질만 쓰므로 잎은 지나간다. 모델마다 한 번만 만들어 같은 나무끼리 같이 쓴다.
    /// </summary>
    internal static class TrunkColliders
    {
        private const string HolderName = "TrunkCollider";
        private static readonly string[] TrunkWords = { "trunk", "bark" };
        private static readonly Dictionary<Mesh, Mesh> Shapes = new Dictionary<Mesh, Mesh>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetShapes() => Shapes.Clear();

        /// <summary>나무 모양(가장 자세한 LOD)의 줄기마다 충돌체를 만든다. 줄기를 못 찾거나 못 읽으면 null이고 아무것도 바꾸지 않는다.</summary>
        public static Collider[] Build(IEnumerable<Renderer> renderers)
        {
            List<Collider> made = null;
            foreach (var renderer in renderers)
            {
                if (!(renderer is MeshRenderer) || !renderer.TryGetComponent<MeshFilter>(out var filter)) continue;
                var shape = ShapeOf(filter.sharedMesh, renderer);
                if (shape == null) continue;
                var holder = new GameObject(HolderName) { layer = renderer.gameObject.layer };
                holder.transform.SetParent(renderer.transform, false);
                var collider = holder.AddComponent<MeshCollider>();
                collider.sharedMesh = shape;
                (made ??= new List<Collider>()).Add(collider);
            }
            return made?.ToArray();
        }

        private static Mesh ShapeOf(Mesh mesh, Renderer renderer)
        {
            if (mesh == null) return null;
            if (Shapes.TryGetValue(mesh, out var shape)) return shape;
            shape = Cut(mesh, renderer.sharedMaterials);
            Shapes[mesh] = shape;
            return shape;
        }

        // 줄기 재질의 삼각형만 남긴 메시.
        private static Mesh Cut(Mesh mesh, Material[] materials)
        {
            if (!System.Array.Exists(materials, IsTrunk) || !ModelGeometry.TryRead(mesh, out var positions, out var triangles)) return null;
            var points = new List<Vector3>();
            var index = new List<int>();
            var moved = new Dictionary<int, int>();
            for (int s = 0; s < triangles.Length && s < materials.Length; s++)
            {
                if (triangles[s] == null || !IsTrunk(materials[s])) continue;
                foreach (int i in triangles[s])
                {
                    if (!moved.TryGetValue(i, out int to))
                    {
                        moved[i] = to = points.Count;
                        points.Add(positions[i]);
                    }
                    index.Add(to);
                }
            }
            if (index.Count == 0) return null;
            var cut = new Mesh { name = mesh.name + " trunk" };
            if (points.Count > 65535) cut.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            cut.SetVertices(points);
            cut.SetTriangles(index, 0);
            return cut;
        }

        private static bool IsTrunk(Material material)
        {
            if (material == null) return false;
            string name = material.name.ToLowerInvariant();
            foreach (var word in TrunkWords)
                if (name.Contains(word)) return true;
            return false;
        }

        /// <summary>
        /// height(월드 y)에서 줄기를 가로로 자른 단면의 가운데. 그 높이에 줄기가 없으면 false.
        /// 정점이 아니라 면을 자른다: 폴리곤을 줄인 참나무는 손 높이에 정점이 하나도 없어 줄기를 못 찾고 멀리서 캐졌다(12-22).
        /// 갈라진 나무(판다누스)는 가운데가 줄기 사이 허공이 되므로 가장 가까운 껍질을 쓴다.
        /// </summary>
        public static bool TryCenter(Collider[] colliders, float height, out Vector3 center)
        {
            var sum = Vector3.zero;
            float total = 0f;
            Cuts.Clear();
            foreach (var c in colliders)
            {
                if (!(c is MeshCollider trunk) || trunk.sharedMesh == null || !trunk.sharedMesh.isReadable) continue;
                var matrix = trunk.transform.localToWorldMatrix;
                var points = trunk.sharedMesh.vertices;
                for (int i = 0; i < points.Length; i++) points[i] = matrix.MultiplyPoint3x4(points[i]);
                var index = trunk.sharedMesh.triangles;
                for (int i = 0; i + 2 < index.Length; i += 3)
                {
                    if (!Slice(points[index[i]], points[index[i + 1]], points[index[i + 2]], height, out var from, out var to)) continue;
                    // 잘린 선의 길이만큼 쳐서, 면이 잘게 나뉜 쪽으로 가운데가 쏠리지 않게 한다.
                    float length = Vector3.Distance(from, to);
                    sum += (from + to) * (.5f * length);
                    total += length;
                    Cuts.Add((from, to));
                }
            }
            bool found = total > 1e-4f;
            center = found ? sum / total : default;
            center.y = height;
            if (found && !Inside(center)) center = NearestCut(center);
            return found;
        }

        // 마지막으로 자른 단면의 선들. 매번 새 리스트를 만들지 않도록 재사용한다.
        private static readonly List<(Vector3 From, Vector3 To)> Cuts = new List<(Vector3, Vector3)>();

        // 단면의 선이 point를 둘러싸는지(한쪽으로 그은 선이 홀수 번 만나면 안).
        private static bool Inside(Vector3 point)
        {
            bool inside = false;
            foreach (var (a, b) in Cuts)
                if (a.z > point.z != b.z > point.z && point.x < (b.x - a.x) * (point.z - a.z) / (b.z - a.z) + a.x) inside = !inside;
            return inside;
        }

        private static Vector3 NearestCut(Vector3 point)
        {
            var best = point;
            float nearest = float.PositiveInfinity;
            foreach (var (a, b) in Cuts)
            {
                var along = b - a;
                float t = along.sqrMagnitude > 1e-10f ? Mathf.Clamp01(Vector3.Dot(point - a, along) / along.sqrMagnitude) : 0f;
                var on = a + along * t;
                float distance = (on - point).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                best = on;
            }
            return best;
        }

        // 삼각형이 높이 height의 수평면과 만나는 선. 만나지 않으면 false.
        private static bool Slice(Vector3 a, Vector3 b, Vector3 c, float height, out Vector3 from, out Vector3 to)
        {
            from = to = default;
            bool aUp = a.y > height, bUp = b.y > height, cUp = c.y > height;
            if (aUp == bUp && bUp == cUp) return false;
            // 혼자 다른 쪽에 있는 꼭짓점에서 나머지 둘로 가는 변이 잘린다.
            Vector3 alone = bUp == cUp ? a : aUp == cUp ? b : c;
            Vector3 one = bUp == cUp ? b : a, two = aUp == bUp ? b : c;
            from = Vector3.Lerp(alone, one, (height - alone.y) / (one.y - alone.y));
            to = Vector3.Lerp(alone, two, (height - alone.y) / (two.y - alone.y));
            return true;
        }
    }
}
