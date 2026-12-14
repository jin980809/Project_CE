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

        /// <summary>height(월드 y) 근처 줄기의 가운데. 그 높이에 줄기가 없으면 false.</summary>
        public static bool TryCenter(Collider[] colliders, float height, out Vector3 center)
        {
            const float Band = .4f;
            var sum = Vector3.zero;
            int count = 0;
            foreach (var c in colliders)
            {
                if (!(c is MeshCollider trunk) || trunk.sharedMesh == null || !trunk.sharedMesh.isReadable) continue;
                var matrix = trunk.transform.localToWorldMatrix;
                foreach (var v in trunk.sharedMesh.vertices)
                {
                    var p = matrix.MultiplyPoint3x4(v);
                    if (Mathf.Abs(p.y - height) > Band) continue;
                    sum += p;
                    count++;
                }
            }
            center = count > 0 ? sum / count : default;
            center.y = height;
            return count > 0;
        }
    }
}
