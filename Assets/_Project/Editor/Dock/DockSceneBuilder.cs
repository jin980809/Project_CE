using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ProjectCE.Core;
using ProjectCE.Features.DayNight;
using ProjectCE.Features.Dock;
using ProjectCE.Features.WorldGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace ProjectCE.Editor
{
    /// <summary>
    /// 출발 전 대기맵(선착장) 씬을 만든다. 메뉴: ProjectCE/Dock/Build Dock Scene
    ///
    /// 자리는 기획이 준 배치표(Features/Dock/Layout/*.csv)를 그대로 읽는다. 배치가 바뀌면 csv를 바꾸고 다시 실행하면 된다.
    /// 좌표는 배치표와 같다: 건물 가운데 땅이 (0, 0, 0), +X 동(부두), +Z 북(절벽), 물 표면 Y -0.8.
    /// 환경 프리팹의 바다는 월드 Y 0이라, 선착장 전체(Dock)를 그만큼 올려서 맞춘다.
    /// 땅은 배치표에 없어서 참고 사진(주변 마을)을 보고 여기서 만든다.
    /// </summary>
    public static class DockSceneBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/Main/Dock.unity";
        private const string FeatureDir = "Assets/_Project/Features/Dock/";
        private const string PrefabDir = FeatureDir + "Art/Prefabs/";
        private const string PropsPath = FeatureDir + "Layout/DockProps.csv";
        private const string TownPath = FeatureDir + "Layout/TownProps.csv";
        private const string PierMeshPath = FeatureDir + "Art/Models/DockPier.asset";
        private const string TerrainPath = FeatureDir + "Art/Terrain/DockTerrain.asset";
        private const string ProfilePath = "Assets/_Project/Data/WorldGen/IslandBiomeProfile_PureNature.asset";

        // 배치표 기준 물 표면 높이.
        private const float Water = -.8f;
        // 울타리를 땅에 묻는 깊이(m). 모델의 판자가 기준점보다 0.1m 위에서 시작해서, 그보다 깊어야 판자 밑이 뜨지 않는다.
        private const float FenceSink = .25f;

        // 땅: 한 변 400m, 높이 -6~34m. 배치표 좌표에서 (TerrainX, TerrainZ)부터 시작한다.
        private const int HeightResolution = 513, SurfaceResolution = 512;
        private const float TerrainSize = 400f, TerrainX = -190f, TerrainZ = -200f, TerrainMin = -6f, TerrainRange = 40f;
        private const float SeaFloor = -4.5f;
        // 멈춰 둘 시각(하루 비율, 0.5 = 정오).
        private const float DayTime = .4f;

        // 플레이 구역(읽어주세요.md: X -8.1, Z -14.5, Z 23.5). 남쪽은 넓힌 기념품점 뒤로 지나다니게 울타리(Z -16) 앞까지 물렸다. 동쪽은 부표 줄(X 32.5) 안쪽.
        private const float West = -8.1f, East = 32f, South = -15.5f, North = 23.5f;

        // 사다리를 못 세우는 예시 흙 비탈(배치표: 지름 약 5m, 높이 1.6m).
        private static readonly Vector2 Mound = new Vector2(-7f, 11.2f);
        // 먼바다 작은 섬 두 개. 배치표의 야자수가 이 자리에 모여 있다: x, z, 반지름.
        private static readonly Vector3[] Islets = { new Vector3(112f, 63f, 13f), new Vector3(137.5f, -53f, 15f) };

        // 같은 이름의 프리팹·모델이 여러 개라 배치표 이름마다 쓸 것을 정해 둔다. 여기 없으면 선착장 프리팹에서 찾는다.
        private static readonly string[] GameModelDirs =
        {
            PrefabDir,
            "Assets/_Project/Features/Inventory/Art/HeldItems/Prefabs/",
            "Assets/_Project/Core/Resources/WorldProps/",
            "Assets/_Project/Features/WorldGen/Art/WreckageProps/Prefabs/",
            "Assets/_Project/Features/WorldGen/Art/CoastalFloatplane/Prefabs/",
            "Assets/_Project/Features/Escape/Art/Captain/",
            "Assets/BK/PureNature_Islands/Prefabs/Rocks/",
            "Assets/BK/PureNature_Islands/Prefabs/Trees/",
            "Assets/BK/PureNature_Islands/Prefabs/Plants/",
        };

        private struct Row
        {
            public string Model, Note;
            public Vector3 Position;
            public bool OnGround;
            public float Yaw, Height;
        }

        [MenuItem("ProjectCE/Dock/Build Dock Scene")]
        public static void Build()
        {
            if (File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("선착장 씬", $"{ScenePath}가 이미 있습니다. 새로 만들어 덮어쓸까요?", "덮어쓰기", "취소"))
            {
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var profile = AssetDatabase.LoadAssetAtPath<IslandBiomeProfile>(ProfilePath);
            if (profile == null || profile.EnvironmentPrefab == null)
            {
                EditorUtility.DisplayDialog("선착장 씬", "섬 프로필이나 환경 프리팹이 없습니다: " + ProfilePath, "확인");
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var environment = (GameObject)PrefabUtility.InstantiatePrefab(profile.EnvironmentPrefab);
            float sea = SeaLevel(environment.transform);
            StopClock(environment);

            var dock = new GameObject("Dock").transform;
            dock.position = Vector3.up * (sea - Water);

            var bumps = TownBumps();
            var terrain = BuildTerrain(dock, profile, bumps);
            var missing = new SortedSet<string>();
            PlaceProps(dock, missing);
            PlaceTown(dock, bumps, missing);
            BuildWalls(dock);
            BuildPlayer(dock, terrain, sea);
            BuildMapFrame(dock);
            BuildShop(dock, missing);

            // 하늘·안개·주변광은 씬 설정이라 저장 전에 한 번 적용한다.
            var atmosphere = Object.FindFirstObjectByType<IslandAtmosphere>();
            if (atmosphere != null) atmosphere.Apply();

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AddToBuildSettings();
            if (missing.Count > 0) Debug.LogWarning("[DockSceneBuilder] 모델을 찾지 못해 빠진 것: " + string.Join(", ", missing));
            Debug.Log($"[DockSceneBuilder] 선착장 씬을 만들었습니다: {ScenePath}. Play하면 바로 걸어 다닐 수 있습니다.");
        }

        // 대기맵은 늘 맑은 낮이다(기획 C01). 그대로 두면 몇 분 뒤 밤이 된다.
        private static void StopClock(GameObject environment)
        {
            var cycle = environment.GetComponentInChildren<DayNightCycle>(true);
            if (cycle == null)
            {
                Debug.LogWarning("[DockSceneBuilder] 낮밤(DayNightCycle)을 찾지 못해 시간을 멈추지 못했습니다.");
                return;
            }

            var so = new SerializedObject(cycle);
            so.FindProperty("_autoAdvance").boolValue = false;
            so.FindProperty("_time").floatValue = DayTime;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static float SeaLevel(Transform environment)
        {
            foreach (var t in environment.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("Water (", System.StringComparison.Ordinal)) return t.position.y;
            }

            Debug.LogWarning("[DockSceneBuilder] 바다 타일을 찾지 못해 바다 높이를 0으로 봅니다.");
            return 0f;
        }

        // ---------------- 땅 ----------------

        private static float Smooth(float from, float to, float value) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

        // 물가까지의 거리(m). 0이면 물가, 클수록 뭍 안쪽, 음수면 바다.
        private static float Inland(float x, float z)
        {
            float far = Mathf.Abs(z);
            // 선착장 앞은 물가가 X 8.6. 작은 부두(Z ±42) 쪽은 안으로 들어가고, 마을 끝을 지나면 서쪽으로 휜다.
            float shore = 8.6f - 4.5f * Mathf.Exp(-Mathf.Pow((far - 44f) / 11f, 2f)) - .03f * Mathf.Pow(Mathf.Max(0f, far - 120f), 2f);
            return Mathf.Min(shore - x, x + 145f);
        }

        // 배치표 좌표에서 땅 높이(m).
        private static float Ground(float x, float z, List<Vector3> bumps)
        {
            float inland = Inland(x, z);
            float height;
            if (inland >= 2.1f) height = 0f;
            else if (inland >= 0f) height = Mathf.Lerp(Water, 0f, inland / 2.1f);
            else if (inland >= -3f) height = Mathf.Lerp(Water, -1.9f, -inland / 3f);
            else height = Mathf.Lerp(-1.9f, SeaFloor, Mathf.Clamp01((-inland - 3f) / 7f));

            // 마을 땅: 집이 놓인 높이(0~0.7m)에 맞춰 완만하게 울퉁불퉁하다. 울타리 안은 평평하게 둔다.
            float outside = Mathf.Max(Smooth(-9f, -14f, x), Mathf.Max(Smooth(-17f, -22f, z), Smooth(25f, 30f, z)));
            if (outside > 0f && inland > 2f) height += Bump(x, z, bumps) * outside * Smooth(2f, 6f, inland);

            // 마을 뒤 언덕.
            float hill = Smooth(-52f, -95f, x) * Smooth(6f, 40f, inland);
            if (hill > 0f) height += hill * (9f + 17f * Mathf.PerlinNoise(x * .022f + 40f, z * .022f + 40f));

            foreach (var islet in Islets)
            {
                float d = Vector2.Distance(new Vector2(x, z), new Vector2(islet.x, islet.y)) / islet.z;
                if (d < 1f) height = Mathf.Max(height, Mathf.Lerp(SeaFloor, 2.4f, Mathf.SmoothStep(0f, 1f, 1f - d)));
            }

            float mound = Vector2.Distance(new Vector2(x, z), Mound) / 2.5f;
            if (mound < 1f) height += 1.6f * Mathf.SmoothStep(0f, 1f, 1f - mound);
            return height;
        }

        // 마을 프리팹에서 집·전봇대가 놓인 높이를 모은다(x, 높이, z). 물에 뜬 배와 부두, 평평한 울타리는 뺀다.
        private static List<Vector3> TownBumps()
        {
            var found = new List<Vector3>();
            var town = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "CE_Dock_Town.prefab");
            if (town == null) return found;
            foreach (Transform child in town.transform)
            {
                var p = child.localPosition;
                if (p.y > -.5f && !child.name.StartsWith("CE_Town_Fence", System.StringComparison.Ordinal)) found.Add(p);
            }

            return found;
        }

        // 가까운 집일수록 크게 쳐서 높이를 평균 낸다.
        private static float Bump(float x, float z, List<Vector3> bumps)
        {
            float sum = 0f, weights = 0f;
            foreach (var b in bumps)
            {
                float d = (b.x - x) * (b.x - x) + (b.z - z) * (b.z - z);
                float w = 1f / (d * d + 1f);
                sum += b.y * w;
                weights += w;
            }

            return weights > 0f ? sum / weights : 0f;
        }

        private static Terrain BuildTerrain(Transform dock, IslandBiomeProfile profile, List<Vector3> bumps)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(TerrainPath));
            AssetDatabase.DeleteAsset(TerrainPath);
            var data = new TerrainData { name = "DockTerrain" };
            AssetDatabase.CreateAsset(data, TerrainPath);
            data.heightmapResolution = HeightResolution;
            data.size = new Vector3(TerrainSize, TerrainRange, TerrainSize);
            var heights = new float[HeightResolution, HeightResolution];
            for (var i = 0; i < HeightResolution; i++)
            for (var j = 0; j < HeightResolution; j++)
            {
                float x = TerrainX + TerrainSize * j / (HeightResolution - 1), z = TerrainZ + TerrainSize * i / (HeightResolution - 1);
                heights[i, j] = Mathf.Clamp01((Ground(x, z, bumps) - TerrainMin) / TerrainRange);
            }

            data.SetHeights(0, 0, heights);
            data.terrainLayers = profile.Layers;
            data.alphamapResolution = SurfaceResolution;
            data.baseMapResolution = 1024;
            data.SetAlphamaps(0, 0, Paint(data, profile));

            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Terrain";
            go.layer = WorldLayers.Ground;
            go.transform.SetParent(dock, false);
            go.transform.localPosition = new Vector3(TerrainX, TerrainMin, TerrainZ);
            var terrain = go.GetComponent<Terrain>();
            if (profile.TerrainMaterial != null) terrain.materialTemplate = profile.TerrainMaterial;
            terrain.heightmapPixelError = 3f;
            terrain.basemapDistance = profile.BasemapDistance;
            terrain.drawInstanced = true;
            return terrain;
        }

        // 물속·물가는 모래, 뭍은 풀, 마을 길은 모래, 흙 비탈은 진흙.
        private static float[,,] Paint(TerrainData data, IslandBiomeProfile profile)
        {
            var map = new float[SurfaceResolution, SurfaceResolution, data.alphamapLayers];
            var roles = profile.Roles;
            for (var i = 0; i < SurfaceResolution; i++)
            for (var j = 0; j < SurfaceResolution; j++)
            {
                float x = TerrainX + TerrainSize * (j + .5f) / SurfaceResolution, z = TerrainZ + TerrainSize * (i + .5f) / SurfaceResolution;
                float height = data.GetInterpolatedHeight((j + .5f) / SurfaceResolution, (i + .5f) / SurfaceResolution) + TerrainMin;
                float inland = Inland(x, z);
                bool islet = Islets.Any(s => Vector2.Distance(new Vector2(x, z), new Vector2(s.x, s.y)) < s.z);
                float grass = islet ? Smooth(0f, .6f, height) : Smooth(1.9f, 3.2f, inland);
                // 전봇대(X -18.6) 앞을 지나는 마을 길과, 문(Z -2)에서 길로 이어지는 길.
                float road = 1f - Smooth(1.7f, 2.7f, Mathf.Abs(x + 15.5f));
                road = Mathf.Max(road, x > -15.5f && x < -8f ? 1f - Smooth(.9f, 1.8f, Mathf.Abs(z + 2f)) : 0f);
                grass *= 1f - road * (1f - Smooth(85f, 95f, Mathf.Abs(z)));
                float mud = 1f - Smooth(1.9f, 2.5f, Vector2.Distance(new Vector2(x, z), Mound));
                float mix = Mathf.PerlinNoise(x * .09f + 7f, z * .09f + 7f);
                float deep = Smooth(Water - .3f, Water - 1.5f, height);
                Add(map, i, j, roles.Mud, mud);
                Add(map, i, j, roles.Grass, (1f - mud) * grass * (1f - mix * .6f));
                Add(map, i, j, roles.GrassAlt, (1f - mud) * grass * mix * .6f);
                Add(map, i, j, roles.Beach, (1f - mud) * (1f - grass) * (1f - deep));
                Add(map, i, j, roles.Shallow, (1f - mud) * (1f - grass) * deep);
            }

            return map;
        }

        private static void Add(float[,,] map, int i, int j, int layer, float weight)
        {
            if (layer >= 0 && layer < map.GetLength(2)) map[i, j, layer] += weight;
        }

        // ---------------- 배치표 ----------------

        // 모델,구분,X,Y,Z,Y축 회전,높이[,비고]. 비고만 따옴표로 싸여 쉼표가 들어갈 수 있어 앞 7칸까지만 나눈다.
        private static IEnumerable<Row> Read(string path)
        {
            foreach (var line in File.ReadAllLines(path, Encoding.UTF8).Skip(1))
            {
                var cells = line.Split(new[] { ',' }, 8);
                if (cells.Length < 7) continue;
                yield return new Row
                {
                    Model = cells[0].Trim(),
                    Position = new Vector3(Number(cells[2]), Number(cells[3]), Number(cells[4])),
                    OnGround = !float.TryParse(cells[3], NumberStyles.Float, CultureInfo.InvariantCulture, out _),
                    Yaw = Number(cells[5]),
                    Height = Number(cells[6]),
                    Note = cells.Length > 7 ? cells[7] : "",
                };
            }
        }

        private static float Number(string text) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0f;

        private static GameObject Model(string name)
        {
            foreach (var dir in GameModelDirs)
            {
                var found = AssetDatabase.LoadAssetAtPath<GameObject>(dir + name + ".prefab") ?? AssetDatabase.LoadAssetAtPath<GameObject>(dir + name + ".fbx");
                if (found != null) return found;
            }

            return null;
        }

        private static GameObject Place(Row row, Transform parent, SortedSet<string> missing)
        {
            var prefab = Model(row.Model);
            if (prefab == null)
            {
                missing.Add(row.Model);
                return null;
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            // 모델이 가진 기본 회전(FBX 축)은 지키고 Y축으로만 돌린다.
            go.transform.localPosition = row.Position;
            go.transform.localRotation = Quaternion.Euler(0f, row.Yaw, 0f) * prefab.transform.localRotation;
            return go;
        }

        private static void PlaceProps(Transform dock, SortedSet<string> missing)
        {
            var props = new GameObject("Props").transform;
            props.SetParent(dock, false);
            foreach (var row in Read(PropsPath))
            {
                // 흙 비탈은 모델이 아니라 땅으로 만들었다.
                if (row.Model.StartsWith("(", System.StringComparison.Ordinal)) continue;
                var at = row;
                // 기념품점 방이 들어서는 자리의 화분 두 개를 옆으로 옮긴다: 서쪽 벽 옆, 동쪽 벽 뒤편.
                if (row.Model == "CE_Dock_Pot" && row.Position.z < -8f) at.Position = row.Position.x < 3f ? new Vector3(-2.9f, 0f, -8.5f) : new Vector3(5.75f, 0f, -11.6f);
                // 서쪽 마당의 통나무도 넓힌 가게 자리라 더 서쪽으로 옮긴다.
                if (row.Model == "log_panel" && row.Position.x > -3f && row.Position.x < 1f && row.Position.z < -8f) at.Position = new Vector3(-4.2f, 0f, -10.5f);
                var go = Place(at, props, missing);
                if (go == null) continue;
                if (row.Model == "CE_Dock_Crate_Float") go.AddComponent<DockFloater>();
                if (row.Model == "CE_Dock_Pier") AddDivingLadder(go.transform);
                if (row.Model.StartsWith("CE_Dock_", System.StringComparison.Ordinal)) continue;

                var item = AssetDatabase.GetAssetPath(Model(row.Model)).Contains("/HeldItems/");
                if (row.Model == "IslandCliff1")
                {
                    // 배율은 높이에 맞춘 크기에 다시 곱하는 값이고, 가로는 X, 세로는 Z(위에서 본 배치도 기준)다.
                    // 원본이 35x15x24m라 배율만 그대로 넣으면 바위가 선착장을 덮는다.
                    FitHeight(go, row.Height, false);
                    float wide = After(row.Note, "가로 배율"), deep = After(row.Note, "세로 배율");
                    if (wide > 0f && deep > 0f) go.transform.localScale = Vector3.Scale(go.transform.localScale, new Vector3(wide, 1f, deep));
                }
                else if (row.Height > 0f) FitHeight(go, row.Height, item || row.Model == "log_panel" || row.Model == "workbench");

                if (row.Note.Contains("사다리 재료"))
                {
                    var material = new SerializedObject(go.AddComponent<DockMaterial>());
                    material.FindProperty("_rope").boolValue = row.Model == "rope";
                    material.ApplyModifiedPropertiesWithoutUndo();
                }

                // 손에 드는 아이템은 작아서 부딪히지 않는다.
                if (item) DisableColliders(go);
                else MakeSolid(go, row.Model == "CastEmber_Captain");
            }
        }

        // 다이빙대 사다리. 부두 모델에 그려진 것은 발판 옆면(+X)을 보고 튀어나와 있어서 지우고,
        // 섬에서 쓰는 사다리를 부두 바닥(Y 1)에서 발판 앞 가장자리(Y 3, Z 1.775) 가운데로 살짝 기대 세운다.
        private static void AddDivingLadder(Transform pier)
        {
            RemoveDrawnLadder(pier);
            const float rise = 2f, lean = 10f;
            float run = Mathf.Tan(lean * Mathf.Deg2Rad) * rise;
            var ladder = new GameObject("DivingLadder").transform;
            ladder.SetParent(pier, false);
            ladder.localPosition = new Vector3(20.5f, 1f, 1.73f - run);
            // 앞(+Z)이 매달리는 사람 쪽, 곧 부두 쪽이다.
            ladder.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var landing = new GameObject("Landing").transform;
            landing.SetParent(pier, false);
            landing.localPosition = new Vector3(20.5f, 3f, 2.3f);
            var so = new SerializedObject(ladder.gameObject.AddComponent<DockLadder>());
            so.FindProperty("_length").floatValue = rise / Mathf.Cos(lean * Mathf.Deg2Rad);
            so.FindProperty("_lean").floatValue = lean;
            so.FindProperty("_landing").objectReferenceValue = landing;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 부두 메시를 복사해 그려진 사다리(기둥 2, 가로대 6)의 삼각형만 뺀다. 받은 모델 파일은 그대로 둔다.
        private static void RemoveDrawnLadder(Transform pier)
        {
            // 발판 널(X 21.5까지)과 다이빙대 기둥(X 21.52까지, Y -3부터)은 상자에 다 들어오지 않아 남는다.
            var drawn = new Bounds();
            drawn.SetMinMax(new Vector3(21.503f, .79f, 1.12f), new Vector3(21.6f, 3.31f, 1.78f));
            foreach (var filter in pier.GetComponentsInChildren<MeshFilter>())
            {
                var source = filter.sharedMesh;
                // 모델은 읽기가 꺼져 있어서 에디터용 함수로 읽는다.
                using var all = MeshUtility.AcquireReadOnlyMeshData(source);
                var points = Attribute<Vector3>(all[0], (data, to) => data.GetVertices(to));
                var inside = points.Select(p => drawn.Contains(pier.InverseTransformPoint(filter.transform.TransformPoint(p)))).ToArray();

                // 읽기가 꺼진 메시는 복제해도 고칠 수 없을 수 있어 새 메시에 옮겨 담는다.
                var mesh = new Mesh { name = "DockPier", indexFormat = source.indexFormat };
                mesh.SetVertices(points);
                if (source.HasVertexAttribute(VertexAttribute.Normal)) mesh.SetNormals(Attribute<Vector3>(all[0], (data, to) => data.GetNormals(to)));
                if (source.HasVertexAttribute(VertexAttribute.Tangent)) mesh.SetTangents(Attribute<Vector4>(all[0], (data, to) => data.GetTangents(to)));
                if (source.HasVertexAttribute(VertexAttribute.Color)) mesh.SetColors(Attribute<Color>(all[0], (data, to) => data.GetColors(to)));
                if (source.HasVertexAttribute(VertexAttribute.TexCoord0)) mesh.SetUVs(0, Attribute<Vector2>(all[0], (data, to) => data.GetUVs(0, to)));
                if (source.HasVertexAttribute(VertexAttribute.TexCoord1)) mesh.SetUVs(1, Attribute<Vector2>(all[0], (data, to) => data.GetUVs(1, to)));
                mesh.subMeshCount = source.subMeshCount;
                int removed = 0;
                for (int part = 0; part < source.subMeshCount; part++)
                {
                    var indices = new Unity.Collections.NativeArray<int>(all[0].GetSubMesh(part).indexCount, Unity.Collections.Allocator.Temp);
                    all[0].GetIndices(indices, part);
                    var kept = new List<int>(indices.Length);
                    for (int k = 0; k + 2 < indices.Length; k += 3)
                    {
                        if (inside[indices[k]] && inside[indices[k + 1]] && inside[indices[k + 2]]) removed++;
                        else for (int c = 0; c < 3; c++) kept.Add(indices[k + c]);
                    }

                    indices.Dispose();
                    mesh.SetTriangles(kept, part);
                }

                if (removed == 0)
                {
                    Object.DestroyImmediate(mesh);
                    continue;
                }

                mesh.RecalculateBounds();
                Directory.CreateDirectory(Path.GetDirectoryName(PierMeshPath));
                AssetDatabase.DeleteAsset(PierMeshPath);
                AssetDatabase.CreateAsset(mesh, PierMeshPath);
                filter.sharedMesh = mesh;
                return;
            }

            Debug.LogWarning("[DockSceneBuilder] 부두 모델에서 다이빙대 사다리를 찾지 못했습니다. 모델이 바뀌었으면 AddDivingLadder의 자리도 확인하세요.");
        }

        private static T[] Attribute<T>(Mesh.MeshData data, System.Action<Mesh.MeshData, Unity.Collections.NativeArray<T>> read) where T : struct
        {
            using var values = new Unity.Collections.NativeArray<T>(data.vertexCount, Unity.Collections.Allocator.TempJob);
            read(data, values);
            return values.ToArray();
        }

        private static float After(string note, string label)
        {
            int at = note.IndexOf(label, System.StringComparison.Ordinal);
            if (at < 0) return 0f;
            var digits = new string(note.Substring(at + label.Length).Trim().TakeWhile(c => char.IsDigit(c) || c == '.').ToArray());
            return Number(digits.TrimEnd('.'));
        }

        // 배치표의 높이가 되게 크기를 맞춘다. onFloor면 모델 바닥을 배치표의 Y에 맞춘다(손에 드는 모델은 기준점이 바닥이 아니다).
        private static void FitHeight(GameObject go, float height, bool onFloor)
        {
            if (!TryBounds(go, out var bounds) || bounds.size.y < 1e-4f) return;
            go.transform.localScale *= height / bounds.size.y;
            if (!onFloor || !TryBounds(go, out bounds)) return;
            go.transform.position += Vector3.up * (go.transform.position.y - bounds.min.y);
        }

        private static bool TryBounds(GameObject go, out Bounds bounds)
        {
            bounds = default;
            var renderers = go.GetComponentsInChildren<Renderer>();
            var lods = go.GetComponentInChildren<LODGroup>();
            // 먼 거리용 그림판은 크기가 달라 가장 가까운 모델로만 잰다.
            if (lods != null && lods.lodCount > 0) renderers = lods.GetLODs()[0].renderers.Where(r => r != null).ToArray();
            if (renderers.Length == 0) return false;
            bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            return true;
        }

        private static void MakeSolid(GameObject go, bool person)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = WorldLayers.Obstacle;
            if (go.GetComponentInChildren<Collider>() != null) return;
            if (person)
            {
                // 모델 배율과 상관없이 사람 크기(반지름 0.35m, 키 1.8m)로 만든다.
                float scale = Mathf.Max(1e-4f, go.transform.lossyScale.y);
                var capsule = go.AddComponent<CapsuleCollider>();
                capsule.radius = .35f / scale;
                capsule.height = 1.8f / scale;
                capsule.center = Vector3.up * (.9f / scale);
                return;
            }

            foreach (var filter in go.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh != null) filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            }
        }

        private static void DisableColliders(GameObject go)
        {
            foreach (var collider in go.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        }

        // 울타리 밖 마을은 들어갈 수 없는 풍경이다. 건물은 프리팹 하나에 다 들어 있고, 나무와 풀만 배치표를 읽어 심는다.
        private static void PlaceTown(Transform dock, List<Vector3> bumps, SortedSet<string> missing)
        {
            var town = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "CE_Dock_Town.prefab");
            if (town == null) missing.Add("CE_Dock_Town");
            else
            {
                var placed = (GameObject)PrefabUtility.InstantiatePrefab(town, dock);
                // 프리팹에 기획 시험 장면의 땅 높이(0.8m)가 저장돼 있다. dock이 이미 그 높이라 그대로 두면 마을 전체가 0.8m 뜬다.
                placed.transform.localPosition = Vector3.zero;
                // 흙 비탈 옆 울타리는 기획 시험 장면의 더 넓은 비탈에 맞춰 떠 있다. 울타리 줄의 땅은 평평하니 모두 땅에 박고, 비탈과는 겹치게 둔다.
                foreach (Transform child in placed.transform)
                {
                    if (!child.name.StartsWith("CE_Town_Fence", System.StringComparison.Ordinal)) continue;
                    var p = child.localPosition;
                    child.localPosition = new Vector3(p.x, -FenceSink, p.z);
                }
            }

            var plants = new GameObject("TownPlants").transform;
            plants.SetParent(dock, false);
            foreach (var row in Read(TownPath))
            {
                if (row.Model.StartsWith("CE_", System.StringComparison.Ordinal)) continue;
                var at = row;
                if (row.OnGround) at.Position.y = Ground(row.Position.x, row.Position.z, bumps);
                // 우리가 만든 물가가 기획 시험 장면과 조금 달라, 물에 잠기는 것은 심지 않는다.
                if (at.Position.y < Water + .3f) continue;
                var go = Place(at, plants, missing);
                if (go == null) continue;
                if (row.Height > 0f) FitHeight(go, row.Height, false);
                DisableColliders(go);
            }
        }

        // ---------------- 플레이 구역·플레이어 ----------------

        private static void BuildWalls(Transform dock)
        {
            var walls = new GameObject("InvisibleWalls").transform;
            walls.SetParent(dock, false);
            const float thick = 1f;
            float midX = (West + East) * .5f, midZ = (South + North) * .5f, wide = East - West + thick * 2f, deep = North - South + thick * 2f;
            Wall(walls, "West", new Vector3(West - thick * .5f, 0f, midZ), new Vector3(thick, 0f, deep));
            Wall(walls, "East", new Vector3(East + thick * .5f, 0f, midZ), new Vector3(thick, 0f, deep));
            Wall(walls, "South", new Vector3(midX, 0f, South - thick * .5f), new Vector3(wide, 0f, thick));
            Wall(walls, "North", new Vector3(midX, 0f, North + thick * .5f), new Vector3(wide, 0f, thick));
        }

        private static void Wall(Transform parent, string name, Vector3 center, Vector3 size)
        {
            var go = new GameObject(name);
            // 카메라가 벽에 걸려 당겨지지 않게 카메라 검사에서 빠지는 레이어에 둔다. 몸은 막힌다.
            go.layer = LayerMask.NameToLayer("Ignore Raycast");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(center.x, 7f, center.z);
            go.AddComponent<BoxCollider>().size = new Vector3(size.x, 26f, size.z);
        }

        private static void BuildPlayer(Transform dock, Terrain terrain, float sea)
        {
            // 입장 위치 6곳: 건물 안 광장에 3명씩 두 줄(배치도 1번). 부두 문(동쪽)을 보고 선다.
            var spawnRoot = new GameObject("Spawns").transform;
            spawnRoot.SetParent(dock, false);
            var spawns = new Transform[RoomLimits.MaxPlayers];
            for (var i = 0; i < spawns.Length; i++)
            {
                var spawn = new GameObject($"Spawn{i + 1}").transform;
                spawn.SetParent(spawnRoot, false);
                spawn.localPosition = new Vector3(-1.5f + 2f * (i % 3), .45f, 2.1f + 2.2f * (i / 3));
                spawn.localRotation = Quaternion.Euler(0f, 90f, 0f);
                spawns[i] = spawn;
            }

            var site = dock.gameObject.AddComponent<DockSite>();
            var so = new SerializedObject(site);
            so.FindProperty("_terrain").objectReferenceValue = terrain;
            so.FindProperty("_seaLevel").floatValue = sea;
            var list = so.FindProperty("_spawns");
            list.arraySize = spawns.Length;
            for (var i = 0; i < spawns.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = spawns[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            var cameraGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = cameraGo.AddComponent<Camera>();
            cameraGo.AddComponent<AudioListener>();
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 1500f;
            camera.transform.position = spawns[0].position + new Vector3(-4f, 2.5f, 0f);
            EnablePostProcessing(camera);

            var player = new GameObject("DockPlayer");
            player.transform.SetPositionAndRotation(spawns[0].position, spawns[0].rotation);
            // CharacterController는 DockWalker가 요구해서 같이 붙는다.
            var walker = new SerializedObject(player.AddComponent<DockWalker>());
            walker.FindProperty("_site").objectReferenceValue = site;
            walker.FindProperty("_view").objectReferenceValue = camera;
            walker.FindProperty("_bench").objectReferenceValue = dock.Find("Props/CE_Dock_Bench");
            walker.ApplyModifiedPropertiesWithoutUndo();

            // 대기실로 쓸 때: 옷걸이(배치표 자리)와 출발 안내판(건물 북쪽 벽 안쪽, Departure_Board).
            var crew = new SerializedObject(dock.gameObject.AddComponent<DockCrew>());
            crew.FindProperty("_walker").objectReferenceValue = player.GetComponent<DockWalker>();
            crew.FindProperty("_wardrobe").objectReferenceValue = Spot(dock, "WardrobeSpot", new Vector3(-4.7f, 1.6f, 2.9f));
            crew.FindProperty("_board").objectReferenceValue = Spot(dock, "BoardSpot", new Vector3(0f, 1.9f, 7.1f));
            crew.ApplyModifiedPropertiesWithoutUndo();

            var practice = new SerializedObject(dock.gameObject.AddComponent<DockPractice>());
            practice.FindProperty("_walker").objectReferenceValue = player.GetComponent<DockWalker>();
            practice.FindProperty("_workbench").objectReferenceValue = dock.Find("Props/workbench");
            practice.ApplyModifiedPropertiesWithoutUndo();

            var departure = new SerializedObject(dock.gameObject.AddComponent<DockDeparture>());
            departure.FindProperty("_walker").objectReferenceValue = player.GetComponent<DockWalker>();
            departure.FindProperty("_view").objectReferenceValue = camera;
            departure.FindProperty("_plane").objectReferenceValue = dock.Find("Props/CE_CoastalFloatplane_Repaired");
            departure.FindProperty("_captain").objectReferenceValue = dock.Find("Props/CastEmber_Captain");
            departure.ApplyModifiedPropertiesWithoutUndo();
        }

        // 서쪽 문 위의 섬 그림 액자(폭 2.6m, 높이 3.5~5.2m, Z -2.3~0.3, 앞면 X -5.317) 자리에 거는 섬 지도 액자.
        // 원래 그림은 건물 모델에 붙어 있어 떼지 못하므로, 조금 더 크게 만들어 완전히 덮는다.
        // 벽에 붙은 월드 캔버스라 누를 수 없다.
        private static void BuildMapFrame(Transform dock)
        {
            const float height = 1.64f, border = .06f;
            // 예전 대기실 화면의 미니맵 칸과 같은 크기 단위를 쓴다(글자·자물쇠 크기가 그대로 맞는다).
            var paper = new Vector2(796f, 514f);
            float scale = height / paper.y;

            var root = new GameObject("MapFrame").transform;
            root.SetParent(dock, false);
            root.localPosition = new Vector3(-5.325f, 4.35f, -1f);
            // 캔버스는 앞(+Z)이 보는 사람 반대쪽이다. 방 안에서 서쪽 벽을 보는 방향으로 돌린다.
            root.localRotation = Quaternion.Euler(0f, -90f, 0f);

            var wood = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wood.name = "Wood";
            Object.DestroyImmediate(wood.GetComponent<Collider>());
            wood.transform.SetParent(root, false);
            wood.transform.localScale = new Vector3(paper.x * scale + border * 2f, height + border * 2f, .05f);
            wood.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(FeatureDir + "Art/Materials/Dock_Timber_post.mat");

            var canvasGo = new GameObject("Map", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(root, false);
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            canvasGo.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;
            var canvas = (RectTransform)canvasGo.transform;
            canvas.sizeDelta = paper;
            canvas.localScale = Vector3.one * scale;
            canvas.localPosition = new Vector3(0f, 0f, -.03f);

            // 캔버스는 조명을 받지 않아 실내에서 혼자 하얗게 뜨므로 조금 어둡게 칠한다.
            var tint = new Color(.86f, .84f, .8f);
            var blank = MapImage(canvas, "Paper", paper, Vector2.zero, tint);
            blank.texture = Picture("BlankMap");
            // 그림(736×822)은 세로로 길어서, 찢어진 가장자리를 뺀 가운데를 가로로 잘라 쓴다.
            blank.uvRect = new Rect(.04f, .234f, .92f, .532f);
            var revealed = MapImage(canvas, "Revealed", new Vector2(490f, 490f), Vector2.zero, tint);
            revealed.enabled = false;

            var fresh = new GameObject("Lock", typeof(RectTransform));
            fresh.transform.SetParent(canvas, false);
            MapImage(fresh.transform, "Icon", new Vector2(130f, 160f), new Vector2(0f, 30f), Color.white).texture = Picture("LockIcon");
            MapText(fresh.transform, "아직 가 보지 않은 섬", 28, new Vector2(0f, -90f));
            fresh.SetActive(false);
            var status = MapText(canvas, "지도를 불러오는 중…", 26, Vector2.zero);
            status.enabled = false;

            var so = new SerializedObject(root.gameObject.AddComponent<DockMapFrame>());
            so.FindProperty("_revealed").objectReferenceValue = revealed;
            so.FindProperty("_lock").objectReferenceValue = fresh;
            so.FindProperty("_status").objectReferenceValue = status;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 기념품점: 작업대 옆 남쪽 문(X 1.5~3.9) 뒤로 이어 붙인 방(12-29 사용자). 서쪽으로 X -2.2까지 넓어 건물 창의 반이 가게 안에 있다. 원점은 문 가운데 바깥벽 면이고 방 안쪽이 -Z다.
        // 모델은 Tools/Blender/dock_shop.py가 만든다. 마당은 서쪽 문으로 나간다.
        private static void BuildShop(Transform dock, SortedSet<string> missing)
        {
            var root = new GameObject("SouvenirShop").transform;
            root.SetParent(dock, false);
            root.localPosition = new Vector3(2.7f, 0f, -7.58f);
            var house = ShopPart("CE_Dock_Shop", root, missing);
            var shutter = ShopPart("CE_Dock_Shop_Shutter", root, missing);
            if (house == null || shutter == null) return;

            var closed = ShopSign(shutter.transform, "Closed", new Vector2(620f, 180f), new Vector3(0f, 1.925f, .19f), .003f);
            ShopText(closed, "처음 가는 섬일 때만 열어요", 46);

            foreach (var place in new[] { new Vector3(1f, 2.6f, -3f), new Vector3(-1.6f, 2.6f, -4.6f), new Vector3(-3.2f, 2.6f, -1.8f) })
            {
                var lamp = new GameObject("Lamp").AddComponent<Light>();
                lamp.transform.SetParent(root, false);
                lamp.transform.localPosition = place;
                lamp.type = LightType.Point;
                lamp.color = new Color(1f, .88f, .7f);
                lamp.range = 7f;
                lamp.intensity = 1.8f;
            }

            var so = new SerializedObject(root.gameObject.AddComponent<DockShop>());
            so.FindProperty("_walker").objectReferenceValue = Object.FindFirstObjectByType<DockWalker>();
            so.FindProperty("_shutter").objectReferenceValue = shutter;
            var spots = so.FindProperty("_spots");
            var tags = so.FindProperty("_tags");
            spots.arraySize = tags.arraySize = SouvenirShop.Slots;
            for (int i = 0; i < SouvenirShop.Slots; i++)
            {
                var (at, facing) = ShopSlot(i);
                // 모자는 5번 칸의 모자 걸이(받침에서 0.2m) 위에 씌운다.
                bool hat = i < SouvenirShop.Wares.Count && SouvenirShop.Wares[i].Item == ResourceType.HatSouvenir;
                var spot = new GameObject("Ware" + (i + 1)).transform;
                spot.SetParent(root, false);
                spot.localPosition = at + Vector3.up * (hat ? .2f : 0f);
                spot.localRotation = Quaternion.Euler(0f, facing, 0f);
                spots.GetArrayElementAtIndex(i).objectReferenceValue = spot;
                var tag = ShopSign(root, "Tag" + (i + 1), new Vector2(290f, 110f), Vector3.zero, .0021f);
                tag.localPosition = at + Vector3.down * .27f + spot.localRotation * Vector3.forward * .335f;
                tag.localRotation = spot.localRotation * tag.localRotation;
                var paper = MapImage(tag, "Paper", tag.sizeDelta, Vector2.zero, new Color(.94f, .9f, .8f));
                paper.transform.SetAsFirstSibling();
                tags.GetArrayElementAtIndex(i).objectReferenceValue = ShopText(tag, "", 38);
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 진열대 i번째 칸(0부터)의 받침 윗면(가게 기준)과 손님 쪽 방향(°). dock_shop.py의 받침 자리와 같다.
        // 1~3번은 들어오면 마주 보는 가운데 진열대 앞쪽, 4~9번은 안쪽 벽, 10~12번은 가운데 진열대 뒤쪽,
        // 13~16번은 왼쪽(동쪽) 벽, 17~20번은 오른쪽 벽. 벽 쪽은 안에서 문 쪽으로 센다.
        private static (Vector3 at, float facing) ShopSlot(int i)
        {
            const float high = 1.32f, low = 1.05f;
            if (i < 3) return (new Vector3(-.75f + (1 - i) * .78f, low, -2.95f), 0f);
            if (i < 9) return (new Vector3(1.3f - (i - 3), high, -5.71f), 0f);
            if (i < 12) return (new Vector3(-.75f + (1 - (i - 9)) * .78f, low, -3.85f), 180f);
            float z = -5.04f + (i - 12) % 4 * .66f;
            return i < 16 ? (new Vector3(2.11f, high, z), -90f) : (new Vector3(-4.51f, high, z), 90f);
        }

        // 모델에는 재질 이름만 있다. 선착장의 같은 이름 재질로 바꿔 끼운다.
        private static GameObject ShopPart(string name, Transform parent, SortedSet<string> missing)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FeatureDir + "Art/Models/" + name + ".fbx");
            if (model == null)
            {
                missing.Add(name);
                return null;
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
            foreach (var renderer in go.GetComponentsInChildren<Renderer>())
            {
                renderer.sharedMaterials = renderer.sharedMaterials.Select(m =>
                {
                    var ours = m != null ? AssetDatabase.LoadAssetAtPath<Material>(FeatureDir + "Art/Materials/" + m.name + ".mat") : null;
                    if (ours == null) missing.Add(name + " 재질 " + (m != null ? m.name : "(없음)"));
                    return ours != null ? ours : m;
                }).ToArray();
            }

            MakeSolid(go, false);
            return go;
        }

        // 앞(+Z)에서 읽는 글자판. 캔버스는 앞이 보는 사람 반대쪽이라 돌려 둔다.
        private static RectTransform ShopSign(Transform parent, string name, Vector2 size, Vector3 at, float scale)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(parent, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = size;
            rect.localScale = Vector3.one * scale;
            rect.localPosition = at;
            rect.localRotation = Quaternion.Euler(0f, 180f, 0f);
            return rect;
        }

        private static Text ShopText(RectTransform sign, string words, int size)
        {
            var text = MapText(sign, words, size, Vector2.zero);
            text.rectTransform.sizeDelta = sign.sizeDelta;
            return text;
        }

        // 예전 대기실 화면의 지도와 같은 그림을 쓴다.
        private static Texture2D Picture(string name)
        {
            string path = $"Assets/_Project/Features/Outgame/UI/Art/{name}.png";
            var picture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (picture == null) Debug.LogWarning("[DockSceneBuilder] 지도 액자 그림을 찾지 못했습니다: " + path);
            return picture;
        }

        private static RawImage MapImage(Transform parent, string name, Vector2 size, Vector2 at, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform)).AddComponent<RawImage>();
            image.transform.SetParent(parent, false);
            image.rectTransform.sizeDelta = size;
            image.rectTransform.anchoredPosition = at;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static Text MapText(Transform parent, string words, int size, Vector2 at)
        {
            var text = new GameObject("Text", typeof(RectTransform)).AddComponent<Text>();
            text.transform.SetParent(parent, false);
            text.rectTransform.sizeDelta = new Vector2(400f, 44f);
            text.rectTransform.anchoredPosition = at;
            text.font = AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/Shared/Resources/Shared/Fonts/Pretendard-Regular.otf");
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color(.29f, .2f, .11f);
            text.text = words;
            text.raycastTarget = false;
            return text;
        }

        private static Transform Spot(Transform dock, string name, Vector3 at)
        {
            var spot = new GameObject(name).transform;
            spot.SetParent(dock, false);
            spot.localPosition = at;
            return spot;
        }

        // 환경 프리팹의 Global Volume(블룸·톤매핑)이 보이게 카메라 포스트프로세싱을 켠다.
        private static void EnablePostProcessing(Camera camera)
        {
            var type = System.Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
            if (type == null) return;
            var data = new SerializedObject(camera.GetComponent(type) ?? camera.gameObject.AddComponent(type));
            var post = data.FindProperty("m_RenderPostProcessing");
            if (post != null) post.boolValue = true;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        // 빌드에서 불러오려면 씬 목록에 있어야 한다. 있던 순서는 그대로 두고 맨 뒤에 붙인다.
        private static void AddToBuildSettings()
        {
            var scenes = EditorBuildSettings.scenes;
            if (scenes.Any(s => s.path == ScenePath)) return;
            EditorBuildSettings.scenes = scenes.Append(new EditorBuildSettingsScene(ScenePath, true)).ToArray();
        }
    }
}
