using ProjectCE.Editor.WorldGen;
using ProjectCE.Features.Player;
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
        private const string TerrainDataPath = "Assets/_Project/Data/WorldGen/WorldGenTest_Terrain.asset";
        private const string PlayerPrefabPath = "Assets/_Project/Features/Player/Prefabs/Player_Test.prefab";

        [MenuItem("ProjectCE/Test/Build WorldGen Test Scene")]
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
                Debug.LogError("[WorldGenTestSceneBuilder] 설정·프로필 에셋을 불러오지 못했습니다: " + PureNatureProfileBuilder.SettingsPath + ", " + PureNatureProfileBuilder.ProfilePath);
                return;
            }

            // 해·안개·포스트프로세스·바다는 환경 프리팹(데모 씬에서 가져온 것)이 담당합니다. 기본 Directional Light는 지웁니다.
            var defaultSun = Object.FindFirstObjectByType<Light>();
            if (defaultSun != null) Object.DestroyImmediate(defaultSun.gameObject);
            if (environmentPrefab != null) PrefabUtility.InstantiatePrefab(environmentPrefab);
            else Debug.LogError("[WorldGenTestSceneBuilder] 환경 프리팹이 없습니다: " + PureNatureProfileBuilder.EnvironmentPrefabPath);

            GameObject player = null;
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (playerPrefab != null)
            {
                player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
                player.transform.position = new Vector3(0f, 10f, 0f); // Play하면 IslandWorld가 남쪽 해안 캠프 앞으로 옮깁니다.
                if (player.GetComponent<IslandWadeLimit>() == null) player.AddComponent<IslandWadeLimit>();
            }
            else
            {
                Debug.LogWarning("[WorldGenTestSceneBuilder] 플레이어 프리팹이 없어 카메라만 배치합니다. 먼저 ProjectCE > Test > Build Island Test Scene을 실행하세요.");
            }

            var island = new GameObject("Island");
            var world = island.AddComponent<IslandWorld>();
            var so = new SerializedObject(world);
            so.FindProperty("_settings").objectReferenceValue = settings;
            so.FindProperty("_profile").objectReferenceValue = profile;
            so.FindProperty("_randomSeedOnPlay").boolValue = false; // 배치한 섬으로 Play합니다. 다시 Build하면 새 시드입니다.
            so.FindProperty("_buildOnAwake").boolValue = true;
            so.FindProperty("_spawnTarget").objectReferenceValue = player != null ? player.transform : null;
            so.ApplyModifiedPropertiesWithoutUndo();

            // 로스트아크·디아블로 시점: 북쪽이 화면 위, 위에서 50도대로 내려다보는 좁은 화각, 휠 줌.
            var cam = Camera.main;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 600f;
            cam.fieldOfView = 35f;
            EnablePostProcessing(cam);
            if (player != null)
            {
                var follow = cam.gameObject.AddComponent<QuarterViewCamera>();
                var cso = new SerializedObject(follow);
                cso.FindProperty("_target").objectReferenceValue = player.transform;
                cso.FindProperty("_yaw").floatValue = 0f;
                cso.FindProperty("_pitch").floatValue = 52f;
                cso.FindProperty("_distance").floatValue = 20f;
                cso.FindProperty("_lookHeight").floatValue = 1f;
                cso.FindProperty("_fieldOfView").floatValue = 35f;
                cso.FindProperty("_wheelZoom").boolValue = true;
                cso.FindProperty("_minDistance").floatValue = 12f;
                cso.FindProperty("_maxDistance").floatValue = 28f;
                cso.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                cam.transform.SetPositionAndRotation(new Vector3(0f, 700f, -450f), Quaternion.Euler(55f, 0f, 0f));
                cam.farClipPlane = 2000f;
            }

            // 건축: 숫자키 건설·철거 시스템(ConstructionSetup). 섬 루트에는 바위·나무도 있어 BuildSurface를 붙이지 않고,
            // 생성된 Terrain을 지면으로 씁니다. 플레이어 프리팹에는 인벤토리·채집·작업자가 이미 붙어 있습니다.
            if (player != null) ConstructionSetup.SetupScene(null, player);

            var atmosphere = Object.FindFirstObjectByType<IslandAtmosphere>();
            if (atmosphere != null) atmosphere.Apply(); // Play 전에도 씬 뷰에서 데모와 같은 하늘·안개가 보이게 합니다.
            world.PlaceInScene(IslandSeeds.NewRandom(), terrainData =>
            {
                // 높이·지면 텍스처를 채우기 전에 에셋으로 만들어야 지면 텍스처가 함께 저장됩니다.
                AssetDatabase.DeleteAsset(TerrainDataPath);
                AssetDatabase.CreateAsset(terrainData, TerrainDataPath);
            });
            EditorUtility.SetDirty(world);
            if (player != null)
            {
                var rotation = Quaternion.Euler(52f, 0f, 0f);
                cam.transform.SetPositionAndRotation(player.transform.position + Vector3.up - rotation * Vector3.forward * 20f, rotation);
            }

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[WorldGenTestSceneBuilder] 완료: " + ScenePath + " (새 시드의 섬을 씬에 배치했습니다. Play해도 같은 섬입니다. Play마다 바꾸려면 Island 오브젝트에서 Random Seed On Play를 켜세요)");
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
