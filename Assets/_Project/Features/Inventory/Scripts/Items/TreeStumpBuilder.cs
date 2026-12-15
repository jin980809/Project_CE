using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 벤 나무의 그루터기를 나무 모델 자체에서 만든다. 나무 메시를 정한 높이(월드 y)에서 잘라 아랫부분만 남기고, 잘린 단면은 막는다.
    /// 따로 만든 그루터기 모델은 나무마다 굵기·기울기·방향이 안 맞아 어색해서 이렇게 한다.
    /// 12-15: 같은 자리에서 윗부분(쓰러지는 줄기)도 잘라 내고(<see cref="Cut"/>), 쓰러진 줄기를 끝부터 토막 낸다(<see cref="Trim"/>).
    /// </summary>
    internal static class TreeStumpBuilder
    {
        private const int UvChannels = 4;
        // 단면 테두리 점을 이어 붙일 때 같은 점으로 볼 간격(m).
        private const float WeldStep = .001f;

        // 메시마다 한 번만 읽어 둔다(같은 종류 나무가 많아서).
        private static readonly Dictionary<Mesh, SourceMesh> Cache = new Dictionary<Mesh, SourceMesh>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache() => Cache.Clear();

        private sealed class SourceMesh
        {
            public Vector3[] Positions;
            public Vector3[] Normals;
            public Vector4[] Tangents;
            public Color[] Colors;
            public Vector4[][] Uvs = new Vector4[UvChannels][];
            public int[][] Triangles;
        }

        private sealed class Group
        {
            public Material Material;
            public readonly List<int> Triangles = new List<int>();
            public readonly List<(int from, int to)> Segments = new List<(int, int)>();
        }

        private sealed class Output
        {
            public readonly List<Vector3> Positions = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector4> Tangents = new List<Vector4>();
            public readonly List<Color> Colors = new List<Color>();
            public readonly List<Vector4>[] Uvs = { new List<Vector4>(), new List<Vector4>(), new List<Vector4>(), new List<Vector4>() };
            public bool HasTangents, HasColors;
            public readonly bool[] HasUv = new bool[UvChannels];

            public int Add(Vector3 position, Vector3 normal, Vector4 tangent, Color color, Vector4[] uv)
            {
                Positions.Add(position);
                Normals.Add(normal);
                Tangents.Add(tangent);
                Colors.Add(color);
                for (int c = 0; c < UvChannels; c++) Uvs[c].Add(uv[c]);
                return Positions.Count - 1;
            }
        }

        /// <summary>잘라 낸 모양: root 기준 메시와 서브메시별 재질. 그림자 설정은 Shadows에서 가져온다.</summary>
        internal struct Part
        {
            public Mesh Mesh;
            public Material[] Materials;
            public Renderer Shadows;
        }

        /// <summary>
        /// sources(나무 렌더러)를 cutWorldY 아래만 남겨 root 아래 꺼진 자식 오브젝트로 만든다. 못 만들면 null.
        /// </summary>
        public static GameObject Build(Transform root, IList<Renderer> sources, float cutWorldY)
        {
            var part = Cut(root, sources, cutWorldY, false);
            if (part.Mesh == null) return null;
            part.Mesh.name = root.name + "_CutStump";
            var go = new GameObject("CutStump");
            go.SetActive(false);
            go.layer = root.gameObject.layer;
            go.transform.SetParent(root, false);
            Show(go, part);
            return go;
        }

        /// <summary>
        /// sources를 cutWorldY 높이의 수평면으로 잘라 아래(keepAbove false) 또는 위를 root 기준 메시로 만든다. 못 만들면 Mesh가 null.
        /// root는 돌리고 크기를 바꿔도 되지만 세 축 배율이 같아야 한다(섬에 놓인 나무가 그렇다).
        /// </summary>
        internal static Part Cut(Transform root, IList<Renderer> sources, float cutWorldY, bool keepAbove)
        {
            var output = new Output();
            var groups = new List<Group>();
            Renderer first = null;
            var rootFromWorld = root.worldToLocalMatrix;
            // 월드의 수평면 y = cutWorldY를 root 기준 평면(위쪽 방향 up, 높이 level)으로 옮긴다.
            Vector3 up = root.InverseTransformDirection(Vector3.up).normalized;
            float level = Vector3.Dot(root.InverseTransformPoint(new Vector3(root.position.x, cutWorldY, root.position.z)), up);
            foreach (var renderer in sources)
            {
                if (!(renderer is MeshRenderer) || !renderer.TryGetComponent<MeshFilter>(out var filter)) continue;
                var source = Read(filter.sharedMesh);
                if (source == null) continue;
                if (first == null) first = renderer;
                var rootFromMesh = rootFromWorld * renderer.localToWorldMatrix;
                if (keepAbove) ClipMesh(renderer.sharedMaterials, source, rootFromMesh, -up, -level, output, groups);
                else ClipMesh(renderer.sharedMaterials, source, rootFromMesh, up, level, output, groups);
            }
            var part = Finish(output, groups, keepAbove ? -up : up);
            part.Shadows = first;
            return part;
        }

        /// <summary>
        /// Cut으로 만든 root 기준 메시를 평면 dot(p, up) = level 아래만 남겨 새 메시로 만든다(쓰러진 줄기를 끝부터 토막 낼 때).
        /// 원래 메시는 그대로 둔다. 남는 게 없으면 Mesh가 null.
        /// </summary>
        internal static Part Trim(Part whole, Vector3 up, float level)
        {
            var output = new Output();
            var groups = new List<Group>();
            // 우리가 만든 메시라 CPU에서 읽힌다. 토막마다 모양이 달라 캐시에 넣지 않는다.
            var source = whole.Mesh != null ? ReadCpu(whole.Mesh) : null;
            if (source != null) ClipMesh(whole.Materials, source, Matrix4x4.identity, up, level, output, groups);
            var part = Finish(output, groups, up);
            part.Shadows = whole.Shadows;
            return part;
        }

        /// <summary>오브젝트에 메시·재질을 붙인다(그림자 설정은 원래 나무를 따른다).</summary>
        internal static void Show(GameObject go, Part part)
        {
            if (!go.TryGetComponent<MeshFilter>(out var filter)) filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = part.Mesh;
            if (!go.TryGetComponent<MeshRenderer>(out var meshRenderer)) meshRenderer = go.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterials = part.Materials;
            if (part.Shadows != null)
            {
                meshRenderer.shadowCastingMode = part.Shadows.shadowCastingMode;
                meshRenderer.receiveShadows = part.Shadows.receiveShadows;
            }
        }

        // 잘린 삼각형을 메시로 묶는다. 잘린 단면은 normal 쪽(남긴 쪽의 바깥)을 보게 막는다.
        private static Part Finish(Output output, List<Group> groups, Vector3 normal)
        {
            groups.RemoveAll(g => g.Triangles.Count == 0);
            if (groups.Count == 0) return default;
            foreach (var group in groups) AddCaps(group, output, normal);

            var mesh = new Mesh();
            mesh.indexFormat = output.Positions.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(output.Positions);
            mesh.SetNormals(output.Normals);
            if (output.HasTangents) mesh.SetTangents(output.Tangents);
            if (output.HasColors) mesh.SetColors(output.Colors);
            for (int c = 0; c < UvChannels; c++)
                if (output.HasUv[c]) mesh.SetUVs(c, output.Uvs[c]);
            mesh.subMeshCount = groups.Count;
            var materials = new Material[groups.Count];
            for (int i = 0; i < groups.Count; i++)
            {
                mesh.SetTriangles(groups[i].Triangles, i);
                materials[i] = groups[i].Material;
            }
            mesh.RecalculateBounds();
            return new Part { Mesh = mesh, Materials = materials };
        }

        // root 기준 평면 dot(p, normal) = level의 안쪽(dot <= level)만 남긴다. 한 평면으로 자르기(Sutherland–Hodgman).
        private static void ClipMesh(Material[] materials, SourceMesh source, Matrix4x4 rootFromMesh, Vector3 normal, float level, Output output, List<Group> groups)
        {
            // 거울처럼 뒤집힌 배율이면 그대로 옮겼을 때 앞뒷면이 바뀌므로 감는 순서를 뒤집는다.
            bool flip = rootFromMesh.determinant < 0f;
            int count = source.Positions.Length;
            var side = new float[count];
            for (int i = 0; i < count; i++) side[i] = Vector3.Dot(rootFromMesh.MultiplyPoint3x4(source.Positions[i]), normal) - level;

            if (source.Tangents != null) output.HasTangents = true;
            if (source.Colors != null) output.HasColors = true;
            for (int c = 0; c < UvChannels; c++)
                if (source.Uvs[c] != null) output.HasUv[c] = true;

            var mapped = new int[count];
            for (int i = 0; i < count; i++) mapped[i] = -1;
            var edges = new Dictionary<long, int>();
            var uv = new Vector4[UvChannels];

            int Vertex(int i)
            {
                if (mapped[i] >= 0) return mapped[i];
                for (int c = 0; c < UvChannels; c++) uv[c] = source.Uvs[c] != null ? source.Uvs[c][i] : Vector4.zero;
                mapped[i] = output.Add(
                    rootFromMesh.MultiplyPoint3x4(source.Positions[i]),
                    Normal(rootFromMesh, source.Normals != null ? source.Normals[i] : Vector3.up),
                    Tangent(rootFromMesh, source.Tangents != null ? source.Tangents[i] : new Vector4(1f, 0f, 0f, 1f)),
                    source.Colors != null ? source.Colors[i] : Color.white, uv);
                return mapped[i];
            }

            // 잘린 모서리 위의 점. 이웃 삼각형과 같은 점을 쓰도록 모서리마다 하나만 만든다.
            int EdgeVertex(int p, int q)
            {
                int a = Mathf.Min(p, q), b = Mathf.Max(p, q);
                long key = ((long)a << 32) | (uint)b;
                if (edges.TryGetValue(key, out int index)) return index;
                float t = side[a] / (side[a] - side[b]);
                for (int c = 0; c < UvChannels; c++)
                    uv[c] = source.Uvs[c] != null ? Vector4.Lerp(source.Uvs[c][a], source.Uvs[c][b], t) : Vector4.zero;
                var normal = source.Normals != null ? Vector3.Lerp(source.Normals[a], source.Normals[b], t) : Vector3.up;
                var tangent = source.Tangents != null ? Vector4.Lerp(source.Tangents[a], source.Tangents[b], t) : new Vector4(1f, 0f, 0f, 1f);
                if (source.Tangents != null) tangent.w = source.Tangents[a].w;
                index = output.Add(
                    rootFromMesh.MultiplyPoint3x4(Vector3.Lerp(source.Positions[a], source.Positions[b], t)),
                    Normal(rootFromMesh, normal),
                    Tangent(rootFromMesh, tangent),
                    source.Colors != null ? Color.Lerp(source.Colors[a], source.Colors[b], t) : Color.white, uv);
                edges[key] = index;
                return index;
            }

            var corners = new int[3];
            var polygon = new List<int>(4);
            for (int sub = 0; sub < source.Triangles.Length; sub++)
            {
                var tris = source.Triangles[sub];
                if (tris == null || materials.Length == 0) continue;
                var material = materials[Mathf.Min(sub, materials.Length - 1)];
                if (material == null) continue;
                var group = groups.Find(g => g.Material == material);
                if (group == null) groups.Add(group = new Group { Material = material });

                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    corners[0] = tris[t];
                    corners[1] = tris[t + 1];
                    corners[2] = tris[t + 2];
                    bool inA = side[corners[0]] <= 0f, inB = side[corners[1]] <= 0f, inC = side[corners[2]] <= 0f;
                    if (!inA && !inB && !inC) continue;

                    // 한 평면으로 자르기(Sutherland–Hodgman). 남는 쪽은 평면 안쪽(side <= 0).
                    polygon.Clear();
                    int exit = -1, entry = -1;
                    for (int k = 0; k < 3; k++)
                    {
                        int p = corners[k], q = corners[(k + 1) % 3];
                        bool pIn = side[p] <= 0f, qIn = side[q] <= 0f;
                        if (pIn) polygon.Add(Vertex(p));
                        if (pIn == qIn) continue;
                        int cut = EdgeVertex(p, q);
                        polygon.Add(cut);
                        if (pIn) exit = cut;
                        else entry = cut;
                    }
                    for (int k = 1; k + 1 < polygon.Count; k++)
                    {
                        group.Triangles.Add(polygon[0]);
                        group.Triangles.Add(flip ? polygon[k + 1] : polygon[k]);
                        group.Triangles.Add(flip ? polygon[k] : polygon[k + 1]);
                    }
                    if (exit >= 0 && entry >= 0 && exit != entry)
                        group.Segments.Add(flip ? (entry, exit) : (exit, entry));
                }
            }
        }

        /// <summary>잘린 테두리가 닫힌 고리(줄기·뿌리 단면)를 이루면 그 안을 막는다. 얇은 잎처럼 고리가 안 되는 것은 그대로 둔다.</summary>
        private static void AddCaps(Group group, Output output, Vector3 up)
        {
            if (group.Segments.Count < 3) return;
            var byStart = new Dictionary<Vector3Int, List<int>>();
            for (int i = 0; i < group.Segments.Count; i++)
            {
                var key = Weld(output.Positions[group.Segments[i].from]);
                if (!byStart.TryGetValue(key, out var list)) byStart[key] = list = new List<int>();
                list.Add(i);
            }
            var used = new bool[group.Segments.Count];
            var loop = new List<int>();
            for (int s = 0; s < group.Segments.Count; s++)
            {
                if (used[s]) continue;
                used[s] = true;
                loop.Clear();
                loop.Add(group.Segments[s].from);
                var start = Weld(output.Positions[group.Segments[s].from]);
                var end = Weld(output.Positions[group.Segments[s].to]);
                int current = s;
                bool closed = false;
                for (int guard = 0; guard < group.Segments.Count; guard++)
                {
                    if (end == start)
                    {
                        closed = true;
                        break;
                    }
                    if (!byStart.TryGetValue(end, out var nexts)) break;
                    int pick = nexts.FindIndex(n => !used[n]);
                    if (pick < 0) break;
                    int next = nexts[pick];
                    used[next] = true;
                    current = next;
                    loop.Add(group.Segments[current].from);
                    end = Weld(output.Positions[group.Segments[current].to]);
                }
                if (closed && loop.Count >= 3) AddCap(loop, group, output, up);
            }
        }

        private static void AddCap(List<int> loop, Group group, Output output, Vector3 up)
        {
            var center = Vector3.zero;
            var centerColor = Color.clear;
            var centerUv = new Vector4[UvChannels];
            foreach (int i in loop)
            {
                center += output.Positions[i];
                centerColor += output.Colors[i];
                for (int c = 0; c < UvChannels; c++) centerUv[c] += output.Uvs[c][i];
            }
            float inv = 1f / loop.Count;
            center *= inv;
            centerColor *= inv;
            for (int c = 0; c < UvChannels; c++) centerUv[c] *= inv;

            // 단면이 up(남긴 쪽의 바깥) 쪽을 보도록 감는 방향을 맞춘다(Unity는 Cross(b-a, c-a) 쪽이 앞면).
            var facing = Vector3.zero;
            for (int k = 0; k < loop.Count; k++)
                facing += Vector3.Cross(output.Positions[loop[k]] - center, output.Positions[loop[(k + 1) % loop.Count]] - center);
            if (Vector3.Dot(facing, up) < 0f) loop.Reverse();

            var tangentDir = Vector3.ProjectOnPlane(Mathf.Abs(up.x) < .9f ? Vector3.right : Vector3.forward, up).normalized;
            var tangent = new Vector4(tangentDir.x, tangentDir.y, tangentDir.z, 1f);
            int middle = output.Add(center, up, tangent, centerColor, centerUv);
            var ring = new int[loop.Count];
            var uv = new Vector4[UvChannels];
            for (int k = 0; k < loop.Count; k++)
            {
                int i = loop[k];
                for (int c = 0; c < UvChannels; c++) uv[c] = output.Uvs[c][i];
                ring[k] = output.Add(output.Positions[i], up, tangent, output.Colors[i], uv);
            }
            for (int k = 0; k < ring.Length; k++)
            {
                group.Triangles.Add(middle);
                group.Triangles.Add(ring[k]);
                group.Triangles.Add(ring[(k + 1) % ring.Length]);
            }
        }

        private static Vector3Int Weld(Vector3 p) =>
            new Vector3Int(Mathf.RoundToInt(p.x / WeldStep), Mathf.RoundToInt(p.y / WeldStep), Mathf.RoundToInt(p.z / WeldStep));

        private static Vector3 Normal(Matrix4x4 m, Vector3 n)
        {
            var v = m.MultiplyVector(n);
            return v.sqrMagnitude > 1e-12f ? v.normalized : Vector3.up;
        }

        private static Vector4 Tangent(Matrix4x4 m, Vector4 t)
        {
            var v = m.MultiplyVector(new Vector3(t.x, t.y, t.z));
            v = v.sqrMagnitude > 1e-12f ? v.normalized : Vector3.right;
            return new Vector4(v.x, v.y, v.z, t.w);
        }

        // ---------------- 메시 읽기 ----------------

        /// <summary>정점과 서브메시별 삼각형만 읽는다(ModelGeometry).</summary>
        internal static bool TryReadShape(Mesh mesh, out Vector3[] positions, out int[][] triangles)
        {
            var source = Read(mesh);
            positions = source?.Positions;
            triangles = source?.Triangles;
            return positions != null && triangles != null;
        }

        private static SourceMesh Read(Mesh mesh)
        {
            if (mesh == null) return null;
            if (Cache.TryGetValue(mesh, out var cached)) return cached;
            SourceMesh source = null;
            try
            {
                // 나무 FBX는 Read/Write가 꺼져 있어 CPU에서 못 읽는다. 그때는 GPU 버퍼에서 한 번 받아 온다(메시 종류마다 한 번).
                source = mesh.isReadable ? ReadCpu(mesh) : ReadGpu(mesh);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[TreeStumpBuilder] '{mesh.name}' 메시를 읽지 못해 기존 그루터기를 씁니다: {e.Message}");
            }
            Cache[mesh] = source;
            return source;
        }

        private static SourceMesh ReadCpu(Mesh mesh)
        {
            var source = new SourceMesh
            {
                Positions = mesh.vertices,
                Normals = NullIfEmpty(mesh.normals),
                Tangents = NullIfEmpty(mesh.tangents),
                Colors = NullIfEmpty(mesh.colors),
                Triangles = new int[mesh.subMeshCount][],
            };
            var list = new List<Vector4>();
            for (int c = 0; c < UvChannels; c++)
            {
                mesh.GetUVs(c, list);
                source.Uvs[c] = list.Count == source.Positions.Length ? list.ToArray() : null;
            }
            for (int s = 0; s < mesh.subMeshCount; s++)
                source.Triangles[s] = mesh.GetTopology(s) == MeshTopology.Triangles ? mesh.GetTriangles(s) : null;
            return source;
        }

        private static T[] NullIfEmpty<T>(T[] array) => array != null && array.Length > 0 ? array : null;

        private static SourceMesh ReadGpu(Mesh mesh)
        {
            int vertexCount = mesh.vertexCount;
            var streams = new byte[mesh.vertexBufferCount][];
            for (int s = 0; s < streams.Length; s++)
            {
                using (var buffer = mesh.GetVertexBuffer(s))
                {
                    if (buffer == null) return null;
                    streams[s] = new byte[buffer.count * buffer.stride];
                    buffer.GetData(streams[s]);
                }
            }
            byte[] indexBytes;
            using (var buffer = mesh.GetIndexBuffer())
            {
                if (buffer == null) return null;
                indexBytes = new byte[buffer.count * buffer.stride];
                buffer.GetData(indexBytes);
            }

            var source = new SourceMesh();
            foreach (var attribute in mesh.GetVertexAttributes())
            {
                int stream = attribute.stream;
                int stride = mesh.GetVertexBufferStride(stream);
                int offset = mesh.GetVertexAttributeOffset(attribute.attribute);
                int size = FormatSize(attribute.format);
                var values = new Vector4[vertexCount];
                var bytes = streams[stream];
                for (int v = 0; v < vertexCount; v++)
                {
                    var value = new Vector4(0f, 0f, 0f, 1f);
                    int at = v * stride + offset;
                    for (int d = 0; d < attribute.dimension && d < 4; d++) value[d] = Decode(bytes, at + d * size, attribute.format);
                    values[v] = value;
                }
                switch (attribute.attribute)
                {
                    case VertexAttribute.Position: source.Positions = Array.ConvertAll(values, x => (Vector3)x); break;
                    case VertexAttribute.Normal: source.Normals = Array.ConvertAll(values, x => (Vector3)x); break;
                    case VertexAttribute.Tangent: source.Tangents = values; break;
                    case VertexAttribute.Color: source.Colors = Array.ConvertAll(values, x => (Color)x); break;
                    case VertexAttribute.TexCoord0: source.Uvs[0] = values; break;
                    case VertexAttribute.TexCoord1: source.Uvs[1] = values; break;
                    case VertexAttribute.TexCoord2: source.Uvs[2] = values; break;
                    case VertexAttribute.TexCoord3: source.Uvs[3] = values; break;
                }
            }
            if (source.Positions == null) return null;

            bool wide = mesh.indexFormat == IndexFormat.UInt32;
            source.Triangles = new int[mesh.subMeshCount][];
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var desc = mesh.GetSubMesh(s);
                if (desc.topology != MeshTopology.Triangles) continue;
                var tris = new int[desc.indexCount];
                for (int i = 0; i < tris.Length; i++)
                {
                    int at = (desc.indexStart + i) * (wide ? 4 : 2);
                    int index = wide ? (int)BitConverter.ToUInt32(indexBytes, at) : BitConverter.ToUInt16(indexBytes, at);
                    tris[i] = index + desc.baseVertex;
                }
                source.Triangles[s] = tris;
            }
            return source;
        }

        private static int FormatSize(VertexAttributeFormat format)
        {
            switch (format)
            {
                case VertexAttributeFormat.Float32:
                case VertexAttributeFormat.UInt32:
                case VertexAttributeFormat.SInt32:
                    return 4;
                case VertexAttributeFormat.Float16:
                case VertexAttributeFormat.UNorm16:
                case VertexAttributeFormat.SNorm16:
                case VertexAttributeFormat.UInt16:
                case VertexAttributeFormat.SInt16:
                    return 2;
                default:
                    return 1;
            }
        }

        private static float Decode(byte[] bytes, int at, VertexAttributeFormat format)
        {
            switch (format)
            {
                case VertexAttributeFormat.Float32: return BitConverter.ToSingle(bytes, at);
                case VertexAttributeFormat.Float16: return Mathf.HalfToFloat(BitConverter.ToUInt16(bytes, at));
                case VertexAttributeFormat.UNorm8: return bytes[at] / 255f;
                case VertexAttributeFormat.SNorm8: return Mathf.Max(-1f, (sbyte)bytes[at] / 127f);
                case VertexAttributeFormat.UNorm16: return BitConverter.ToUInt16(bytes, at) / 65535f;
                case VertexAttributeFormat.SNorm16: return Mathf.Max(-1f, BitConverter.ToInt16(bytes, at) / 32767f);
                case VertexAttributeFormat.UInt8: return bytes[at];
                case VertexAttributeFormat.SInt8: return (sbyte)bytes[at];
                case VertexAttributeFormat.UInt16: return BitConverter.ToUInt16(bytes, at);
                case VertexAttributeFormat.SInt16: return BitConverter.ToInt16(bytes, at);
                case VertexAttributeFormat.UInt32: return BitConverter.ToUInt32(bytes, at);
                case VertexAttributeFormat.SInt32: return BitConverter.ToInt32(bytes, at);
                default: return 0f;
            }
        }
    }
}
