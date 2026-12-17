using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectCE.Features.WorldGen
{
    // 산에서 바다까지 흐르는 강의 수면과 물가 꾸미기. 바닥은 생성 단계(IslandLandmarks.River)에서 파 놓았다.
    public sealed partial class IslandWorld
    {
        private void BuildRiver(Transform root)
        {
            if (Map.River == null || Map.River.Points.Count < 4) return;
            var river = new GameObject("River").transform;
            river.SetParent(root, false);
            var points = Map.River.Points;
            BuildRiverWater(river, points);
            BuildRiverSeaMask(river, points);
            BuildRiverPebbles(river, points);
            BuildRiverPlants(river, points);
        }

        // ---------------- 물 ----------------

        /// <summary>
        /// 강 가운데 선을 따라 띠 모양 물 메시를 만듭니다. 띠를 물가보다 넓게 펴고 실제 물가는 지형이 가리게 해서 들쭉날쭉한 강가가 그대로 보입니다.
        /// uv = (흐르는 방향 거리, 가운데에서 옆으로 거리) m, uv2 = (끝에서 옅어지는 정도, 경사 = 물거품, 수심 m, 물가 안쪽으로 들어온 거리 m).
        /// 정점 색 r = 하류일수록 1(물이 탁해져 바닥이 덜 비침).
        /// </summary>
        private void BuildRiverWater(Transform root, IReadOnlyList<IslandRiverPoint> points)
        {
            const int Across = 16, Behind = 3, Split = 4;
            const float Overlap = 2f;
            int n = points.Count, rows = (n - 1) * Split + 1 + Behind, columns = Across + 1;
            var vertices = new Vector3[rows * columns];
            var normals = new Vector3[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var uv2 = new Vector4[vertices.Length];
            var murk = new Color[vertices.Length];
            var triangles = new int[(rows - 1) * Across * 6];
            float[] inside = new float[vertices.Length], steep = new float[vertices.Length], bed = new float[vertices.Length];
            var flows = new Vector2[vertices.Length];
            float length = 0f;
            int t = 0;
            for (int row = 0; row < rows; row++)
            {
                // 점 사이를 나눠, 급한 곳의 물이 꺾이지 않고 둥글게 넘어가게 한다.
                int sub = Mathf.Max(0, row - Behind), i = Mathf.Min(sub / Split, n - 2);
                float f = sub / (float)Split - i;
                IslandRiverPoint from = points[i], to = points[i + 1];
                Vector2 flowA = (to.At - points[Mathf.Max(0, i - 1)].At).normalized, flowB = (points[Mathf.Min(n - 1, i + 2)].At - from.At).normalized;
                Vector2 flow = Vector2.Lerp(flowA, flowB, f).normalized, at = Vector2.Lerp(from.At, to.At, f);
                float half = Mathf.Lerp(from.HalfWidth, to.HalfWidth, f), reach = half + Overlap;
                // 샘 웅덩이의 뒤쪽 절반은 강 가운데 선보다 위에 있다.
                if (row < Behind) at -= flow * ((Behind - row) * reach / Behind);
                if (row > 0) length += row <= Behind ? reach / Behind : Vector2.Distance(from.At, to.At) / Split;
                for (int k = 0; k < columns; k++)
                {
                    float s = (k * 2f / Across - 1f) * reach;
                    int v = row * columns + k;
                    float x = at.x - flow.y * s, z = at.y + flow.x * s;
                    float ground = Map.Field.SampleHeight(x, z);
                    // 지형 칸은 물보다 성겨서, 급한 곳에서는 물이 땅에 파묻히거나 허공에 뜬다. 그런 곳은 땅을 타고 흐르게 붙인다.
                    // 샘 웅덩이는 둥글고 잔잔하다. 땅에 붙이면 물이 뒤쪽 벽을 타고 올라가 네모난 물거품이 된다.
                    float back = row < Behind ? (Behind - row) * reach / Behind : 0f;
                    inside[v] = half + Map.River.Ragged(x, z, half) - Mathf.Sqrt(s * s + back * back);
                    steep[v] = Mathf.Clamp01((from.Grade - to.Grade - 0.2f) / 0.4f) * Mathf.Clamp01(i + f - IslandLandmarks.SpringPoints + 1.5f);
                    bed[v] = ground;
                    vertices[v] = new Vector3(x, Hug(v, Map.River.SurfaceAt(i + f, x, z)), z);
                    flows[v] = flow;
                    uv[v] = new Vector2(length, s);
                    // 바다 위에서는 둑이 물 띠를 가려 주지 않으므로 옆 가장자리도 넓게 옅어진다.
                    float offshore = Mathf.Clamp01((i + f - (n - 11)) / 5f);
                    uv2[v].x = Mathf.Clamp01((n - 1 - i - f) / 7f) * Mathf.Lerp(1f, Mathf.Clamp01(inside[v] / 2.6f), offshore);
                    murk[v] = new Color(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 0.75f, (i + f) / (n - 1))), 0f, 0f, 1f);
                    if (row == 0 || k == 0) continue;
                    int q = v - columns;
                    triangles[t++] = q - 1;
                    triangles[t++] = v - 1;
                    triangles[t++] = v;
                    triangles[t++] = q - 1;
                    triangles[t++] = v;
                    triangles[t++] = q;
                }
            }
            // 땅에 붙인 자리의 꺾임을 이웃과 섞어 편다.
            var level = new float[vertices.Length];
            for (int pass = 0; pass < 3; pass++)
            {
                for (int v = 0; v < level.Length; v++) level[v] = vertices[v].y;
                for (int row = 1; row + 1 < rows; row++)
                    for (int k = 1; k + 1 < columns; k++)
                    {
                        int v = row * columns + k;
                        float mean = (level[v] * 2f + level[v - columns] + level[v + columns] + level[v - 1] + level[v + 1]) / 6f;
                        vertices[v].y = Hug(v, Mathf.Lerp(level[v], mean, steep[v]));
                    }
            }
            for (int v = 0; v < vertices.Length; v++)
            {
                int before = v >= columns ? v - columns : v, after = v + columns < vertices.Length ? v + columns : v;
                // 빛과 물거품은 실제로 그려지는 물의 경사를 따른다.
                float run = new Vector2(vertices[after].x - vertices[before].x, vertices[after].z - vertices[before].z).magnitude;
                float slope = Mathf.Clamp((vertices[before].y - vertices[after].y) / Mathf.Max(0.3f, run), 0f, 2f);
                normals[v] = new Vector3(flows[v].x * slope, 1f, flows[v].y * slope).normalized;
                uv2[v] = new Vector4(uv2[v].x, slope, vertices[v].y - bed[v], inside[v]);
            }
            WaterMesh(root, "RiverWater", vertices, normals, uv, uv2, murk, triangles);

            float Hug(int v, float y)
            {
                float film = Mathf.Lerp(-0.1f, 0.22f, Mathf.Clamp01(inside[v] / 0.5f + 0.5f));
                return Mathf.Lerp(y, Mathf.Clamp(y, bed[v] + film, bed[v] + Mathf.Max(film, 0.55f)), steep[v]);
            }
        }

        /// <summary>
        /// 강바닥이 해수면보다 낮은 하류에서 바다 수면이 강 속에 한 겹 더 보이지 않게, 해수면 높이에 바다를 가리는 얇은 덩어리를 깝니다.
        /// 강물이 옅어지며 바다로 바뀌는 하구 끝에서는 바다가 보여야 하므로 그 앞에서 끝납니다.
        /// </summary>
        private void BuildRiverSeaMask(Transform root, IReadOnlyList<IslandRiverPoint> points)
        {
            const float Overlap = 2f;
            var shader = LandmarkModels.RiverSeaMask;
            if (shader == null) return;
            int last = points.Count - 8, first = last;
            // 바깥 굽이는 가운데보다 깊게 파여 있어 넉넉히 위쪽부터 덮는다.
            while (first > 1 && points[first - 1].Surface - points[first - 1].Depth * 1.3f < 0.4f) first--;
            if (last - first < 1) return;
            // 네모난 관 모양 덩어리. y = ±1은 셰이더가 해수면 위아래 두께로 바꾼다.
            int rows = last - first + 1, t = 0;
            var vertices = new Vector3[rows * 4];
            var triangles = new int[(rows - 1) * 24 + 12];
            for (int row = 0; row < rows; row++)
            {
                var p = points[first + row];
                var flow = (points[first + row + 1].At - points[first + row - 1].At).normalized;
                var side = new Vector2(-flow.y, flow.x) * (p.HalfWidth + Overlap);
                int v = row * 4;
                vertices[v] = new Vector3(p.At.x - side.x, -1f, p.At.y - side.y);
                vertices[v + 1] = new Vector3(p.At.x - side.x, 1f, p.At.y - side.y);
                vertices[v + 2] = new Vector3(p.At.x + side.x, 1f, p.At.y + side.y);
                vertices[v + 3] = new Vector3(p.At.x + side.x, -1f, p.At.y + side.y);
                for (int k = 0; row > 0 && k < 4; k++) Quad(v - 4 + (k + 1) % 4, v + (k + 1) % 4, v + k, v - 4 + k);
            }
            Quad(3, 2, 1, 0);
            int end = (rows - 1) * 4;
            Quad(end, end + 1, end + 2, end + 3);
            var mesh = new Mesh { name = "RiverSeaMask", vertices = vertices, triangles = triangles };
            mesh.RecalculateBounds();
            var bounds = mesh.bounds;
            bounds.Expand(1f);
            mesh.bounds = bounds;
            // 바다(3000) 바로 앞에서 가리고 바로 뒤에서 되돌려야, 강물(3010)과 물방울은 그대로 그려진다.
            var hide = new Material(shader) { name = "RiverSeaHide", renderQueue = 2999 };
            hide.SetShaderPassEnabled("SRPDefaultUnlit", false);
            var restore = new Material(shader) { name = "RiverSeaRestore", renderQueue = 3001 };
            restore.SetShaderPassEnabled("UniversalForward", false);
            Part(root, "RiverSeaHide", mesh, new[] { hide }).shadowCastingMode = ShadowCastingMode.Off;
            Part(root, "RiverSeaRestore", mesh, new[] { restore }).shadowCastingMode = ShadowCastingMode.Off;

            void Quad(int a, int b, int c, int d)
            {
                triangles[t++] = a;
                triangles[t++] = b;
                triangles[t++] = c;
                triangles[t++] = a;
                triangles[t++] = c;
                triangles[t++] = d;
            }
        }

        private void WaterMesh(Transform root, string name, Vector3[] vertices, Vector3[] normals, Vector2[] uv, Vector4[] uv2, Color[] colors, int[] triangles)
        {
            var mesh = new Mesh { name = name, indexFormat = vertices.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16, vertices = vertices, normals = normals, uv = uv, colors = colors };
            mesh.SetUVs(1, uv2);
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            var material = LandmarkModels.River;
            if (material == null) material = _profile.PondWaterMaterial != null ? _profile.PondWaterMaterial : PondMaterial();
            Part(root, name, mesh, new[] { material }).shadowCastingMode = ShadowCastingMode.Off;
        }

        private static MeshRenderer Part(Transform root, string name, Mesh mesh, Material[] materials)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            return renderer;
        }

        // ---------------- 물가 꾸미기 (장식이라 생성 데이터에는 넣지 않음) ----------------

        /// <summary>물가와 강바닥의 자갈 수천 개. 하나씩 오브젝트로 두면 무거우므로 구간마다 메시 하나로 묶고 멀면 그리지 않습니다.</summary>
        private void BuildRiverPebbles(Transform root, IReadOnlyList<IslandRiverPoint> points)
        {
            const int Chunk = 10, Shore = 60;
            var materials = LandmarkModels.RiverStones;
            if (System.Array.IndexOf(materials, null) >= 0) return;
            var rng = new DeterministicRandom(SeedHash.Combine(Map.Seed, SeedHash.Id("river-pebbles")));
            var small = PebbleShapes(rng, 6, 0);
            var large = PebbleShapes(rng, 6, 1);
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>[materials.Length];
            for (int m = 0; m < triangles.Length; m++) triangles[m] = new List<int>();

            for (int start = 1; start < points.Count - 5; start += Chunk)
            {
                vertices.Clear();
                normals.Clear();
                foreach (var list in triangles) list.Clear();
                for (int i = start; i < Mathf.Min(start + Chunk, points.Count - 5); i++)
                {
                    var p = points[i];
                    var flow = (points[i + 1].At - points[i - 1].At).normalized;
                    // 물가 자갈 뒤에는 강바닥 전체에 흩어진 자갈을, 폭에 맞춰 깐다.
                    int count = Shore + Mathf.RoundToInt(p.HalfWidth * 22f);
                    for (int k = 0; k < count; k++)
                    {
                        // 자갈은 굽이 안쪽에 넓게 쌓이고, 바깥쪽에는 물가에만 조금 있다.
                        float side = rng.NextFloat() < 0.5f + 0.35f * p.Bend ? 1f : -1f, inner = Mathf.Max(0f, side * p.Bend);
                        float spread = rng.NextFloat() + rng.NextFloat() - 1f, along = rng.Range(-1.2f, 1.2f), size = rng.NextFloat(), roll = rng.NextFloat();
                        float tilt = rng.Range(-12f, 12f), yaw = rng.Range(0f, 360f), flatness = rng.Range(0.5f, 0.8f), narrow = rng.Range(0.7f, 1f);
                        int shape = rng.Range(0, 6);
                        float away = p.HalfWidth - inner * p.HalfWidth * 0.35f + 0.3f + spread * (2f + 1.8f * inner);
                        if (k >= Shore) away = p.HalfWidth * rng.NextFloat();
                        var at = p.At + flow * along + new Vector2(-flow.y, flow.x) * (side * away);
                        // 바닥 자갈은 고르게 깔리지 않고 군데군데 몰린다.
                        if (k >= Shore && ValueNoise.Fbm(Map.Seed, at.x / 3.5f, at.y / 3.5f, 2) < roll - 0.65f) continue;
                        float r = (k < Shore ? 0.035f : 0.05f) + 0.27f * size * size * size * size, ground = Map.Field.SampleHeight(at.x, at.y);
                        // 가파른 벽에는 돌이 얹혀 있지 못한다.
                        if (Map.Field.SampleSlope(at.x, at.y) > 36f) continue;
                        int material = ground < Map.River.SurfaceAt(i, at.x, at.y) + 0.06f ? 0 : roll < 0.5f ? 1 : roll < 0.8f ? 2 : 3;
                        var turn = Quaternion.Euler(tilt, yaw, 0f);
                        var scale = new Vector3(r, r * flatness, r * narrow);
                        var (points3, faces) = r > 0.12f ? large[shape] : small[shape];
                        int first = vertices.Count;
                        foreach (var v in points3)
                        {
                            vertices.Add(new Vector3(at.x, ground + r * flatness * 0.35f, at.y) + turn * Vector3.Scale(v, scale));
                            normals.Add(turn * new Vector3(v.x / scale.x, v.y / scale.y, v.z / scale.z).normalized);
                        }
                        foreach (int f in faces) triangles[material].Add(first + f);
                    }
                }
                if (vertices.Count == 0) continue;
                var mesh = new Mesh { name = "RiverPebbles", indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16, subMeshCount = materials.Length };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                for (int m = 0; m < triangles.Length; m++) mesh.SetTriangles(triangles[m], m);
                mesh.RecalculateBounds();
                var part = Part(root, "RiverPebbles", mesh, materials);
                part.shadowCastingMode = ShadowCastingMode.Off;
                var lod = part.gameObject.AddComponent<LODGroup>();
                lod.SetLODs(new[] { new LOD(0.16f, new Renderer[] { part }) });
                lod.RecalculateBounds();
            }
        }

        /// <summary>물에 닳은 돌 모양 몇 가지(반지름 약 1). detail 0 = 면 20개, 1 = 80개.</summary>
        private static (Vector3[] Points, int[] Faces)[] PebbleShapes(DeterministicRandom rng, int count, int detail)
        {
            const float G = 1.618034f;
            var corners = new List<Vector3>
            {
                new Vector3(-1, G, 0), new Vector3(1, G, 0), new Vector3(-1, -G, 0), new Vector3(1, -G, 0), new Vector3(0, -1, G), new Vector3(0, 1, G),
                new Vector3(0, -1, -G), new Vector3(0, 1, -G), new Vector3(G, 0, -1), new Vector3(G, 0, 1), new Vector3(-G, 0, -1), new Vector3(-G, 0, 1),
            };
            var faces = new List<int>
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            for (int pass = 0; pass < detail; pass++)
            {
                var split = new List<int>();
                var middle = new Dictionary<(int, int), int>();
                for (int f = 0; f < faces.Count; f += 3)
                {
                    int a = faces[f], b = faces[f + 1], c = faces[f + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    split.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                faces = split;

                int Mid(int a, int b)
                {
                    var key = a < b ? (a, b) : (b, a);
                    if (middle.TryGetValue(key, out int at)) return at;
                    corners.Add((corners[a].normalized + corners[b].normalized) * 0.5f);
                    return middle[key] = corners.Count - 1;
                }
            }
            // 유니티는 시계 방향 면이 앞면이다.
            for (int f = 0; f < faces.Count; f += 3)
            {
                Vector3 a = corners[faces[f]], b = corners[faces[f + 1]], c = corners[faces[f + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f) (faces[f + 1], faces[f + 2]) = (faces[f + 2], faces[f + 1]);
            }
            var shapes = new (Vector3[], int[])[count];
            for (int s = 0; s < count; s++)
            {
                var points = new Vector3[corners.Count];
                for (int i = 0; i < points.Length; i++) points[i] = corners[i].normalized * rng.Range(0.8f, 1.12f);
                shapes[s] = (points, faces.ToArray());
            }
            return shapes;
        }

        /// <summary>물살이 잔잔한 물가의 풀 포기와 떠밀려 온 나무. 연못 물가 모델을 같이 씁니다.</summary>
        private void BuildRiverPlants(Transform root, IReadOnlyList<IslandRiverPoint> points)
        {
            if (_profile.PondShorePrefab == null) return;
            GameObject reed = null, sedge = null, wood = null;
            foreach (var filter in _profile.PondShorePrefab.GetComponentsInChildren<MeshFilter>(true))
            {
                string mesh = filter.sharedMesh != null ? filter.sharedMesh.name : "";
                if (reed == null && mesh.Contains("Reed")) reed = filter.gameObject;
                else if (sedge == null && mesh.Contains("Sedge")) sedge = filter.gameObject;
                else if (wood == null && mesh.Contains("Driftwood")) wood = filter.gameObject;
            }
            var rng = new DeterministicRandom(SeedHash.Combine(Map.Seed, SeedHash.Id("river-plants")));
            // 샘 둘레 바위틈의 풀.
            var down = (points[2].At - points[0].At).normalized;
            for (int k = 0; k < 16 && sedge != null; k++)
            {
                float a = rng.Range(-1.6f, 1.6f), away = rng.Range(0.3f, 3.2f), yaw = rng.Range(0f, 360f), size = rng.Range(0.8f, 1.6f);
                float cos = Mathf.Cos(a), sin = Mathf.Sin(a);
                Plant(sedge, points[0].At + new Vector2(-down.x * cos + down.y * sin, -down.x * sin - down.y * cos) * (points[0].HalfWidth + away), 0f, yaw, size, 0.04f);
            }
            int nextWood = 14;
            for (int i = 2; i < points.Count - 12; i++)
            {
                var flow = (points[i + 1].At - points[i - 1].At).normalized;
                // 떠내려오다 강바닥에 박힌 나무. 물살을 따라 눕고 한쪽 끝만 물 위로 나온다.
                if (i >= nextWood && wood != null && points[i].HalfWidth > 2f && points[i - 1].Surface - points[i + 1].Surface < 0.5f)
                {
                    nextWood = i + rng.Range(9, 24);
                    float lean = rng.Range(-14f, 14f), heading = Mathf.Atan2(flow.x, flow.y) * Mathf.Rad2Deg + 90f + rng.Range(-40f, 40f);
                    Plant(wood, points[i].At + new Vector2(-flow.y, flow.x) * (points[i].HalfWidth * rng.Range(-0.8f, 0.8f)), lean, heading, rng.Range(1.1f, 1.9f), 0.05f);
                }
                bool calm = points[i - 1].Surface - points[i + 1].Surface < 0.35f;
                for (int side = -1; side <= 1; side += 2)
                {
                    float roll = rng.NextFloat(), kind = rng.NextFloat(), away = rng.Range(-0.9f, 0.7f), yaw = rng.Range(0f, 360f), size = rng.Range(0.8f, 1.5f);
                    // 군데군데 무리 지어 난다.
                    float patch = ValueNoise.Fbm(Map.Seed, points[i].At.x / 14f + side * 7f, points[i].At.y / 14f, 2);
                    if (roll > (calm ? 0.35f : 0.12f) + patch * 0.9f) continue;
                    var prefab = kind < 0.06f ? wood : calm && kind < 0.5f ? reed : sedge;
                    if (prefab == null) continue;
                    var at = points[i].At + new Vector2(-flow.y, flow.x) * (side * (points[i].HalfWidth + away));
                    // 물에 잠긴 자리에는 키 큰 부들만 선다.
                    if (prefab == sedge && away < -0.1f) continue;
                    Plant(prefab, at, 0f, yaw, prefab == wood ? 1f : size, 0.04f);
                }
            }

            void Plant(GameObject prefab, Vector2 at, float lean, float yaw, float size, float sink)
            {
                var go = Spawn(prefab, new Vector3(at.x, Map.Field.SampleHeight(at.x, at.y) - sink, at.y), Quaternion.Euler(0f, yaw, lean), root);
                go.transform.localScale = prefab.transform.lossyScale * size;
            }
        }
    }
}
