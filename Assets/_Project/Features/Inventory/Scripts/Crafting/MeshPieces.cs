using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 한 덩어리 모델을 서로 떨어진 조각(돌 하나, 장작 하나)으로 나눠 하나씩 보이게 한다.
    /// 매듭·못처럼 작은 조각은 가장 가까운 큰 조각에 붙인다. 읽을 수 없는(Read/Write 꺼진) 메시는 렌더러째로 한 조각이다.
    /// </summary>
    public sealed class MeshPieces : System.IDisposable
    {
        // 모델에서 가장 긴 변의 이 비율보다 작은 조각은 따로 세지 않는다.
        private const float SmallShare = .16f;
        // 이 거리(메시 크기 비율) 안의 꼭짓점은 같은 점으로 본다. 각진 모델은 면마다 꼭짓점이 따로 있다.
        private const float WeldShare = 1f / 1500f;
        // 가운데 높이가 이만큼(m)씩 다르면 다른 층으로 보고, 같은 층은 둘레를 따라 놓는다.
        private const float LayerHeight = .15f;

        private sealed class Piece
        {
            public Renderer Source;
            public Bounds Bounds;
            public List<int>[] Triangles;
            public GameObject Shown;
            public Renderer Whole;
        }

        private readonly List<Piece> _pieces = new List<Piece>();
        private readonly List<Mesh> _meshes = new List<Mesh>();

        public int Count => _pieces.Count;

        /// <summary>root에서 켜져 있는 렌더러를 나눈다. 자리·재질을 다 정한 뒤에 부른다.</summary>
        public void Split(GameObject root)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled) continue;
                var mesh = renderer.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
                if (mesh != null && mesh.isReadable) Collect(renderer, mesh);
                else _pieces.Add(new Piece { Source = renderer, Whole = renderer, Bounds = renderer.bounds });
            }
            JoinSmall();
            if (_pieces.Count < 2)
            {
                _pieces.Clear();
                return;
            }
            Sort();
            foreach (var piece in _pieces)
                if (piece.Whole == null) Build(piece);
            foreach (var piece in _pieces)
                if (piece.Whole == null) piece.Source.enabled = false;
        }

        /// <summary>앞에서부터 count개만 보인다.</summary>
        public void Show(int count)
        {
            for (int i = 0; i < _pieces.Count; i++)
            {
                if (_pieces[i].Whole != null) _pieces[i].Whole.enabled = i < count;
                else _pieces[i].Shown.SetActive(i < count);
            }
        }

        public void Dispose()
        {
            foreach (var mesh in _meshes) if (mesh != null) Object.Destroy(mesh);
            _meshes.Clear();
            _pieces.Clear();
        }

        // 꼭짓점을 함께 쓰는 삼각형끼리 묶는다.
        private void Collect(Renderer renderer, Mesh mesh)
        {
            var vertices = mesh.vertices;
            var size = mesh.bounds.size;
            float cell = Mathf.Max(1e-6f, Mathf.Max(size.x, size.y, size.z) * WeldShare);
            var firsts = new Dictionary<Vector3Int, int>();
            var parent = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var key = Vector3Int.RoundToInt(vertices[i] / cell);
                if (!firsts.TryGetValue(key, out int first)) firsts.Add(key, first = i);
                parent[i] = first;
            }
            int Find(int i)
            {
                while (parent[i] != i) i = parent[i] = parent[parent[i]];
                return i;
            }

            var triangles = new int[mesh.subMeshCount][];
            for (int s = 0; s < triangles.Length; s++)
            {
                var t = triangles[s] = mesh.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    parent[Find(t[i + 1])] = Find(t[i]);
                    parent[Find(t[i + 2])] = Find(t[i]);
                }
            }

            var matrix = renderer.localToWorldMatrix;
            var byRoot = new Dictionary<int, Piece>();
            for (int s = 0; s < triangles.Length; s++)
            {
                var t = triangles[s];
                for (int i = 0; i < t.Length; i++)
                {
                    int root = Find(t[i]);
                    var point = matrix.MultiplyPoint3x4(vertices[t[i]]);
                    if (!byRoot.TryGetValue(root, out var piece))
                    {
                        piece = new Piece { Source = renderer, Bounds = new Bounds(point, Vector3.zero), Triangles = new List<int>[triangles.Length] };
                        for (int k = 0; k < triangles.Length; k++) piece.Triangles[k] = new List<int>();
                        byRoot.Add(root, piece);
                        _pieces.Add(piece);
                    }
                    piece.Bounds.Encapsulate(point);
                    piece.Triangles[s].Add(t[i]);
                }
            }
        }

        private void JoinSmall()
        {
            if (_pieces.Count < 2) return;
            var all = _pieces[0].Bounds;
            foreach (var piece in _pieces) all.Encapsulate(piece.Bounds);
            float small = Longest(all) * SmallShare;
            var big = _pieces.FindAll(p => p.Whole != null || Longest(p.Bounds) >= small);
            if (big.Count == 0) return;
            foreach (var piece in _pieces)
            {
                if (big.Contains(piece)) continue;
                Piece near = null;
                float best = float.MaxValue;
                foreach (var other in big)
                {
                    if (other.Whole != null || other.Source != piece.Source) continue;
                    float distance = other.Bounds.SqrDistance(piece.Bounds.center);
                    if (distance >= best) continue;
                    best = distance;
                    near = other;
                }
                // 붙일 큰 조각이 없으면 그대로 한 부품으로 둔다(보이지 않게 되면 안 됨).
                if (near == null) big.Add(piece);
                else for (int s = 0; s < piece.Triangles.Length; s++) near.Triangles[s].AddRange(piece.Triangles[s]);
            }
            _pieces.Clear();
            _pieces.AddRange(big);
        }

        private static float Longest(Bounds bounds) => Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);

        private void Sort()
        {
            var all = _pieces[0].Bounds;
            foreach (var piece in _pieces) all.Encapsulate(piece.Bounds);
            (int layer, float angle) Key(Piece p)
            {
                var away = p.Bounds.center - all.center;
                return (Mathf.FloorToInt((p.Bounds.center.y - all.min.y) / LayerHeight), Mathf.Atan2(away.z, away.x));
            }
            _pieces.Sort((a, b) => Key(a).CompareTo(Key(b)));
        }

        // 꼭짓점은 조각이 쓰는 것만 옮긴다.
        private void Build(Piece piece)
        {
            var source = piece.Source.GetComponent<MeshFilter>().sharedMesh;
            var vertices = source.vertices;
            var normals = source.normals;
            var uvs = source.uv;
            var map = new Dictionary<int, int>();
            var newVertices = new List<Vector3>();
            var newNormals = new List<Vector3>();
            var newUvs = new List<Vector2>();
            var mesh = new Mesh { name = "Install piece", subMeshCount = piece.Triangles.Length };
            foreach (var list in piece.Triangles)
                for (int i = 0; i < list.Count; i++)
                {
                    int old = list[i];
                    if (!map.TryGetValue(old, out int index))
                    {
                        map.Add(old, index = newVertices.Count);
                        newVertices.Add(vertices[old]);
                        if (normals.Length > 0) newNormals.Add(normals[old]);
                        if (uvs.Length > 0) newUvs.Add(uvs[old]);
                    }
                    list[i] = index;
                }
            mesh.indexFormat = source.indexFormat;
            mesh.SetVertices(newVertices);
            if (newNormals.Count > 0) mesh.SetNormals(newNormals);
            if (newUvs.Count > 0) mesh.SetUVs(0, newUvs);
            for (int s = 0; s < piece.Triangles.Length; s++) mesh.SetTriangles(piece.Triangles[s], s);
            mesh.RecalculateBounds();
            _meshes.Add(mesh);

            piece.Shown = new GameObject("Piece", typeof(MeshFilter), typeof(MeshRenderer)) { layer = piece.Source.gameObject.layer };
            piece.Shown.transform.SetParent(piece.Source.transform, false);
            piece.Shown.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = piece.Shown.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = piece.Source.sharedMaterials;
            renderer.shadowCastingMode = piece.Source.shadowCastingMode;
        }
    }
}
