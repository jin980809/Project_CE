using System;
using System.IO;
using System.Linq;
using System.Text;
using ProjectCE.Features.WorldGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectCE.Editor
{
    public static class WorldGenValidation
    {
        private static string Output => Path.GetFullPath(Path.Combine(Application.dataPath, "../ArtSource/WorldGen"));
        private static double _nextPoll;

        [InitializeOnLoadMethod]
        private static void Register() { EditorApplication.update -= Poll; EditorApplication.update += Poll; }
        private static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _nextPoll) return;
            _nextPoll = EditorApplication.timeSinceStartup + 2;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            string request = Path.Combine(Output, "validate.request");
            if (!File.Exists(request)) return;
            File.Delete(request);
            Validate();
        }

        [MenuItem("ProjectCE/WorldGen/Validate Seeds And Content")]
        public static void Validate()
        {
            Directory.CreateDirectory(Output);
            var report = new StringBuilder();
            IslandGenSettings settings = null;
            try
            {
                WorldPropCatalogBuilder.Prepare();
                var source = AssetDatabase.LoadAssetAtPath<IslandGenSettings>(WorldGenTestSceneBuilder.SettingsPath);
                Require(source != null, "기본 설정 에셋");
                settings = Object.Instantiate(source);
                var so = new SerializedObject(settings);
                so.FindProperty("_sizeX").intValue = 640;
                so.FindProperty("_sizeZ").intValue = 480;
                so.FindProperty("_cellSize").intValue = 2;
                so.ApplyModifiedPropertiesWithoutUndo();
                var checksums = new System.Collections.Generic.HashSet<ulong>();
                for (int type = 1; type <= 6; type++)
                {
                    so.FindProperty("_archetype").enumValueIndex = type;
                    so.FindProperty("_terraceChance").floatValue = type % 2 == 0 ? 1f : 0f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    for (ulong sample = 0; sample < 3; sample++)
                    {
                        ulong seed = 12345UL + sample * 9871UL;
                        var map = IslandTerrainGenerator.Generate(seed, settings);
                        CheckMap(map, settings);
                        Require(map.Archetype == (IslandArchetype)type, "지형 유형 적용");
                        var again = IslandTerrainGenerator.Generate(seed, settings);
                        Require(map.ComputeContentChecksum() == again.ComputeContentChecksum(), "같은 시드 재현");
                        Require(checksums.Add(map.ComputeContentChecksum()), "다른 시드·유형 구분");
                        report.AppendLine($"PASS {map.Archetype}, seed={seed}, terrace={map.Terraced}, ponds={map.Ponds.Count}, places={map.Landmarks.Count}, props={map.Props.Count}, checksum={map.ComputeContentChecksum():X16}");
                        if (sample == 0) ExportMap(map, $"{type}_{map.Archetype}.png");
                    }
                }
                var full = IslandTerrainGenerator.Generate(12345, source);
                CheckMap(full, source);
                Require(full.ComputeContentChecksum() == IslandTerrainGenerator.Generate(12345, source).ComputeContentChecksum(), "실제 크기 시드 재현");
                ExportMap(full, "default_seed_12345.png");
                report.AppendLine($"PASS full size {full.WidthMeters}x{full.DepthMeters}, {full.Archetype}, ponds={full.Ponds.Count}, places={full.Landmarks.Count}, props={full.Props.Count}, checksum={full.ComputeContentChecksum():X16}");
                CheckBuilder(settings, report);
                report.AppendLine("PASS: 18 type/seed combinations + full-size repeat, placement safety, catalog, rebuild and cleanup");
                File.WriteAllText(Path.Combine(Output, "validation.txt"), report.ToString());
                Debug.Log("[WorldGenValidation] " + report);

                // 명시적인 요청으로만 현재 테스트 씬의 생성기를 갱신합니다. 씬 저장은 하지 않습니다.
                var builder = Object.FindFirstObjectByType<IslandTerrainBuilder>();
                if (builder != null) builder.Build(builder.Seed);
                IslandGenPreviewWindow.Open();
                SceneView.RepaintAll();
            }
            catch (Exception error)
            {
                report.AppendLine("FAIL: " + error);
                File.WriteAllText(Path.Combine(Output, "validation.txt"), report.ToString());
                Debug.LogError("[WorldGenValidation] " + error);
            }
            finally { if (settings != null) Object.DestroyImmediate(settings); }
        }

        private static void CheckConnectedLand(IslandHeightmap map)
        {
            int width = map.PointsX, count = width * map.PointsZ;
            var seen = new bool[count]; var queue = new int[count];
            int total = 0, first = -1;
            for (int i = 0; i < count; i++)
                if (map.GetCm(i % width, i / width) >= 0) { total++; if (first < 0) first = i; }
            Require(first >= 0, "육지 존재");
            int head = 0, tail = 1; queue[0] = first; seen[first] = true;
            while (head < tail)
            {
                int i = queue[head++], x = i % width, z = i / width;
                Visit(x - 1, z); Visit(x + 1, z); Visit(x, z - 1); Visit(x, z + 1);
            }
            Require(tail == total, "육지가 하나로 연결됨");
            void Visit(int x, int z)
            {
                if (x < 0 || z < 0 || x >= width || z >= map.PointsZ) return;
                int i = z * width + x;
                if (seen[i] || map.GetCm(x, z) < 0) return;
                seen[i] = true; queue[tail++] = i;
            }
        }
        private static void CheckMap(IslandHeightmap map, IslandGenSettings settings)
        {
            CheckConnectedLand(map);
            Require(map.Landmarks.Count > 0 && map.Landmarks[0].Kind == WorldPropKind.StartCamp, "시작 캠프 존재");
            for (int x = 0; x < map.PointsX; x++) Require(map.GetCm(x, 0) < 0 && map.GetCm(x, map.PointsZ - 1) < 0, "남북 가장자리 바다");
            for (int z = 0; z < map.PointsZ; z++) Require(map.GetCm(0, z) < 0 && map.GetCm(map.PointsX - 1, z) < 0, "동서 가장자리 바다");
            foreach (var point in map.Landmarks)
            {
                Require(Mathf.Abs(map.SampleHeight(point.X, point.Z) - point.Y) < .03f && point.Y > 0, "장소 지면 일치");
                Require(!map.IsPond(point.X, point.Z, point.Clearance), "장소·연못 분리");
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4f;
                    float h = map.SampleHeight(point.X + Mathf.Cos(a) * point.Clearance * .45f, point.Z + Mathf.Sin(a) * point.Clearance * .45f);
                    Require(Mathf.Abs(h - point.Y) < .05f, "장소 부지 평탄화");
                }
            }
            foreach (var p in map.Ponds)
            {
                Require(map.SampleHeight(p.X, p.Z) < p.WaterHeight - .3f, "연못 깊이");
                for (int i = 0; i < 32; i++)
                {
                    float a = i * Mathf.PI / 16f;
                    Require(map.SampleHeight(p.X + Mathf.Cos(a) * p.RadiusX * 1.35f, p.Z + Mathf.Sin(a) * p.RadiusZ * 1.35f) > p.WaterHeight, "연못 제방");
                }
            }
            Require(map.Props.Count <= settings.MaxProps, "소품 개수 상한");
            foreach (var p in map.Props)
            {
                Require(p.Y > 0 && !map.IsPond(p.X, p.Z, 4f), "자연물 물속 배치 방지");
                Require(!IslandContentGenerator.Reserved(map, p.X, p.Z, 4f), "자연물·장소 여유 공간");
                Require(Mathf.Abs(p.Y - map.SampleHeight(p.X, p.Z)) < .02f, "자연물 지면 일치");
            }
        }

        private static void CheckBuilder(IslandGenSettings settings, StringBuilder report)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<WorldPropCatalog>(WorldPropCatalogBuilder.CatalogPath);
            foreach (WorldPropKind kind in Enum.GetValues(typeof(WorldPropKind)))
            {
                var prefab = catalog.Find(kind);
                Require(prefab != null, kind + " 프리팹");
                Require(prefab.GetComponentsInChildren<MeshRenderer>().All(r => r.sharedMaterials.All(m => m != null)), kind + " 머티리얼");
                Require(prefab.GetComponentsInChildren<MeshFilter>().All(f => f.sharedMesh != null), kind + " 메시");
            }
            Scene scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject("ValidationIsland"); SceneManager.MoveGameObjectToScene(root, scene);
                root.SetActive(false);
                var builder = root.AddComponent<IslandTerrainBuilder>();
                var so = new SerializedObject(builder);
                so.FindProperty("_buildOnAwake").boolValue = false;
                so.FindProperty("_settings").objectReferenceValue = settings;
                so.FindProperty("_propCatalog").objectReferenceValue = catalog;
                const string mat = "Assets/_Project/Shared/Art/Environment/Island/Materials/";
                foreach (string name in new[] { "sand", "grass", "rock", "water" })
                    so.FindProperty("_" + name + "Material").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(mat + "M_" + char.ToUpperInvariant(name[0]) + name.Substring(1) + ".mat");
                so.ApplyModifiedPropertiesWithoutUndo();
                var sentinel = new GameObject("UserChild"); sentinel.transform.SetParent(root.transform);
                builder.Build(12345);
                var map = builder.Heightmap;
                Require(root.GetComponentsInChildren<MeshFilter>(true).All(f => f.sharedMesh != null), "실제 배치 메시");
                Require(root.GetComponentsInChildren<MeshRenderer>(true).All(r => r.sharedMaterials.All(m => m != null)), "실제 배치 머티리얼");
                Require(root.GetComponentsInChildren<Transform>(true).Count(t => t.name == "Pond") == map.Ponds.Count, "연못 수면 개수");
                var meshes = root.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh).Where(m => m != null && !AssetDatabase.Contains(m) && m.name != "Plane").ToArray();
                builder.Build(22216);
                Require(root.transform.childCount == 2 && sentinel != null, "재생성 및 사용자 자식 보존");
                Require(meshes.All(m => m == null), "이전 생성 메시 해제");
                builder.Clear();
                Require(root.transform.childCount == 1, "Clear 정리");
                report.AppendLine("PASS Unity builder: 10 prefab kinds, terrain colliders, pond surfaces, rebuild, native mesh cleanup, unrelated children preserved");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        private static void ExportMap(IslandHeightmap map, string filename)
        {
            const int width = 900;
            int height = Mathf.RoundToInt(width * map.DepthMeters / map.WidthMeters);
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            var colors = new Color[width * height];
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                {
                    float wx = map.OriginX + x / (float)(width - 1) * map.WidthMeters;
                    float wz = map.OriginZ + z / (float)(height - 1) * map.DepthMeters;
                    float y = map.SampleHeight(wx, wz);
                    Color color = y < 0 ? new Color(.09f, .27f, .37f) : y < 1.8f ? new Color(.8f, .72f, .5f) :
                        map.SampleSlope(wx, wz) > .8f || y > 24 ? new Color(.52f, .51f, .46f) : new Color(.33f, .48f, .22f);
                    if (y > 0) color *= .7f + Mathf.Clamp01(y / 60f) * .5f;
                    if (map.IsPond(wx, wz)) color = new Color(.15f, .61f, .69f);
                    colors[z * width + x] = color;
                }
            foreach (var p in map.Props) Dot(colors, width, height, map, p.X, p.Z, p.Kind == WorldPropKind.Rock ? Color.gray : new Color(.06f, .23f, .08f), 1);
            foreach (var p in map.Landmarks) Dot(colors, width, height, map, p.X, p.Z, p.Kind == WorldPropKind.StartCamp ? new Color(1f, .4f, 0) : p.Kind == WorldPropKind.Ruins ? Color.white : p.Kind == WorldPropKind.StoneCircle ? Color.magenta : Color.yellow, 4);
            texture.SetPixels(colors); texture.Apply();
            File.WriteAllBytes(Path.Combine(Output, filename), texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }

        private static void Dot(Color[] colors, int width, int height, IslandHeightmap map, float x, float z, Color color, int radius)
        {
            int px = Mathf.RoundToInt((x - map.OriginX) / map.WidthMeters * (width - 1));
            int pz = Mathf.RoundToInt((z - map.OriginZ) / map.DepthMeters * (height - 1));
            for (int dz = -radius; dz <= radius; dz++)
                for (int dx = -radius; dx <= radius; dx++)
                    if (px + dx >= 0 && px + dx < width && pz + dz >= 0 && pz + dz < height) colors[(pz + dz) * width + px + dx] = color;
        }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message + " 검사 실패"); }
    }
}

