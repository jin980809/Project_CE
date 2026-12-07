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
    /// 시드 섬 테스트 씬(Scenes/Test/WorldGenTest)을 만듭니다. 다른 씬은 건드리지 않습니다.
    /// Pure Nature 프로필·채집 프리팹·환경 프리팹을 먼저 갱신하고, 새 시드로 만든 섬을 씬에 배치합니다(TerrainData는 Data/WorldGen에 저장).
    /// 데모 씬의 원래 Terrain과 TerrainData는 쓰지도 바꾸지도 않습니다. 여러 번 실행해도 덮어쓰기만 합니다.
    /// </summary>
    public static class WorldGenTestSceneBuilder
    {
        public const string SettingsPath = PureNatureProfileBuilder.SettingsPath;
        private const string ScenePath = "Assets/_Project/Scenes/Test/WorldGenTest.unity";
        private const string TerrainDataPath = "Assets/_Project/Data/WorldGen/Terrain/WorldGenTest_Terrain.asset";

        [MenuItem("ProjectCE/Test/Build WorldGen Test Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            // 데모 씬이 열려 있으면 프로필 빌더가 그 씬을 닫지 못하므로 빈 씬에서 시작합니다.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!PureNatureProfileBuilder.BuildAll()) return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            if (!PopulateScene(out var world, out var survivor)) return;
            var cam = Camera.main;

            var atmosphere = Object.FindFirstObjectByType<IslandAtmosphere>();
            if (atmosphere != null) atmosphere.Apply(); // Play 전에도 씬 뷰에서 데모와 같은 하늘·안개가 보이게 합니다.
            world.PlaceInScene(world.NewSeed(), terrainData =>
            {
                // 높이·지면 텍스처를 채우기 전에 에셋으로 만들어야 지면 텍스처가 함께 저장됩니다.
                AssetDatabase.DeleteAsset(TerrainDataPath);
                AssetDatabase.CreateAsset(terrainData, TerrainDataPath);
            });
            EditorUtility.SetDirty(world);
            {
                // Play 전 씬 뷰·Game 뷰에서도 캠프 쪽이 보이게 둡니다.
                var rotation = Quaternion.Euler(52f, 0f, 0f);
                cam.transform.SetPositionAndRotation(survivor.transform.position + Vector3.up - rotation * Vector3.forward * 20f, rotation);
            }

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[WorldGenTestSceneBuilder] 완료: " + ScenePath + " (새 시드의 섬을 씬에 배치했습니다. Play해도 같은 섬입니다. Play마다 바꾸려면 Island 오브젝트에서 Random Seed On Play를 켜세요)");
        }

        /// <summary>
        /// 방금 만든 빈 씬(NewSceneSetup.DefaultGameObjects)에 환경 프리팹·생존자·섬(IslandWorld)·사냥·인벤토리·건축·카메라를 채웁니다.
        /// 섬 지형은 만들지 않습니다(씬에 배치할지, Play할 때 만들지는 부르는 쪽이 정함). 로컬 멀티 섬 씬 빌더도 같은 구성을 쓰려고 나눴습니다.
        /// </summary>
        public static bool PopulateScene(out IslandWorld world, out GameObject survivor)
        {
            world = null;
            survivor = null;

            // 에셋은 NewScene 뒤에 불러옵니다. 앞에서 불러 두면 씬 전환 때 언로드되어 빈 참조로 저장됩니다.
            var settings = AssetDatabase.LoadAssetAtPath<IslandSeedSettings>(PureNatureProfileBuilder.SettingsPath);
            var profile = AssetDatabase.LoadAssetAtPath<IslandBiomeProfile>(PureNatureProfileBuilder.ProfilePath);
            var environmentPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PureNatureProfileBuilder.EnvironmentPrefabPath);
            if (settings == null || profile == null)
            {
                Debug.LogError("[WorldGenTestSceneBuilder] 설정·프로필 에셋을 불러오지 못했습니다: " + PureNatureProfileBuilder.SettingsPath + ", " + PureNatureProfileBuilder.ProfilePath);
                return false;
            }

            // 해·안개·포스트프로세스·바다는 환경 프리팹(데모 씬에서 가져온 것)이 담당합니다. 기본 Directional Light는 지웁니다.
            var defaultSun = Object.FindFirstObjectByType<Light>();
            if (defaultSun != null) Object.DestroyImmediate(defaultSun.gameObject);
            if (environmentPrefab != null) PrefabUtility.InstantiatePrefab(environmentPrefab);
            else Debug.LogError("[WorldGenTestSceneBuilder] 환경 프리팹이 없습니다: " + PureNatureProfileBuilder.EnvironmentPrefabPath);

            // 생존자: SurvivalTestSceneBuilder(사냥·생존·인벤토리·건축 통합 씬)와 같은 구성입니다.
            // 그 빌더는 다른 팀원 담당이라 고치지 않고 같은 설정을 여기서 따로 만듭니다. 바뀌면 이쪽도 맞춰 주세요.
            // 모델·카메라(FollowCamera)·체력·허기·수분·체온·HUD·미니맵은 Play할 때 IslandField가 이 오브젝트에 채웁니다.
            survivor = new GameObject("Survivor");
            survivor.transform.position = new Vector3(0f, 10f, 0f); // 아래 PlaceInScene이 캠프 앞으로 옮깁니다.
            // 수영이 생기기 전까지 깊은 바다로 걸어 들어가지 못하게 합니다.
            survivor.AddComponent<IslandWadeLimit>();

            var island = new GameObject("Island");
            world = island.AddComponent<IslandWorld>();
            var so = new SerializedObject(world);
            so.FindProperty("_settings").objectReferenceValue = settings;
            so.FindProperty("_profile").objectReferenceValue = profile;
            so.FindProperty("_randomSeedOnPlay").boolValue = false; // 배치한 섬으로 Play합니다. 다시 Build하면 새 시드입니다.
            so.FindProperty("_buildOnAwake").boolValue = true;
            so.FindProperty("_spawnTarget").objectReferenceValue = survivor.transform;
            // 검증된 시드 목록(L01-01)이 있으면 연결합니다. 없으면 메뉴 ProjectCE > WorldGen > 시드 검증을 먼저 돌리세요.
            so.FindProperty("_validatedSeeds").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TextAsset>(IslandSeedValidation.ListPath);
            so.ApplyModifiedPropertiesWithoutUndo();

            // 사냥·생존: IslandField가 동물 서식지(IWildlifeHabitat)·물 위치(IWaterMap)·지도(IIslandMap)를 IslandWorld에서 읽습니다.
            var hunting = new GameObject("Hunting");
            var field = hunting.AddComponent<IslandField>();
            var fso = new SerializedObject(field);
            fso.FindProperty("_landscape").objectReferenceValue = null;
            fso.FindProperty("_player").objectReferenceValue = survivor.transform;
            fso.FindProperty("_rabbits").arraySize = 0;
            fso.FindProperty("_groundLayers").intValue = 1 << WorldLayers.Ground;
            fso.FindProperty("_obstacleLayers").intValue = 1 << WorldLayers.Obstacle;
            fso.FindProperty("_habitatBehaviour").objectReferenceValue = world;
            fso.FindProperty("_butcherFromBelt").boolValue = false;
            fso.ApplyModifiedPropertiesWithoutUndo();

            var worker = survivor.AddComponent<HuntingWorker>();
            var wso = new SerializedObject(worker);
            wso.FindProperty("_field").objectReferenceValue = field;
            wso.ApplyModifiedPropertiesWithoutUndo();

            // 인벤토리·채집·제작·퀵슬롯·시설 배치·가방 창(Tab).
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
            survivor.AddComponent<Crafter>();
            survivor.AddComponent<Quickbar>();
            survivor.AddComponent<FacilityPlacement>();
            survivor.AddComponent<InventoryWindow>();

            // 건축: 숫자키 건설·철거(ConstructionSetup). 작업자는 사냥 생존자입니다.
            // 섬 루트에는 바위·나무도 있어 BuildSurface를 붙이지 않고, 생성된 Terrain을 지면으로 씁니다.
            ConstructionSetup.SetupScene(null, survivor);
            var controller = Object.FindFirstObjectByType<ConstructionController>();
            if (controller != null)
            {
                var ctrl = new SerializedObject(controller);
                ctrl.FindProperty("_workerBehaviour").objectReferenceValue = worker;
                ctrl.ApplyModifiedPropertiesWithoutUndo();
            }

            // 카메라는 Play할 때 IslandField의 FollowCamera가 움직입니다(쿼터뷰, V로 3인칭).
            var cam = Camera.main;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 600f;
            EnablePostProcessing(cam);
            return true;
        }

        // 데모의 Global Volume(블룸·톤매핑 등)이 보이도록 카메라 포스트프로세싱을 켭니다. Editor 어셈블리가 URP를 참조하지 않아 이름으로 찾습니다.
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
