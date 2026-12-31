using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Farming
{
    /// <summary>
    /// 상자와 공을 색깔별로 한 메시에 모은다. 작물 모델이 아직 없어 도형으로 그리는데, 도형마다 오브젝트를 만들면
    /// 밭 수십 칸이 렌더러 천 개가 넘어 느려진다. 같은 모양은 메시와 재질을 나눠 쓴다(<see cref="FarmModels"/>).
    /// </summary>
    internal sealed class ShapeMesh
    {
        private const int Sides = 8, Rings = 5;

        private sealed class Part
        {
            public readonly List<Vector3> Points = new List<Vector3>(), Normals = new List<Vector3>();
            public readonly List<int> Triangles = new List<int>();
        }

        private static readonly Dictionary<Color, Material> Materials = new Dictionary<Color, Material>();
        private static readonly Vector3[] Faces = { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };

        private readonly Dictionary<Color, Part> _parts = new Dictionary<Color, Part>();
        private readonly List<Color> _order = new List<Color>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Materials.Clear();

        public ShapeMesh Box(Vector3 center, Vector3 size, Color color, Quaternion? turn = null)
        {
            var part = Of(color);
            var rotation = turn ?? Quaternion.identity;
            foreach (var normal in Faces)
            {
                var side = new Vector3(normal.y, normal.z, normal.x);
                var up = Vector3.Cross(normal, side);
                int first = part.Points.Count;
                for (int i = 0; i < 4; i++)
                {
                    var corner = (normal + side * (i is 0 or 3 ? -1 : 1) + up * (i < 2 ? -1 : 1)) * .5f;
                    part.Points.Add(center + rotation * Vector3.Scale(corner, size));
                    part.Normals.Add(rotation * normal);
                }
                part.Triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
            }
            return this;
        }

        public ShapeMesh Ball(Vector3 center, Vector3 size, Color color)
        {
            var part = Of(color);
            int first = part.Points.Count;
            for (int r = 0; r <= Rings; r++)
                for (int s = 0; s <= Sides; s++)
                {
                    float tilt = Mathf.PI * r / Rings, around = 2 * Mathf.PI * s / Sides;
                    var way = new Vector3(Mathf.Sin(tilt) * Mathf.Cos(around), Mathf.Cos(tilt), Mathf.Sin(tilt) * Mathf.Sin(around));
                    part.Points.Add(center + Vector3.Scale(way, size) * .5f);
                    part.Normals.Add(way);
                }
            for (int r = 0; r < Rings; r++)
                for (int s = 0; s < Sides; s++)
                {
                    int a = first + r * (Sides + 1) + s, b = a + Sides + 1;
                    part.Triangles.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
                }
            return this;
        }

        public Mesh Build(string name, out Material[] materials)
        {
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            var mesh = new Mesh { name = name, subMeshCount = _order.Count, hideFlags = HideFlags.DontSave };
            foreach (var color in _order)
            {
                points.AddRange(_parts[color].Points);
                normals.AddRange(_parts[color].Normals);
            }
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            materials = new Material[_order.Count];
            int offset = 0;
            for (int i = 0; i < _order.Count; i++)
            {
                mesh.SetTriangles(_parts[_order[i]].Triangles, i, false, offset);
                offset += _parts[_order[i]].Points.Count;
                materials[i] = MaterialOf(_order[i]);
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        private Part Of(Color color)
        {
            if (_parts.TryGetValue(color, out var part)) return part;
            _order.Add(color);
            return _parts[color] = new Part();
        }

        private static Material MaterialOf(Color color)
        {
            if (Materials.TryGetValue(color, out var made) && made != null) return made;
            var source = RuntimeMaterials.Lit;
            if (source == null) return null;
            made = new Material(source) { name = "Farm " + ColorUtility.ToHtmlStringRGB(color), color = color, enableInstancing = true, hideFlags = HideFlags.DontSave };
            if (made.HasProperty("_Smoothness")) made.SetFloat("_Smoothness", .1f);
            return Materials[color] = made;
        }
    }
}
