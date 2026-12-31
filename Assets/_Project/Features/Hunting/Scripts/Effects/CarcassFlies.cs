using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 썩는 사체 둘레를 도는 파리(12-31). 파리마다 오브젝트를 만들지 않고 메시 하나에 모아 그린다.
    /// 매 프레임 <see cref="Add"/>로 사체 자리를 넣고 <see cref="Draw"/>를 부른다. 보이기만 하는 것이라 PC마다 달라도 된다.
    /// </summary>
    public sealed class CarcassFlies : System.IDisposable
    {
        const int MaxFlies = 80;
        const float HalfSize = .011f;
        static readonly Color Dark = new Color(.05f, .05f, .04f, .95f);

        readonly GameObject holder;
        readonly Mesh mesh;
        readonly Material material;
        readonly List<Vector3> points = new List<Vector3>(MaxFlies);
        readonly List<Vector3> vertices = new List<Vector3>(MaxFlies * 4);
        readonly List<Color> colors = new List<Color>(MaxFlies * 4);
        readonly int[] triangles = new int[MaxFlies * 6];
        bool shown;

        public CarcassFlies()
        {
            for (int i = 0; i < MaxFlies; i++)
            {
                int v = i * 4, t = i * 6;
                triangles[t] = triangles[t + 3] = v;
                triangles[t + 1] = v + 1;
                triangles[t + 2] = triangles[t + 4] = v + 2;
                triangles[t + 5] = v + 3;
            }
            mesh = new Mesh { name = "CarcassFlies" };
            mesh.MarkDynamic();
            // Sprites/Default는 빌드에 늘 들어가고 꼭짓점 색을 그대로 쓴다.
            var shader = Shader.Find("Sprites/Default");
            material = shader != null ? new Material(shader) : null;
            holder = new GameObject("CarcassFlies");
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = holder.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = material != null;
        }

        /// <summary>center 둘레 radius(m) 안을 도는 파리 count마리. seed가 다르면 다르게 난다.</summary>
        public void Add(Vector3 center, float radius, int count, float seed)
        {
            float t = Time.time;
            for (int i = 0; i < count && points.Count < MaxFlies; i++)
            {
                // 빠르기가 다른 사인을 겹쳐, 도는 것처럼 보이지 않고 이리저리 난다.
                float k = seed + i * 7.13f;
                float x = Mathf.Sin(t * (2.1f + i * .23f) + k) + .45f * Mathf.Sin(t * 5.7f + k * 2.3f);
                float z = Mathf.Cos(t * (1.8f + i * .31f) + k * 1.7f) + .45f * Mathf.Sin(t * 6.3f + k * 3.1f);
                float y = .5f + .35f * Mathf.Sin(t * (2.6f + i * .17f) + k * 1.3f) + .15f * Mathf.Sin(t * 8.1f + k);
                points.Add(center + new Vector3(x * radius * .7f, y * radius, z * radius * .7f));
            }
        }

        public void Draw(Quaternion view)
        {
            if (points.Count == 0)
            {
                if (shown) mesh.Clear();
                shown = false;
                return;
            }
            shown = true;
            vertices.Clear();
            colors.Clear();
            Vector3 right = view * Vector3.right * HalfSize, up = view * Vector3.up * HalfSize;
            foreach (var p in points)
            {
                vertices.Add(p - right - up);
                vertices.Add(p - right + up);
                vertices.Add(p + right + up);
                vertices.Add(p + right - up);
                for (int i = 0; i < 4; i++) colors.Add(Dark);
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetIndices(triangles, 0, points.Count * 6, MeshTopology.Triangles, 0);
            points.Clear();
        }

        public void Dispose()
        {
            if (holder != null) Object.Destroy(holder);
            if (mesh != null) Object.Destroy(mesh);
            if (material != null) Object.Destroy(material);
        }
    }
}
