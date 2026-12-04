using ProjectCE.Core;
using ProjectCE.Editor.WorldGen;
using ProjectCE.Features.Construction;
using ProjectCE.Features.Hunting;
using ProjectCE.Features.Inventory;
using ProjectCE.Features.WorldGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectCE.Editor
{
    /// <summary>
    /// 시드 섬(Pure Nature) + 건축 + 사냥 + 생존을 한 번에 확인하는 통합 테스트 씬(Scenes/Test/SurvivalTest)을 만듭니다.
    /// 플레이어는 사냥 생존자이고, 건설·나무 베기·재료 줍기는 HuntingWorker로 연결합니다.
    /// 섬은 IslandWorld가 Play할 때마다 새 시드로 만듭니다(채집 프리팹·환경은 PureNatureProfileBuilder가 준비).
    /// 하늘·안개·바다·낮밤(DayNightCycle)은 환경 프리팹이 담당합니다.
    /// 씬은 텍스트로 만들지 않고 이 스크립트로 만듭니다(팀 규칙 3번).
    /// </summary>
    public static class SurvivalTestSceneBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/Test/SurvivalTest.unity";

        [MenuItem("ProjectCE/Test/Build Survival Test Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            // 데모 씬이 열려 있으면 프로필 빌더가 그 씬을 닫지 못하므로 빈 씬에서 시작합니다.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!PureNatureProfileBuilder.BuildAll()) return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // 에셋은 NewScene 뒤에 불러옵니다. 앞에서 불러 두면 씬 전환 때 언로드되어 빈 참조로 저장됩니다.
            var settings = AssetDatabase.LoadAssetAtPath<IslandSeedSettings>(PureNatureProfileBuilder.SettingsPath);
            var profile = AssetDatabase.LoadAssetAtPath<IslandBiomeProfile>(PureNatureProfileBuilder.ProfilePath);
            var environmentPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PureNatureProfileBuilder.EnvironmentPrefabPath);
            if (settings == null || profile == null)
            {
                Debug.LogError("[SurvivalTestSceneBuilder] 설정·프로필 에셋을 불러오지 못했습니다: " + PureNatureProfileBuilder.SettingsPath + ", " + PureNatureProfileBuilder.ProfilePath);
                return;
            }

            // 해·안개·바다·낮밤은 환경 프리팹이 담당합니다. 기본 Directional Light는 지웁니다.
            var defaultSun = Object.FindFirstObjectByType<Light>();
            if (defaultSun != null) Object.DestroyImmediate(defaultSun.gameObject);
            if (environmentPrefab != null) PrefabUtility.InstantiatePrefab(environmentPrefab);
            else Debug.LogError("[SurvivalTestSceneBuilder] 환경 프리팹이 없습니다: " + PureNatureProfileBuilder.EnvironmentPrefabPath);

            // 생존자: 사냥 루트 밖에 둡니다. IslandField가 자기 자식 Renderer에 페인트 재질을 씌우기 때문입니다.
            // 모델은 Play할 때 IslandField가 비어 있는 이 자리에 채웁니다.
            var survivor = new GameObject("Survivor");
            survivor.transform.position = new Vector3(0f, 10f, 0f); // Play하면 IslandWorld가 캠프 앞으로 옮깁니다.
            // 수영이 생기기 전까지 깊은 바다로 걸어 들어가지 못하게 합니다.
            survivor.AddComponent<IslandWadeLimit>();

            var island = new GameObject("Island");
            var world = island.AddComponent<IslandWorld>();
            var iso = new SerializedObject(world);
            iso.FindProperty("_settings").objectReferenceValue = settings;
            iso.FindProperty("_profile").objectReferenceValue = profile;
            iso.FindProperty("_randomSeedOnPlay").boolValue = true;
            iso.FindProperty("_buildOnAwake").boolValue = true;
            iso.FindProperty("_spawnTarget").objectReferenceValue = survivor.transform;
            iso.ApplyModifiedPropertiesWithoutUndo();

            var hunting = new GameObject("Hunting");
            var field = hunting.AddComponent<IslandField>();
            var fso = new SerializedObject(field);
            fso.FindProperty("_landscape").objectReferenceValue = null;
            fso.FindProperty("_player").objectReferenceValue = survivor.transform;
            fso.FindProperty("_rabbits").arraySize = 0;
            fso.FindProperty("_groundLayers").intValue = 1 << WorldLayers.Ground;
            fso.FindProperty("_obstacleLayers").intValue = 1 << WorldLayers.Obstacle;
            // 섬의 서식지 점(IWildlifeHabitat)과 물 위치(IWaterMap)·지도(IIslandMap)를 IslandWorld에서 읽습니다.
            fso.FindProperty("_habitatBehaviour").objectReferenceValue = world;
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

            // 건축 시스템은 기존 설정을 그대로 쓰고, 작업자만 사냥 생존자로 바꿉니다.
            // 섬 루트에는 바위·나무도 있어 BuildSurface를 붙이지 않고, 생성된 Terrain을 지면으로 씁니다.
            ConstructionSetup.SetupScene(null, survivor);
            var controller = Object.FindFirstObjectByType<ConstructionController>();
            var cso = new SerializedObject(controller);
            cso.FindProperty("_workerBehaviour").objectReferenceValue = worker;
            cso.ApplyModifiedPropertiesWithoutUndo();

            // 카메라는 사냥의 FollowCamera가 Play할 때 움직입니다. 섬이 넓어서 멀리까지 그립니다.
            var cam = Camera.main;
            cam.farClipPlane = 800f;
            EnablePostProcessing(cam);

            var atmosphere = Object.FindFirstObjectByType<IslandAtmosphere>();
            if (atmosphere != null) atmosphere.Apply(); // Play 전에도 씬 뷰에서 데모와 같은 하늘·안개가 보이게 합니다.

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = hunting;
            Debug.Log("[SurvivalTestSceneBuilder] 완료: " + ScenePath + " (Play할 때마다 시드가 바뀝니다. Island의 Random Seed On Play를 끄면 고정)");
        }

        // 환경 프리팹의 Global Volume(블룸·톤매핑 등)이 보이도록 카메라 포스트프로세싱을 켭니다. Editor 어셈블리가 URP를 참조하지 않아 이름으로 찾습니다.
        private static void EnablePostProcessing(Camera cam)
        {
            var type = System.Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
            if (type == null) return;
            var data = cam.GetComponent(type);
            if (data == null) data = cam.gameObject.AddComponent(type);
            var so = new SerializedObject(data);
            var post = so.FindProperty("m_RenderPostProcessing");
            if (post != null) post.boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
