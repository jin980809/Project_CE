using System.IO;
using ProjectCE.Features.Player;
using ProjectCE.Features.WorldGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectCE.Editor
{
    /// <summary>
    /// 시드 지형 생성 테스트 씬(Scenes/Test/WorldGenTest)과 기본 생성 설정 에셋을 만듭니다.
    /// 지형은 씬에 저장하지 않고 Play할 때 IslandTerrainBuilder가 시드로 만듭니다. 여러 번 실행해도 덮어쓰기만 합니다.
    /// </summary>
    public static class WorldGenTestSceneBuilder
    {
        public const string SettingsPath = "Assets/_Project/Data/WorldGen/IslandGenSettings_Default.asset";
        private const string ScenePath = "Assets/_Project/Scenes/Test/WorldGenTest.unity";
        private const string EnvMatDir = "Assets/_Project/Shared/Art/Environment/Island/Materials";
        private const string PlayerPrefabPath = "Assets/_Project/Features/Player/Prefabs/Player_Test.prefab";

        [MenuItem("ProjectCE/Test/Build WorldGen Test Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var settings = LoadOrCreateSettings();
            WorldPropCatalogBuilder.Prepare();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // 조명은 IslandTest 씬과 같은 톤 (늦은 오후 해 + 푸른 환경광)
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

            var island = new GameObject("Island");
            var builder = island.AddComponent<IslandTerrainBuilder>();

            GameObject player = null;
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (playerPrefab != null)
            {
                player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
                player.transform.position = new Vector3(0f, 50f, 0f);
                player.transform.rotation = Quaternion.Euler(0f, 225f, 0f);
            }
            else
            {
                Debug.LogWarning("[WorldGenTestSceneBuilder] 플레이어 프리팹이 없어 카메라만 배치합니다. 먼저 ProjectCE > Test > Build Island Test Scene을 실행하세요.");
            }

            var so = new SerializedObject(builder);
            so.FindProperty("_settings").objectReferenceValue = settings;
            so.FindProperty("_propCatalog").objectReferenceValue = AssetDatabase.LoadAssetAtPath<WorldPropCatalog>(WorldPropCatalogBuilder.CatalogPath);
            so.FindProperty("_sandMaterial").objectReferenceValue = LoadMaterial("M_Sand");
            so.FindProperty("_grassMaterial").objectReferenceValue = LoadMaterial("M_Grass");
            so.FindProperty("_rockMaterial").objectReferenceValue = LoadMaterial("M_Rock");
            so.FindProperty("_waterMaterial").objectReferenceValue = LoadMaterial("M_Water");
            so.FindProperty("_spawnTarget").objectReferenceValue = player != null ? player.transform : null;
            so.ApplyModifiedPropertiesWithoutUndo();

            var cam = Camera.main;
            cam.farClipPlane = 800f;
            cam.fieldOfView = 40f;
            if (player != null)
            {
                var follow = cam.gameObject.AddComponent<QuarterViewCamera>();
                follow.Target = player.transform;
            }
            else
            {
                // 섬 전체가 보이는 높이에서 내려다봅니다.
                cam.transform.SetPositionAndRotation(new Vector3(0f, 900f, -500f), Quaternion.Euler(60f, 0f, 0f));
                cam.farClipPlane = 3000f;
            }

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[WorldGenTestSceneBuilder] 완료: " + ScenePath + " (Play하면 Island 오브젝트의 시드로 지형을 만듭니다)");
        }

        private static IslandGenSettings LoadOrCreateSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<IslandGenSettings>(SettingsPath);
            if (settings != null) return settings;

            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
            AssetDatabase.Refresh();
            settings = ScriptableObject.CreateInstance<IslandGenSettings>();
            AssetDatabase.CreateAsset(settings, SettingsPath);
            AssetDatabase.SaveAssets();
            return settings;
        }

        private static Material LoadMaterial(string name)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>($"{EnvMatDir}/{name}.mat");
            if (mat == null) Debug.LogError($"[WorldGenTestSceneBuilder] 머티리얼 없음: {EnvMatDir}/{name}.mat");
            return mat;
        }
    }
}
