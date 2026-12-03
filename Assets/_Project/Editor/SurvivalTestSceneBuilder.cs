using System;
using System.IO;
using ProjectCE.Core;
using ProjectCE.Features.Construction;
using ProjectCE.Features.DayNight;
using ProjectCE.Features.Hunting;
using ProjectCE.Features.Inventory;
using ProjectCE.Features.WorldGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectCE.Editor
{
    /// <summary>
    /// 랜덤 시드 섬 + 건축 + 사냥을 한 번에 확인하는 통합 테스트 씬(Scenes/Test/SurvivalTest)을 만듭니다.
    /// 플레이어는 사냥 생존자이고, 건설·나무 베기·재료 줍기는 HuntingWorker로 연결합니다.
    /// 섬 소품 중 나무·바위·나뭇가지·덤불·캠프는 재료를 얻을 수 있는 프리팹 변형(Inventory/Prefabs/WorldProps)으로 바꿔 끼웁니다.
    /// 씬과 변형 프리팹은 텍스트로 만들지 않고 이 스크립트로 만듭니다(팀 규칙 3번).
    /// </summary>
    public static class SurvivalTestSceneBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/Test/SurvivalTest.unity";
        private const string VariantDir = "Assets/_Project/Features/Inventory/Prefabs/WorldProps";
        private const string CatalogPath = "Assets/_Project/Data/Survival/WorldPropCatalog_Survival.asset";
        private const string EnvDir = "Assets/_Project/Shared/Art/Environment/Island";
        private const string EnvMatDir = EnvDir + "/Materials";

        [MenuItem("ProjectCE/Test/Build Survival Test Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            EnsureSettings();
            WorldPropCatalogBuilder.Prepare();
            PrepareCatalog();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // 조명은 WorldGenTest 씬과 같은 톤. 환경광은 사냥(IslandField)이 Play할 때 자기 값으로 바꿉니다.
            var sun = Object.FindFirstObjectByType<Light>();
            sun.name = "Sun";
            sun.transform.rotation = Quaternion.Euler(38f, -35f, 0f);
            sun.color = new Color(1f, 0.87f, 0.72f);
            sun.intensity = 1.4f;
            sun.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.5f, 0.6f, 0.78f);
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.45f, 0.5f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.2f, 0.17f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.004f;
            RenderSettings.fogColor = new Color(0.62f, 0.74f, 0.86f);

            // 생존자: 사냥 루트 밖에 둡니다. IslandField가 자기 자식 Renderer에 페인트 재질을 씌우기 때문입니다.
            // 모델은 Play할 때 IslandField가 비어 있는 이 자리에 채웁니다.
            var survivor = new GameObject("Survivor");

            var island = new GameObject("Island");
            var builder = island.AddComponent<IslandTerrainBuilder>();

            var hunting = new GameObject("Hunting");
            var field = hunting.AddComponent<IslandField>();
            var fso = new SerializedObject(field);
            fso.FindProperty("_landscape").objectReferenceValue = null;
            fso.FindProperty("_player").objectReferenceValue = survivor.transform;
            fso.FindProperty("_rabbits").arraySize = 0;
            fso.FindProperty("_groundLayers").intValue = 1 << WorldLayers.Ground;
            fso.FindProperty("_obstacleLayers").intValue = 1 << WorldLayers.Obstacle;
            fso.FindProperty("_habitatBehaviour").objectReferenceValue = builder;
            fso.FindProperty("_butcherFromBelt").boolValue = false;
            fso.ApplyModifiedPropertiesWithoutUndo();

            var worker = survivor.AddComponent<HuntingWorker>();
            var wso = new SerializedObject(worker);
            wso.FindProperty("_field").objectReferenceValue = field;
            wso.ApplyModifiedPropertiesWithoutUndo();

            var inventory = survivor.AddComponent<PlayerInventory>();
            var gatherer = survivor.AddComponent<ResourceGatherer>();
            var gso = new SerializedObject(gatherer);
            gso.FindProperty("_inventoryBehaviour").objectReferenceValue = inventory;
            gso.FindProperty("_workerBehaviour").objectReferenceValue = worker;
            gso.ApplyModifiedPropertiesWithoutUndo();
            var hud = survivor.AddComponent<InventoryHud>();
            var hso = new SerializedObject(hud);
            hso.FindProperty("_inventory").objectReferenceValue = inventory;
            hso.FindProperty("_gatherer").objectReferenceValue = gatherer;
            hso.ApplyModifiedPropertiesWithoutUndo();
            // 제작: 맨손 제작은 가방 창(Tab)에서, 작업대 제작은 작업대 가까이에서.
            survivor.AddComponent<Crafter>();
            // 퀵슬롯 1~5: 도구·활을 손에 든다.
            survivor.AddComponent<Quickbar>();
            // 작업대·모닥불 놓을 자리 고르기(미리보기).
            survivor.AddComponent<FacilityPlacement>();
            // Tab / I: 가방 칸, 식량·사냥감, 제작을 한 화면에 보여 주는 가방 창.
            survivor.AddComponent<InventoryWindow>();

            // 낮 10분 + 밤 7분 하루 시계와 조명.
            new GameObject("DayNight").AddComponent<DayNightCycle>();

            // 건축 시스템은 기존 설정을 그대로 쓰고, 작업자만 사냥 생존자로 바꿉니다.
            ConstructionSetup.SetupScene(island, survivor);
            var controller = Object.FindFirstObjectByType<ConstructionController>();
            var cso = new SerializedObject(controller);
            cso.FindProperty("_workerBehaviour").objectReferenceValue = worker;
            cso.ApplyModifiedPropertiesWithoutUndo();

            // 섬 설정은 에셋 작업(설계도 저장 등)이 모두 끝난 뒤 경로로 다시 읽어 연결합니다.
            // 앞에서 읽어 둔 참조를 쓰면 그사이 에셋이 다시 임포트되어 비어 버리는 경우가 있었습니다.
            var bso = new SerializedObject(builder);
            bso.FindProperty("_settings").objectReferenceValue = AssetDatabase.LoadAssetAtPath<IslandGenSettings>(WorldGenTestSceneBuilder.SettingsPath);
            bso.FindProperty("_randomSeedOnPlay").boolValue = true;
            bso.FindProperty("_propCatalog").objectReferenceValue = AssetDatabase.LoadAssetAtPath<WorldPropCatalog>(CatalogPath);
            bso.FindProperty("_sandMaterial").objectReferenceValue = LoadMaterial("M_Sand");
            bso.FindProperty("_grassMaterial").objectReferenceValue = LoadMaterial("M_Grass");
            bso.FindProperty("_rockMaterial").objectReferenceValue = LoadMaterial("M_Rock");
            bso.FindProperty("_waterMaterial").objectReferenceValue = LoadMaterial("M_Water");
            bso.FindProperty("_spawnTarget").objectReferenceValue = survivor.transform;
            bso.ApplyModifiedPropertiesWithoutUndo();
            if (bso.FindProperty("_settings").objectReferenceValue == null)
                Debug.LogError("[SurvivalTestSceneBuilder] 섬 설정을 읽지 못했습니다: " + WorldGenTestSceneBuilder.SettingsPath, builder);
            if (bso.FindProperty("_propCatalog").objectReferenceValue == null)
                Debug.LogError("[SurvivalTestSceneBuilder] 소품 카탈로그를 읽지 못했습니다: " + CatalogPath, builder);

            // 카메라는 사냥의 FollowCamera가 Play할 때 움직입니다. 섬이 넓어서 멀리까지 그립니다.
            var cam = Camera.main;
            cam.farClipPlane = 800f;

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = hunting;
            Debug.Log("[SurvivalTestSceneBuilder] 완료: " + ScenePath + " (Play할 때마다 시드가 바뀝니다. Island의 Random Seed On Play를 끄면 고정)");
        }

        private static void EnsureSettings()
        {
            if (AssetDatabase.LoadAssetAtPath<IslandGenSettings>(WorldGenTestSceneBuilder.SettingsPath) != null) return;
            Directory.CreateDirectory(Path.GetDirectoryName(WorldGenTestSceneBuilder.SettingsPath));
            AssetDatabase.Refresh();
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<IslandGenSettings>(), WorldGenTestSceneBuilder.SettingsPath);
            AssetDatabase.SaveAssets();
        }

        // 기본 카탈로그를 복사하고, 재료를 얻을 수 있는 종류만 변형 프리팹으로 바꿉니다. 이미 만든 변형은 덮어쓰지 않습니다.
        private static WorldPropCatalog PrepareCatalog()
        {
            Directory.CreateDirectory(VariantDir);
            Directory.CreateDirectory(Path.GetDirectoryName(CatalogPath));
            AssetDatabase.Refresh();
            var source = AssetDatabase.LoadAssetAtPath<WorldPropCatalog>(WorldPropCatalogBuilder.CatalogPath);
            var catalog = AssetDatabase.LoadAssetAtPath<WorldPropCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<WorldPropCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            var kinds = (WorldPropKind[])Enum.GetValues(typeof(WorldPropKind));
            var so = new SerializedObject(catalog);
            var entries = so.FindProperty("_entries");
            entries.arraySize = kinds.Length;
            for (int i = 0; i < kinds.Length; i++)
            {
                var basePrefab = source != null ? source.Find(kinds[i]) : null;
                var entry = entries.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("Kind").enumValueIndex = (int)kinds[i];
                entry.FindPropertyRelative("Prefab").objectReferenceValue = basePrefab != null ? Variant(kinds[i], basePrefab) : null;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            return catalog;
        }

        private static GameObject Variant(WorldPropKind kind, GameObject basePrefab)
        {
            switch (kind)
            {
                case WorldPropKind.Oak:
                case WorldPropKind.Pine:
                case WorldPropKind.Rock:
                case WorldPropKind.Branch:
                case WorldPropKind.Bush:
                case WorldPropKind.StartCamp:
                case WorldPropKind.AbandonedCamp:
                    break;
                default:
                    return basePrefab;
            }
            string path = $"{VariantDir}/{kind}_Harvest.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;

            var go = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            try
            {
                switch (kind)
                {
                    case WorldPropKind.Oak:
                    case WorldPropKind.Pine:
                        // 나무: E를 길게 눌러 베면 나무 3, 그루터기만 남았다가 다시 자랍니다.
                        var stump = Model(go.transform, "TreeStump_01.fbx", "Stump", Vector3.zero);
                        stump.SetActive(false);
                        AddNode(go, ResourceType.Wood, 3, 3f, .45f, stump);
                        break;
                    case WorldPropKind.Rock:
                        // 바위 자체는 지형 장애물로 남기고, 옆의 돌무더기에서 돌을 줍습니다.
                        AddNode(Model(go.transform, "StonePile_01.fbx", "StonePile", new Vector3(1.7f, 0f, .3f)), ResourceType.Stone, 2, 0f, .35f, null);
                        break;
                    case WorldPropKind.Branch:
                        AddNode(go, ResourceType.Wood, 1, 0f, .5f, null);
                        break;
                    case WorldPropKind.Bush:
                        // 덤불: E로 풀잎 2(응급 처치 한 번 분량). 다 뜯으면 사라졌다가 45초 뒤 다시 자랍니다.
                        AddNode(go, ResourceType.Herb, 2, 0f, .6f, null, 45f);
                        break;
                    default:
                        // 캠프: 텐트·화덕과 겹치지 않는 앞쪽에 천 꾸러미. 천막(텐트·오두막 지붕) 재료입니다.
                        AddNode(Model(go.transform, "ClothBundle_01.fbx", "ClothBundle", new Vector3(-1.5f, 0f, -2f)), ResourceType.Cloth, 1, 0f, .4f, null);
                        break;
                }
                return PrefabUtility.SaveAsPrefabAsset(go, path);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private static GameObject Model(Transform parent, string file, string name, Vector3 position)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{EnvDir}/{file}");
            if (asset == null) throw new InvalidOperationException("[SurvivalTestSceneBuilder] 모델 없음: " + EnvDir + "/" + file);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.name = name;
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.identity;
            return go;
        }

        // ConstructionSetup.AddNode와 같은 값을 씁니다(그쪽은 private이라 여기서 따로 둡니다).
        private static void AddNode(GameObject go, ResourceType type, int amount, float chopSeconds, float radius, GameObject depleted, float respawnSeconds = 10f)
        {
            var node = go.AddComponent<ResourceNode>();
            var so = new SerializedObject(node);
            so.FindProperty("_type").enumValueIndex = (int)type;
            so.FindProperty("_amount").intValue = amount;
            so.FindProperty("_chopSeconds").floatValue = chopSeconds;
            so.FindProperty("_respawnSeconds").floatValue = respawnSeconds;
            so.FindProperty("_interactRadius").floatValue = radius;
            so.FindProperty("_depletedVisual").objectReferenceValue = depleted;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Material LoadMaterial(string name)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>($"{EnvMatDir}/{name}.mat");
            if (mat == null) Debug.LogError($"[SurvivalTestSceneBuilder] 머티리얼 없음: {EnvMatDir}/{name}.mat");
            return mat;
        }
    }
}
