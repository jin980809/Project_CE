using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 벤 나무의 그루터기를 나무 모델 자체에서 만든다. 나무 메시를 정한 높이(월드 y)에서 잘라 아랫부분만 남기고, 잘린 단면은 막는다.
    /// 따로 만든 그루터기 모델은 나무마다 굵기·기울기·방향이 안 맞아 어색해서 이렇게 한다.
    /// 12-15: 같은 자리에서 윗부분(쓰러지는 줄기)도 잘라 내고(<see cref="Cut"/>), 쓰러진 줄기를 끝부터 토막 낸다(<see cref="Trim"/>).
    /// 찍는 동안 파이는 나무·깨지는 바위(<see cref="StrikeShapes"/>)도 같은 자르기를 쓴다.
    /// </summary>
    internal static class TreeStumpBuilder
    {
        private const int UvChannels = 4;
        // 단면 테두리 점을 이어 붙일 때 같은 점으로 볼 간격(m).
        private const float WeldStep = .001f;

        // 메시마다 한 번만 읽어 둔다(같은 종류 나무가 많아서).
        private static readonly Dictionary<Mesh, SourceMesh> Cache = new Dictionary<Mesh, SourceMesh>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            Cache.Clear();
            StillMaterials.Clear();
        }

        // 바람을 끈 재질(원래 재질 → 복사본). 나무 종류마다 하나만 만들어 쓰러진 나무끼리 같이 쓴다.
        private static readonly Dictionary<Material, Material> StillMaterials = new Dictionary<Material, Material>();
        // 나무 셰이더(BK_VegetationTrunk·Leaves)의 바람 세기. 0이면 모양은 그대로 두고 흔들림만 멈춘다.
        private static readonly int WindMultiplier = Shader.PropertyToID("_WindMultiplier");
        private static readonly int MicroWindMultiplier = Shader.PropertyToID("_MicroWindMultiplier");

        /// <summary>
        /// 바람에 흔들리지 않는 재질로 바꾼 것. 셰이더는 서 있는 나무의 높은 곳을 흔들어서, 누운 통나무는 땅에서 통째로 흔들려 보인다(12-15 사용자).
        /// 원래 재질은 서 있는 나무가 같이 쓰므로 건드리지 않고 복사해 쓴다.
        /// </summary>
        internal static Material[] Still(Material[] materials) => Array.ConvertAll(materials, material =>
        {
            if (material == null || !material.HasFloat(WindMultiplier) && !material.HasFloat(MicroWindMultiplier)) return material;
            if (StillMaterials.TryGetValue(material, out var still) && still != null) return still;
            still = new Material(material) { name = material.name };
            if (still.HasFloat(WindMultiplier)) still.SetFloat(WindMultiplier, 0f);
            if (still.HasFloat(MicroWindMultiplier)) still.SetFloat(MicroWindMultiplier, 0f);
            return StillMaterials[material] = still;
        });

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
        public static GameObject Build(Transform root, IList<Renderer> sources, float cutWorldY, IList<Renderer> intact = null)
        {
            var part = Cut(root, sources, cutWorldY, false, Wood(sources), intact);
            if (part.Mesh == null) return null;
            part.Mesh.name = root.name + "_CutStump";
            var go = new GameObject("CutStump");
            go.SetActive(false);
            go.layer = root.gameObject.layer;
            go.transform.SetParent(root, false);
            Show(go, part);
            AddCollider(go, part, root.InverseTransformDirection(Vector3.up).normalized);
            return go;
        }

        // 보이는 모양만 있으면 통나무를 다 치운 뒤 그루터기를 그냥 지나가고 그 위에 건물도 지어진다(12-21 사용자).
        // 서 있는 나무(TrunkColliders)처럼 줄기만 막고, 길 찾기·화살·건축이 알아보게 장애물 레이어에 둔다.
        // 삽으로는 밑을 파낼 수 있어야 하므로 SoftObstacle을 붙인다. 밑을 파면 그루터기를 끄면서 같이 꺼진다.
        private static void AddCollider(GameObject stump, Part part, Vector3 up)
        {
            var trunk = TrunkOnly(part, up);
            var shape = trunk.Mesh != null ? trunk.Mesh : part.Mesh;
            shape.name = part.Mesh.name;
            var solid = new GameObject("StumpCollider") { layer = WorldLayers.Obstacle };
            solid.transform.SetParent(stump.transform, false);
            solid.AddComponent<MeshCollider>().sharedMesh = shape;
            solid.AddComponent<SoftObstacle>();
        }

        /// <summary><see cref="Build"/>로 만든 그루터기를 메시까지 지운다.</summary>
        internal static void Remove(GameObject stump)
        {
            foreach (var filter in stump.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh != null) UnityEngine.Object.Destroy(filter.sharedMesh);
            foreach (var solid in stump.GetComponentsInChildren<MeshCollider>(true))
                if (solid.sharedMesh != null) UnityEngine.Object.Destroy(solid.sharedMesh);
            // 지우는 것은 프레임 끝이므로 먼저 꺼서 이번 프레임에 걸리지 않게 한다.
            stump.SetActive(false);
            UnityEngine.Object.Destroy(stump);
        }

        /// <summary>
        /// sources를 cutWorldY 높이의 수평면으로 잘라 아래(keepAbove false) 또는 위를 root 기준 메시로 만든다. 못 만들면 Mesh가 null.
        /// root는 돌리고 크기를 바꿔도 되지만 세 축 배율이 같아야 한다(섬에 놓인 나무가 그렇다). inside는 줄기 단면에 입힐 재질(없으면 나무껍질).
        /// sources가 찍어서 파인 모양(StrikeDamage)이면 intact에 파이기 전 렌더러를 준다: 반쯤 파인 단면만으로는 나이테의 가운데를 알 수 없다.
        /// </summary>
        internal static Part Cut(Transform root, IList<Renderer> sources, float cutWorldY, bool keepAbove, Material inside = null, IList<Renderer> intact = null)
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
                // 찍어서 파인 모양(StrikeDamage)은 나무마다 달라 캐시에 넣지 않는다.
                var source = intact != null ? ReadCpu(filter.sharedMesh) : Read(filter.sharedMesh);
                if (source == null) continue;
                if (first == null) first = renderer;
                var rootFromMesh = rootFromWorld * renderer.localToWorldMatrix;
                if (keepAbove) ClipMesh(renderer.sharedMaterials, source, rootFromMesh, -up, -level, output, groups);
                else ClipMesh(renderer.sharedMaterials, source, rootFromMesh, up, level, output, groups);
            }
            var part = Finish(output, groups, keepAbove ? -up : up, inside);
            part.Shadows = first;
            if (intact != null && inside != null && part.Mesh != null)
            {
                float half = .02f / Mathf.Max(1e-4f, Mathf.Abs(root.lossyScale.y));
                var below = Cut(root, intact, cutWorldY + .02f, false);
                var trunk = below.Mesh != null ? TrunkOnly(below, up) : default;
                var section = Trim(trunk, -up, half - level, inside);
                if (section.Mesh != null) WoodRings.Map(part, inside, up, level, WoodRings.Stems(section.Mesh, up, level));
                foreach (var made in new[] { below, trunk, section })
                    if (made.Mesh != null) UnityEngine.Object.Destroy(made.Mesh);
            }
            return part;
        }

        /// <summary>
        /// Cut으로 만든 root 기준 메시를 평면 dot(p, up) = level 아래만 남겨 새 메시로 만든다(쓰러진 줄기를 끝부터 토막 낼 때).
        /// 원래 메시는 그대로 둔다. 남는 게 없으면 Mesh가 null.
        /// </summary>
        internal static Part Trim(Part whole, Vector3 up, float level, Material inside = null)
        {
            var output = new Output();
            var groups = new List<Group>();
            // 우리가 만든 메시라 CPU에서 읽힌다. 토막마다 모양이 달라 캐시에 넣지 않는다.
            var source = whole.Mesh != null ? ReadCpu(whole.Mesh) : null;
            if (source != null) ClipMesh(whole.Materials, source, Matrix4x4.identity, up, level, output, groups);
            var part = Finish(output, groups, up, inside);
            part.Shadows = whole.Shadows;
            return part;
        }

        /// <summary>렌더러 하나의 모양을 자르지 않고 그 렌더러 기준 메시로 옮긴다. 원래 메시는 CPU에서 못 읽을 수 있어서 복사해 다룬다.</summary>
        internal static Part Copy(Renderer renderer)
        {
            if (!(renderer is MeshRenderer) || !renderer.TryGetComponent<MeshFilter>(out var filter)) return default;
            var source = Read(filter.sharedMesh);
            if (source == null) return default;
            var output = new Output();
            var groups = new List<Group>();
            ClipMesh(renderer.sharedMaterials, source, Matrix4x4.identity, Vector3.up, float.MaxValue, output, groups);
            var part = Finish(output, groups, Vector3.up);
            part.Shadows = renderer;
            return part;
        }

        /// <summary>같은 기준의 메시 여러 개를 하나로 합친다. 같은 재질은 한 서브메시로 묶는다. Mesh가 null인 것은 건너뛴다.</summary>
        internal static Part Join(Renderer shadows, params Part[] parts)
        {
            var output = new Output();
            var groups = new List<Group>();
            foreach (var part in parts)
                if (part.Mesh != null) ClipMesh(part.Materials, ReadCpu(part.Mesh), Matrix4x4.identity, Vector3.up, float.MaxValue, output, groups);
            var joined = Finish(output, groups, Vector3.up);
            joined.Shadows = shadows;
            return joined;
        }

        /// <summary>줄기가 아닌 것(잎·열매)만 남긴다. 없으면 Mesh가 null.</summary>
        internal static Part WithoutTrunk(Part whole)
        {
            var rest = whole;
            rest.Materials = Array.ConvertAll(whole.Materials, m => IsTrunk(m) ? null : m);
            return Trim(rest, Vector3.up, float.MaxValue);
        }

        /// <summary>sources의 줄기 속살 재질(<see cref="CutMaterials.Wood"/>). 줄기 재질이 없으면 null.</summary>
        internal static Material Wood(IList<Renderer> sources)
        {
            foreach (var source in sources)
            {
                var wood = CutMaterials.Wood(source.sharedMaterials);
                if (wood != null) return wood;
            }
            return null;
        }

        /// <summary>나무껍질 재질인지(이름에 trunk·bark). 나머지(잎·열매)와 가른다.</summary>
        internal static bool IsTrunk(Material material)
        {
            if (material == null) return false;
            string name = material.name.ToLowerInvariant();
            return name.Contains("trunk") || name.Contains("bark");
        }

        /// <summary>Cut으로 만든 메시에서 줄기만 남겨 새 메시로 만든다(통나무에서 잎을 쳐 낼 때). 줄기 재질이 없으면 Mesh가 null.</summary>
        internal static Part TrunkOnly(Part whole, Vector3 up)
        {
            // 재질이 null인 서브메시는 ClipMesh가 건너뛴다.
            var trunk = new Part
            {
                Mesh = whole.Mesh,
                Materials = Array.ConvertAll(whole.Materials, m => IsTrunk(m) ? m : null),
                Shadows = whole.Shadows,
            };
            return Trim(trunk, up, float.MaxValue);
        }

        // 이어진 삼각형끼리 묶은 부재(줄기·가지 하나하나). 위치가 같은 정점은 UV 경계여도 같은 부재로 센다.
        // 돌려주는 값은 정점마다의 부재 번호, sizes는 부재 번호마다의 정점 수(겹친 정점은 하나로 셈).
        private static int[] Members(Vector3[] vertices, IEnumerable<int[]> triangles, out int[] sizes)
        {
            var welded = new int[vertices.Length];
            var keys = new Dictionary<Vector3Int, int>();
            var parents = new List<int>();
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = vertices[i] * 2000f;
                var key = new Vector3Int(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y), Mathf.RoundToInt(p.z));
                if (!keys.TryGetValue(key, out int id))
                {
                    id = parents.Count;
                    keys.Add(key, id);
                    parents.Add(id);
                }
                welded[i] = id;
            }
            int Find(int id)
            {
                while (parents[id] != id)
                {
                    parents[id] = parents[parents[id]];
                    id = parents[id];
                }
                return id;
            }
            foreach (var indices in triangles)
            {
                for (int i = 0; i < indices.Length; i += 3)
                {
                    int a = Find(welded[indices[i]]);
                    parents[Find(welded[indices[i + 1]])] = a;
                    parents[Find(welded[indices[i + 2]])] = a;
                }
            }
            sizes = new int[parents.Count];
            for (int i = 0; i < sizes.Length; i++) sizes[Find(i)]++;
            var members = new int[vertices.Length];
            for (int i = 0; i < members.Length; i++) members[i] = Find(welded[i]);
            return members;
        }

        // 밑동에 닿아 있는 부재(땅에서 올라온 줄기)마다 true. 나머지는 줄기 중간에 붙은 가지다. heights는 부재의 키, 쓰지 않는 번호는 -1.
        private static bool[] Rooted(Vector3[] vertices, List<int[]> triangles, Vector3 up, out int[] members, out float[] heights)
        {
            members = Members(vertices, triangles, out var sizes);
            var low = new float[sizes.Length];
            heights = new float[sizes.Length];
            for (int i = 0; i < sizes.Length; i++)
            {
                low[i] = float.PositiveInfinity;
                heights[i] = float.NegativeInfinity;
            }
            float bottom = float.PositiveInfinity, top = float.NegativeInfinity;
            foreach (var indices in triangles)
                foreach (int i in indices)
                {
                    float h = Vector3.Dot(vertices[i], up);
                    int m = members[i];
                    low[m] = Mathf.Min(low[m], h);
                    heights[m] = Mathf.Max(heights[m], h);
                    bottom = Mathf.Min(bottom, h);
                    top = Mathf.Max(top, h);
                }
            float near = bottom + (top - bottom) * .1f;
            var rooted = new bool[sizes.Length];
            for (int m = 0; m < sizes.Length; m++)
            {
                rooted[m] = low[m] <= near;
                heights[m] = float.IsInfinity(low[m]) ? -1f : heights[m] - low[m];
            }
            return rooted;
        }

        /// <summary>
        /// 땅에서 올라온 줄기마다의 정점(키 큰 순서). branched는 줄기에 붙은 가지가 따로 있는지(야자는 없음). 줄기 재질이 없으면 빈 목록.
        /// </summary>
        internal static List<List<Vector3>> Stems(Part whole, Vector3 up, out bool branched)
        {
            branched = false;
            var stems = new List<List<Vector3>>();
            var bark = new List<int[]>();
            for (int sub = 0; sub < whole.Mesh.subMeshCount && sub < whole.Materials.Length; sub++)
                if (IsTrunk(whole.Materials[sub])) bark.Add(whole.Mesh.GetTriangles(sub));
            if (bark.Count == 0) return stems;
            var vertices = whole.Mesh.vertices;
            var rooted = Rooted(vertices, bark, up, out var members, out var heights);
            float tallest = 0f;
            for (int m = 0; m < rooted.Length; m++)
                if (rooted[m]) tallest = Mathf.Max(tallest, heights[m]);
            var order = new List<int>();
            for (int m = 0; m < rooted.Length; m++)
            {
                if (heights[m] < 0f) continue;
                if (!rooted[m]) branched = true;
                // 밑동에 남은 뿌리 토막은 줄기로 세지 않는다.
                else if (heights[m] >= tallest * .4f) order.Add(m);
            }
            order.Sort((a, b) => heights[b].CompareTo(heights[a]));
            foreach (int m in order)
            {
                var points = new List<Vector3>();
                for (int i = 0; i < vertices.Length; i++)
                    if (members[i] == m) points.Add(vertices[i]);
                // 찍은 자국이 밑동에서 여러 줄기를 한 덩어리로 이어 놓기도 한다(판다누스).
                stems.AddRange(SplitAboveBase(vertices, bark, members, m, points, up));
            }
            return stems;
        }

        // 부재 하나가 밑동 위에서 여러 줄기로 갈라지면 줄기마다 나눈다. 밑동 정점은 가장 가까운 줄기에 붙인다. 한 줄기면 그대로.
        private static List<List<Vector3>> SplitAboveBase(Vector3[] vertices, List<int[]> triangles, int[] members, int member, List<Vector3> points, Vector3 up)
        {
            float bottom = float.PositiveInfinity, top = float.NegativeInfinity;
            foreach (var p in points)
            {
                bottom = Mathf.Min(bottom, Vector3.Dot(p, up));
                top = Mathf.Max(top, Vector3.Dot(p, up));
            }
            float level = bottom + (top - bottom) * .1f;
            var above = new List<int>();
            foreach (var indices in triangles)
                for (int i = 0; i < indices.Length; i += 3)
                {
                    if (members[indices[i]] != member) continue;
                    if (Vector3.Dot(vertices[indices[i]], up) <= level || Vector3.Dot(vertices[indices[i + 1]], up) <= level
                        || Vector3.Dot(vertices[indices[i + 2]], up) <= level) continue;
                    above.Add(indices[i]);
                    above.Add(indices[i + 1]);
                    above.Add(indices[i + 2]);
                }
            var parts = Members(vertices, new[] { above.ToArray() }, out _);
            var byPart = new Dictionary<int, List<Vector3>>();
            foreach (int i in new HashSet<int>(above))
            {
                if (!byPart.TryGetValue(parts[i], out var list)) byPart[parts[i]] = list = new List<Vector3>();
                list.Add(vertices[i]);
            }
            var split = new List<List<Vector3>>();
            var feet = new List<Vector3>();
            foreach (var list in byPart.Values)
            {
                list.Sort((a, b) => Vector3.Dot(a, up).CompareTo(Vector3.Dot(b, up)));
                if (Vector3.Dot(list[list.Count - 1] - list[0], up) < (top - bottom) * .4f) continue;
                split.Add(list);
                var foot = Vector3.zero;
                int count = Mathf.Min(8, list.Count);
                for (int i = 0; i < count; i++) foot += list[i] / count;
                feet.Add(foot);
            }
            if (split.Count < 2) return new List<List<Vector3>> { points };
            foreach (var p in points)
            {
                if (Vector3.Dot(p, up) > level) continue;
                int best = 0;
                for (int k = 1; k < feet.Count; k++)
                    if (Vector3.ProjectOnPlane(p - feet[k], up).sqrMagnitude < Vector3.ProjectOnPlane(p - feet[best], up).sqrMagnitude) best = k;
                split[best].Add(p);
            }
            split.Sort((a, b) => Highest(b, up).CompareTo(Highest(a, up)));
            return split;
        }

        private static float Highest(List<Vector3> points, Vector3 up)
        {
            float top = float.NegativeInfinity;
            foreach (var p in points) top = Mathf.Max(top, Vector3.Dot(p, up));
            return top;
        }

        /// <summary>TrunkOnly로 만든 줄기에서 가지를 모두 떼어 낸 새 모양.</summary>
        internal static Part WithoutBranches(Part trunk, Vector3 up)
        {
            var mesh = UnityEngine.Object.Instantiate(trunk.Mesh);
            var triangles = new List<int[]>();
            for (int sub = 0; sub < mesh.subMeshCount; sub++) triangles.Add(mesh.GetTriangles(sub));
            var rooted = Rooted(mesh.vertices, triangles, up, out var members, out _);
            for (int sub = 0; sub < triangles.Count; sub++)
            {
                var indices = triangles[sub];
                var kept = new List<int>(indices.Length);
                for (int i = 0; i < indices.Length; i += 3)
                {
                    if (!rooted[members[indices[i]]]) continue;
                    kept.Add(indices[i]);
                    kept.Add(indices[i + 1]);
                    kept.Add(indices[i + 2]);
                }
                mesh.SetTriangles(kept, sub, false);
            }
            trunk.Mesh = mesh;
            return trunk;
        }

        // 가지 끝과 얇은 잔가지를 걷어 낸 벌목 상태.
        internal static void PruneOakTwigs(Mesh mesh)
        {
            const int branchVertexMinimum = 26;
            var triangles = new int[mesh.subMeshCount][];
            for (int sub = 0; sub < triangles.Length; sub++) triangles[sub] = mesh.GetTriangles(sub);
            var members = Members(mesh.vertices, triangles, out var sizes);
            int largest = 0;
            for (int i = 0; i < sizes.Length; i++)
                if (sizes[i] > sizes[largest]) largest = i;
            for (int sub = 0; sub < triangles.Length; sub++)
            {
                var indices = triangles[sub];
                var kept = new List<int>(indices.Length);
                for (int i = 0; i < indices.Length; i += 3)
                {
                    int component = members[indices[i]];
                    if (component != largest && sizes[component] < branchVertexMinimum) continue;
                    kept.Add(indices[i]);
                    kept.Add(indices[i + 1]);
                    kept.Add(indices[i + 2]);
                }
                mesh.SetTriangles(kept, sub, false);
            }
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
        // inside가 있으면 줄기(줄기 재질이 없으면 전부)의 단면을 그 재질로 막는다. 이미 잘라 막은 곳을 또 자르면 테두리가 껍질과 단면에
        // 나뉘어 있으므로, 재질을 가리지 않고 한데 모은다.
        private static Part Finish(Output output, List<Group> groups, Vector3 normal, Material inside = null)
        {
            groups.RemoveAll(g => g.Triangles.Count == 0);
            if (groups.Count == 0) return default;
            if (inside == null)
            {
                foreach (var group in groups) AddCaps(group, output, normal);
            }
            else
            {
                bool anyTrunk = groups.Exists(g => IsTrunk(g.Material));
                var caps = groups.Find(g => g.Material == inside) ?? new Group { Material = inside };
                var cut = new Group { Material = inside };
                foreach (var group in groups)
                    if (!anyTrunk || IsTrunk(group.Material)) cut.Segments.AddRange(group.Segments);
                    else AddCaps(group, output, normal);
                if (anyTrunk) FillCut(cut, output, normal);
                else FillWhole(cut, output, normal);
                caps.Triangles.AddRange(cut.Triangles);
                if (caps.Triangles.Count > 0 && !groups.Contains(caps)) groups.Add(caps);
            }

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
            var weld = new Welder();
            var from = new int[group.Segments.Count];
            var to = new int[group.Segments.Count];
            var byStart = new Dictionary<int, List<int>>();
            for (int i = 0; i < group.Segments.Count; i++)
            {
                from[i] = weld.Id(output.Positions[group.Segments[i].from]);
                to[i] = weld.Id(output.Positions[group.Segments[i].to]);
                if (!byStart.TryGetValue(from[i], out var list)) byStart[from[i]] = list = new List<int>();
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
                int start = from[s], end = to[s];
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
                    loop.Add(group.Segments[next].from);
                    end = to[next];
                }
                if (closed && loop.Count >= 3) AddCap(loop, group, output, up);
            }
        }

        /// <summary>
        /// 속이 찬 것(줄기·바위)의 단면을 막는다. 이어진 테두리마다 가운데 점을 잡아 선분마다 삼각형 하나씩 채운다.
        /// 여러 번 자른 모양은 테두리 어딘가가 조금씩 끊겨 있어서, 고리를 따라가는 AddCaps로는 단면이 통째로 빠질 때가 있었다.
        /// </summary>
        private static void FillCut(Group group, Output output, Vector3 up)
        {
            var weld = new Welder();
            var parent = new List<int>();
            int Root(int i)
            {
                while (parent[i] != i) i = parent[i] = parent[parent[i]];
                return i;
            }
            var ends = new List<(int from, int to, int a, int b)>();
            foreach (var (a, b) in group.Segments)
            {
                int from = weld.Id(output.Positions[a]), to = weld.Id(output.Positions[b]);
                while (parent.Count <= Mathf.Max(from, to)) parent.Add(parent.Count);
                if (from == to) continue;
                parent[Root(from)] = Root(to);
                ends.Add((from, to, a, b));
            }
            var rims = new Dictionary<int, List<(int from, int to, int a, int b)>>();
            foreach (var end in ends)
            {
                int root = Root(end.from);
                if (!rims.TryGetValue(root, out var rim)) rims[root] = rim = new List<(int, int, int, int)>();
                rim.Add(end);
            }
            var tangentDir = Vector3.ProjectOnPlane(Mathf.Abs(up.x) < .9f ? Vector3.right : Vector3.forward, up).normalized;
            var tangent = new Vector4(tangentDir.x, tangentDir.y, tangentDir.z, 1f);
            var uv = new Vector4[UvChannels];
            WoodRings.Axes(up, out var right, out var forward);
            foreach (var rim in rims.Values)
            {
                // 끊긴 테두리는 끊긴 끝마다 가장 가까운 시작과 이어 닫는다.
                var open = new Dictionary<int, int>();
                foreach (var (from, to, _, _) in rim)
                {
                    open.TryGetValue(from, out int o);
                    open[from] = o + 1;
                    open.TryGetValue(to, out int i);
                    open[to] = i - 1;
                }
                var starts = new List<int>();
                var stops = new List<int>();
                foreach (var (from, to, a, b) in rim)
                {
                    if (open[from] > 0) { starts.Add(a); open[from]--; }
                    if (open[to] < 0) { stops.Add(b); open[to]++; }
                }
                foreach (int stop in stops)
                {
                    int near = -1;
                    for (int i = 0; i < starts.Count; i++)
                        if (near < 0 || (output.Positions[starts[i]] - output.Positions[stop]).sqrMagnitude
                            < (output.Positions[starts[near]] - output.Positions[stop]).sqrMagnitude) near = i;
                    if (near < 0) break;
                    rim.Add((0, 0, stop, starts[near]));
                    starts.RemoveAt(near);
                }
                if (rim.Count < 3) continue;

                var center = Vector3.zero;
                var color = Color.clear;
                foreach (var (_, _, a, b) in rim)
                {
                    center += output.Positions[a] + output.Positions[b];
                    color += output.Colors[a];
                }
                center /= rim.Count * 2f;
                color *= 1f / rim.Count;
                // 나이테가 단면 가운데를 중심으로 오게. 일부만 잘린 면이면 부르는 쪽이 WoodRings.Map으로 다시 맞춘다.
                float radius = 1e-4f;
                foreach (var (_, _, a, _) in rim) radius = Mathf.Max(radius, Vector3.Distance(output.Positions[a], center));
                int Rim(int i)
                {
                    var off = (output.Positions[i] - center) / radius;
                    uv[0] = WoodRings.Uv(new Vector2(Vector3.Dot(off, right), Vector3.Dot(off, forward)));
                    return output.Add(output.Positions[i], up, tangent, output.Colors[i], uv);
                }
                uv[0] = WoodRings.Uv(Vector2.zero);
                var facing = Vector3.zero;
                foreach (var (_, _, a, b) in rim) facing += Vector3.Cross(output.Positions[a] - center, output.Positions[b] - center);
                bool flip = Vector3.Dot(facing, up) < 0f;
                int middle = output.Add(center, up, tangent, color, uv);
                foreach (var (_, _, a, b) in rim)
                {
                    int first = Rim(a), second = Rim(b);
                    group.Triangles.Add(middle);
                    group.Triangles.Add(flip ? second : first);
                    group.Triangles.Add(flip ? first : second);
                }
            }
        }

        /// <summary>
        /// 덩어리 하나(바위)의 단면을 막는다. 테두리 점을 가운데에서 본 각도 순으로 이어 면을 만든다. 바위는 여러 면으로 스무 번 넘게 잘려
        /// 테두리가 잘게 끊기는데, 이어진 순서를 쓰지 않으므로 구멍이 나지 않는다. 안으로 깊이 파인 모양에는 쓸 수 없다.
        /// </summary>
        private static void FillWhole(Group group, Output output, Vector3 up)
        {
            var weld = new Welder();
            var seen = new HashSet<int>();
            var rim = new List<Vector3>();
            var center = Vector3.zero;
            float length = 0f;
            foreach (var (a, b) in group.Segments)
            {
                Vector3 p = output.Positions[a], q = output.Positions[b];
                // 점이 몰린 쪽으로 쏠리지 않게 선분 길이로 잰 가운데.
                float span = Vector3.Distance(p, q);
                center += (p + q) * (.5f * span);
                length += span;
                if (seen.Add(weld.Id(p))) rim.Add(p);
                if (seen.Add(weld.Id(q))) rim.Add(q);
            }
            if (rim.Count < 3 || length < 1e-5f) return;
            center /= length;
            var right = Vector3.ProjectOnPlane(Mathf.Abs(up.x) < .9f ? Vector3.right : Vector3.forward, up).normalized;
            // right → forward → up이 되게 잡아, 각도가 커지는 순서가 up에서 봤을 때 앞면(Unity는 Cross(b-a, c-a) 쪽)이다.
            var forward = Vector3.Cross(up, right);
            float Angle(Vector3 p) => Mathf.Atan2(Vector3.Dot(p - center, forward), Vector3.Dot(p - center, right));
            rim.Sort((p, q) => Angle(p).CompareTo(Angle(q)));
            var tangent = new Vector4(right.x, right.y, right.z, 1f);
            var uv = new Vector4[UvChannels];
            int middle = output.Add(center, up, tangent, Color.white, uv);
            foreach (var p in rim) output.Add(p, up, tangent, Color.white, uv);
            for (int k = 0; k < rim.Count; k++)
            {
                group.Triangles.Add(middle);
                group.Triangles.Add(middle + 1 + k);
                group.Triangles.Add(middle + 1 + (k + 1) % rim.Count);
            }
        }

        /// <summary>메시에서 서로 떨어진 덩어리마다 정점 위치를 모은다(밑동이 여러 갈래인 나무에서 줄기를 하나씩 볼 때).</summary>
        internal static List<List<Vector3>> Pieces(Mesh mesh)
        {
            var vertices = mesh.vertices;
            var weld = new Welder();
            var ids = Array.ConvertAll(vertices, weld.Id);
            var parent = new int[vertices.Length];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Root(int i)
            {
                while (parent[i] != i) i = parent[i] = parent[parent[i]];
                return i;
            }
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var triangles = mesh.GetTriangles(s);
                for (int t = 0; t + 2 < triangles.Length; t += 3)
                {
                    int root = Root(ids[triangles[t]]);
                    parent[Root(ids[triangles[t + 1]])] = root;
                    parent[Root(ids[triangles[t + 2]])] = root;
                }
            }
            var pieces = new Dictionary<int, List<Vector3>>();
            for (int i = 0; i < vertices.Length; i++)
            {
                int root = Root(ids[i]);
                if (!pieces.TryGetValue(root, out var piece)) pieces[root] = piece = new List<Vector3>();
                piece.Add(vertices[i]);
            }
            return new List<List<Vector3>>(pieces.Values);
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

        // 가까운 점(WeldStep 안)에 같은 번호를 준다. 칸으로 반올림만 하면 같은 점이 칸 경계 양쪽에 걸려 고리가 끊기고 단면에 구멍이 났다.
        private sealed class Welder
        {
            private readonly Dictionary<Vector3Int, List<(Vector3 at, int id)>> _cells = new Dictionary<Vector3Int, List<(Vector3, int)>>();
            private int _count;

            public int Id(Vector3 p)
            {
                var cell = new Vector3Int(Mathf.FloorToInt(p.x / WeldStep), Mathf.FloorToInt(p.y / WeldStep), Mathf.FloorToInt(p.z / WeldStep));
                for (int x = -1; x <= 1; x++)
                    for (int y = -1; y <= 1; y++)
                        for (int z = -1; z <= 1; z++)
                        {
                            if (!_cells.TryGetValue(cell + new Vector3Int(x, y, z), out var near)) continue;
                            foreach (var (at, id) in near)
                                if ((at - p).sqrMagnitude < WeldStep * WeldStep) return id;
                        }
                if (!_cells.TryGetValue(cell, out var list)) _cells[cell] = list = new List<(Vector3, int)>();
                list.Add((p, _count));
                return _count++;
            }
        }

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
