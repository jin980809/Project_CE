using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectCE.Core;
using ProjectCE.Features.DayNight;
using ProjectCE.Features.Inventory;
using ProjectCE.Features.WorldGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectCE.Editor.WorldGen
{
    /// <summary>
    /// Pure Nature 2: Islands 에셋을 시드 섬 생성에 연결합니다. WorldGenTest 씬 빌더가 실행할 때 아래를 만들거나 덮어씁니다.
    /// 1) 채집 프리팹: 코코넛·판다누스·참나무 = 나무, 작은 바위 = 돌 (Features/WorldGen/Prefabs/Harvest)
    /// 2) 시작 캠프 프리팹 (텐트·모닥불·천 꾸러미·돌무더기·통)
    /// 3) 환경 프리팹: Islands_Demo 씬의 해·바다·수중 볼륨·포스트프로세스·Environment Manager를 해수면 0m에 맞춰 옮기고 밤낮을 붙임
    /// 4) 생성 설정(IslandSeedSettings)과 배치 프로필(IslandBiomeProfile) 에셋 (Data/WorldGen)
    /// 풀·해초 종류와 크기는 데모 지형 파일(Terrain_Island.asset)에서 뽑아 둔 값입니다. 그 파일은 Unity 6.3에서 열리지 않아 직접 읽지 않습니다.
    /// </summary>
    public static class PureNatureProfileBuilder
    {
        public const string BkRoot = "Assets/BK/PureNature_Islands";
        public const string DemoScenePath = BkRoot + "/Scenes/Islands_Demo.unity";
        public const string SettingsPath = "Assets/_Project/Data/WorldGen/IslandSeedSettings_Default.asset";
        public const string ProfilePath = "Assets/_Project/Data/WorldGen/IslandBiomeProfile_PureNature.asset";
        private const string PrefabDir = "Assets/_Project/Features/WorldGen/Prefabs";
        private const string HarvestDir = PrefabDir + "/Harvest";
        public const string EnvironmentPrefabPath = PrefabDir + "/Environment/PN_IslandEnvironment.prefab";
        public const string CampPrefabPath = PrefabDir + "/Camp/PN_StartCamp.prefab";
        private const string DemoPostProcessPath = BkRoot + "/Settings/Islands_PostProcess.asset";
        private const string OceanMaterialPath = "Assets/_Project/Features/WorldGen/Art/Ocean/Materials/PN_Ocean.mat";
        private const string OceanUnderMaterialPath = "Assets/_Project/Features/WorldGen/Art/Ocean/Materials/PN_OceanUnder.mat";
        private const string PostProcessPath = "Assets/_Project/Features/WorldGen/Art/PostProcess/PN_Island_PostProcess.asset";
        private const string IslandArtDir = "Assets/_Project/Shared/Art/Environment/Island/Models";
        private const string WreckageDir = "Assets/_Project/Features/WorldGen/Art/WreckageProps/Prefabs";
        private const string TerrainMaterialGuid = "49c5661de9404325abc2a0da9845cd80";
        // 데모 씬은 해수면이 y=50입니다. 우리 섬은 0이라 환경 오브젝트를 이만큼 내립니다.
        private const float DemoSeaLevel = 50f;
        // 우리 섬 영역(1km)보다 넓게 바다·수중 볼륨을 깝니다.
        private const float OceanSize = 3000f;
        // 물 셰이더는 Unity 기본 Plane(10x10칸)을 고정 배수로 쪼개 파도를 올립니다. 판 하나를 크게 늘리면 삼각형이 커져
        // 파도선이 톱니처럼 꺾이므로, 데모(판 1장 = 1000m)보다 작은 판을 바둑판처럼 깝니다. 파도는 월드 좌표라 이음매가 맞습니다.
        private const int OceanTiles = 5;
        private const float OceanTileSize = 660f;

        /// <summary>WorldGenTest 씬 빌더가 호출합니다. 실패하면 false.</summary>
        public static bool BuildAll()
        {
            if (!AssetDatabase.IsValidFolder(BkRoot))
            {
                EditorUtility.DisplayDialog("Pure Nature 없음", BkRoot + " 폴더가 없습니다. Pure Nature 2: Islands를 먼저 임포트하세요.", "확인");
                return false;
            }
            EnsureFolder(HarvestDir);
            EnsureFolder(Path.GetDirectoryName(ProfilePath).Replace('\\', '/'));

            var harvest = BuildHarvestPrefabs();
            var camp = BuildCampPrefab();
            var environment = BuildEnvironmentPrefab();
            var settings = LoadOrCreate<IslandSeedSettings>(SettingsPath);
            SoftenHills(settings);
            ApplyMapSize(settings);
            var profile = LoadOrCreate<IslandBiomeProfile>(ProfilePath);
            FillProfile(profile, harvest, camp, environment);
            AssetDatabase.SaveAssets();
            Debug.Log("[PureNatureProfileBuilder] 프로필 갱신: " + ProfilePath);
            return true;
        }

        /// <summary>
        /// L01 2장: 지형 전체 2km, 육지 1.56km. 예전 기본값(1024m·1.2km, 반지름 0.62)일 때만 크기와 해상도를 바꿔 직접 조정한 값은 지킵니다.
        /// 시드 검증 메뉴도 이걸 먼저 부릅니다.
        /// </summary>
        public static void ApplyMapSize(IslandSeedSettings settings)
        {
            var so = new SerializedObject(settings);
            var size = so.FindProperty("_size");
            var radius = so.FindProperty("_mainRadius");
            if (size.intValue == 1024 || size.intValue == 1200)
            {
                size.intValue = 2000;
                // 섬이 커진 만큼 격자도 늘려 1~2m 간격을 지킨다.
                so.FindProperty("_heightmap").intValue = (int)IslandSeedSettings.HeightmapQuality.Large2049;
                so.FindProperty("_alphamapResolution").intValue = 1024;
                so.FindProperty("_detailResolution").intValue = 1024;
            }
            if (Mathf.Approximately(radius.floatValue, 0.62f)) radius.floatValue = 0.9f;
            if (so.ApplyModifiedPropertiesWithoutUndo()) EditorUtility.SetDirty(settings);
        }

        /// <summary>
        /// 배치 프로필(나무·바위 배율, 간격 등)만 이 파일의 값으로 다시 채웁니다. 채집·캠프·환경 프리팹은 이미 만들어 둔 것을 쓰고,
        /// 씬은 건드리지 않습니다. 배치 수치만 바꿨을 때 테스트 씬을 통째로 다시 만들지 않으려고 둡니다.
        /// </summary>
        [MenuItem("ProjectCE/WorldGen/Refill Biome Profile Only")]
        public static void RefillProfileOnly()
        {
            var harvest = new Dictionary<string, GameObject>();
            foreach (var name in TreeHarvestNames.Concat(OakNames).Append(BananaName).Concat(StoneHarvestNames))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{HarvestDir}/PN_{name}_Harvest.prefab");
                if (prefab != null) harvest[name] = prefab;
            }
            var camp = AssetDatabase.LoadAssetAtPath<GameObject>(CampPrefabPath);
            var environment = AssetDatabase.LoadAssetAtPath<GameObject>(EnvironmentPrefabPath);
            var profile = AssetDatabase.LoadAssetAtPath<IslandBiomeProfile>(ProfilePath);
            if (harvest.Count == 0 || camp == null || environment == null || profile == null)
            {
                EditorUtility.DisplayDialog("프로필을 채울 수 없음", "채집·캠프·환경 프리팹이나 프로필이 없습니다. ProjectCE/Test/Build Survival Test Scene을 먼저 실행하세요.", "확인");
                return;
            }
            FillProfile(profile, harvest, camp, environment);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            Debug.Log("[PureNatureProfileBuilder] 배치 프로필만 다시 채움: " + ProfilePath);
        }

        // 채집 프리팹으로 만드는 BK 나무·작은 바위 이름.
        private static readonly string[] TreeHarvestNames = { "Coconut1", "Coconut2", "Coconut3", "Coconut4", "Coconut5", "Coconut6", "Pandanace1", "Pandanace2", "Pandanace3" };
        // 우리 참나무(Art/MountainOaks). 채집 프리팹은 PN_CE_Oak_*_Harvest.
        private const string OakDir = "Assets/_Project/Features/WorldGen/Art/MountainOaks/Prefabs";
        private static readonly string[] OakNames = { "CE_Oak_Broad", "CE_Oak_Ridge", "CE_Oak_Tall" };
        private static GameObject Oak(string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{OakDir}/{name}.prefab");
        private static readonly string[] StoneHarvestNames = { "Boulder_12", "Boulder_13" };

        /// <summary>높이는 돌산이 맡으므로 흙산은 낮고 완만하게 바꿉니다. 예전 기본값일 때만 바꿔 직접 조정한 값은 지킵니다.</summary>
        private static void SoftenHills(IslandSeedSettings settings)
        {
            var so = new SerializedObject(settings);
            var mountain = so.FindProperty("_mountainHeight");
            var cliff = so.FindProperty("_cliffHeight");
            if (Mathf.Approximately(mountain.floatValue, 80f)) mountain.floatValue = 36f;
            if (Mathf.Approximately(cliff.floatValue, 10f)) cliff.floatValue = 5f;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
        }

        // ---------------- 1) 채집 프리팹 ----------------

        private static Dictionary<string, GameObject> BuildHarvestPrefabs()
        {
            var result = new Dictionary<string, GameObject>();
            var stump = AssetDatabase.LoadAssetAtPath<GameObject>(IslandArtDir + "/TreeStump_01.fbx");
            foreach (var name in TreeHarvestNames)
            {
                // 나무: E를 길게 눌러 베면 나무 3. 그루터기만 남았다가 다시 자랍니다.
                result[name] = MakeHarvest(name, BkPrefab("Trees/" + name), ResourceType.Wood, 3, 3f, 0.5f, 60f, stump);
            }
            BuildOakHarvest(result);
            result[BananaName] = MakeBananaHarvest();
            foreach (var name in StoneHarvestNames)
            {
                // 작은 바위: E로 바로 주워 돌 2.
                result[name] = MakeHarvest(name, BkPrefab("Rocks/" + name), ResourceType.Stone, 2, 0f, 0.9f, 45f, null);
            }
            return result;
        }

        // 참나무: 야자·판다누스와 똑같이 베어지고 다시 자랍니다.
        private static void BuildOakHarvest(Dictionary<string, GameObject> result)
        {
            var stump = AssetDatabase.LoadAssetAtPath<GameObject>(IslandArtDir + "/TreeStump_01.fbx");
            foreach (var name in OakNames)
                result[name] = MakeHarvest(name, Oak(name), ResourceType.Wood, 3, 3f, 0.5f, 60f, stump);
        }

        private static IslandBiomeProfile.ObjectEntry OakEntry(Func<string, GameObject> harvest) =>
            Obj(OakEntryName, Rule(spacing: 9f, chance: 0.45f, minY: 1.5f, maxY: 140f, minCoast: 6f, maxCoast: 1000f, maxSlope: 30f, scale: (0.85f, 1.35f), radius: 2.2f, sink: 0.25f),
                Array.ConvertAll(OakNames, name => harvest(name)));

        // 우리 바나나 나무(Art/BananaTree). 열매 따기는 아직 없고 벨 수만 있다.
        private const string BananaName = "CE_BananaTree";
        private const string BananaEntryName = "바나나 나무 (나무 채집)";
        private const string BananaPath = "Assets/_Project/Features/WorldGen/Art/BananaTree/Prefabs/CE_BananaTree.prefab";

        private static GameObject MakeBananaHarvest()
        {
            var stump = AssetDatabase.LoadAssetAtPath<GameObject>(IslandArtDir + "/TreeStump_01.fbx");
            var prefab = MakeHarvest(BananaName, AssetDatabase.LoadAssetAtPath<GameObject>(BananaPath), ResourceType.Wood, 1, 1.5f, 0.35f, 60f, stump);
            if (prefab == null) return null;
            // 줄기가 무른 풀이라 크기와 상관없이 두 번이면 쓰러진다(GDD 6-4).
            var node = new SerializedObject(prefab.GetComponent<ResourceNode>());
            node.FindProperty("_chopBySize").boolValue = false;
            node.FindProperty("_fewestStrikes").intValue = 2;
            node.FindProperty("_mostStrikes").intValue = 2;
            node.FindProperty("_logPieces").intValue = 1;
            node.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SavePrefabAsset(prefab);
            return prefab;
        }

        // 숲에는 흩지 않고 물가에만 심는다. 자리는 IslandMapGenerator.PlantBananas가 정하고 여기 값은 땅에 박는 깊이만 쓴다.
        private static IslandBiomeProfile.ObjectEntry BananaEntry(GameObject harvest) =>
            Obj(BananaEntryName, Rule(spacing: 9f, chance: 0f, minY: 0.9f, maxY: 140f, minCoast: 8f, maxCoast: 1000f, maxSlope: 24f, scale: (0.85f, 1.15f), radius: 1.2f, sink: 0.08f), harvest);

        /// <summary>이미 있는 프로필에 바나나 나무만 넣습니다(다른 나무의 조정한 크기는 그대로).</summary>
        [MenuItem("ProjectCE/WorldGen/Add Bananas To Biome Profile")]
        public static void AddBananas()
        {
            var profile = AssetDatabase.LoadAssetAtPath<IslandBiomeProfile>(ProfilePath);
            var harvest = MakeBananaHarvest();
            if (profile == null || harvest == null)
            {
                Debug.LogError("[PureNatureProfileBuilder] 프로필이나 바나나 프리팹 없음");
                return;
            }
            var objects = new List<IslandBiomeProfile.ObjectEntry>(profile.Objects);
            objects.RemoveAll(o => o.Name == BananaEntryName);
            int after = objects.FindLastIndex(o => Array.Exists(o.Prefabs, p => p != null && IslandTreeZones.SpeciesOf(p.name) != IslandTreeSpecies.None));
            objects.Insert(after + 1, BananaEntry(harvest));
            profile.Objects = objects.ToArray();
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            foreach (var m in harvest.GetComponentsInChildren<MeshFilter>(true)) Debug.Log($"T| banana {m.name} {m.sharedMesh.bounds}");
        }

        private const string OakEntryName = "참나무 (나무 채집)";

        /// <summary>
        /// 이미 있는 프로필에 참나무만 넣습니다. 프로필을 통째로 다시 채우면 에셋에서 직접 조정한 야자·판다누스 크기가 되돌아가서 따로 둡니다.
        /// 배치 간격·비율은 IslandMapGenerator.PlantTrees와 IslandTreeZones가 정합니다.
        /// </summary>
        [MenuItem("ProjectCE/WorldGen/Add Oaks To Biome Profile")]
        public static void AddOaks()
        {
            var profile = AssetDatabase.LoadAssetAtPath<IslandBiomeProfile>(ProfilePath);
            if (profile == null)
            {
                Debug.LogError("[PureNatureProfileBuilder] 프로필 없음: " + ProfilePath);
                return;
            }
            var harvest = new Dictionary<string, GameObject>();
            BuildOakHarvest(harvest);
            var objects = new List<IslandBiomeProfile.ObjectEntry>(profile.Objects);
            objects.RemoveAll(o => o.Name == OakEntryName);
            int after = objects.FindLastIndex(o => Array.Exists(o.Prefabs, p => p != null && IslandTreeZones.SpeciesOf(p.name) != IslandTreeSpecies.None));
            objects.Insert(after + 1, OakEntry(name => harvest[name]));
            profile.Objects = objects.ToArray();
            profile.FormationPlants = Array.FindAll(profile.FormationPlants, p => p != null && IslandTreeZones.SpeciesOf(p.name) != IslandTreeSpecies.Oak)
                .Concat(OakNames.Select(Oak).Where(p => p != null)).ToArray();
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
        }

        private static GameObject MakeHarvest(string name, GameObject basePrefab, ResourceType type, int amount, float chop, float radius, float respawn, GameObject stumpModel)
        {
            if (basePrefab == null) return null;
            string path = $"{HarvestDir}/PN_{name}_Harvest.prefab";
            var go = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            try
            {
                GameObject depleted = null;
                if (stumpModel != null)
                {
                    depleted = (GameObject)PrefabUtility.InstantiatePrefab(stumpModel, go.transform);
                    depleted.name = "Stump";
                    depleted.transform.localPosition = Vector3.zero;
                    depleted.transform.localRotation = Quaternion.Inverse(go.transform.localRotation);
                    Vector3 s = go.transform.lossyScale;
                    depleted.transform.localScale = new Vector3(1f / Mathf.Max(0.001f, s.x), 1f / Mathf.Max(0.001f, s.y), 1f / Mathf.Max(0.001f, s.z)) * 0.8f;
                    depleted.SetActive(false);
                }
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = false;
                var node = go.GetComponent<ResourceNode>() ?? go.AddComponent<ResourceNode>();
                var so = new SerializedObject(node);
                so.FindProperty("_type").enumValueIndex = (int)type;
                so.FindProperty("_amount").intValue = amount;
                so.FindProperty("_chopSeconds").floatValue = chop;
                so.FindProperty("_respawnSeconds").floatValue = respawn;
                so.FindProperty("_interactRadius").floatValue = radius;
                so.FindProperty("_depletedVisual").objectReferenceValue = depleted;
                so.ApplyModifiedPropertiesWithoutUndo();
                return PrefabUtility.SaveAsPrefabAsset(go, path);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // ---------------- 2) 시작 캠프 ----------------

        private static GameObject BuildCampPrefab()
        {
            var root = new GameObject("PN_StartCamp");
            try
            {
                // 캠프 앞(+Z)이 바다 쪽입니다. 모닥불을 가운데 두고 텐트는 뒤, 재료는 옆에 둡니다.
                var tent = Model(root.transform, IslandArtDir + "/Tent_01.fbx", "Tent", new Vector3(-1.2f, 0f, -3.6f), 15f);
                if (tent != null) AddBoxCollider(tent);
                var fire = Model(root.transform, IslandArtDir + "/Campfire_01.fbx", "Campfire", Vector3.zero, 0f);
                if (fire != null)
                {
                    var lightGo = new GameObject("FireLight");
                    lightGo.transform.SetParent(fire.transform, false);
                    lightGo.transform.localPosition = new Vector3(0f, 0.8f, 0f);
                    var light = lightGo.AddComponent<Light>();
                    light.type = LightType.Point;
                    light.color = new Color(1f, 0.62f, 0.3f);
                    light.range = 12f;
                    light.intensity = 2.5f;
                    light.shadows = LightShadows.None;
                    lightGo.AddComponent<CampfireFlicker>();
                }
                var cloth = Model(root.transform, IslandArtDir + "/ClothBundle_01.fbx", "ClothBundle", new Vector3(-2.4f, 0f, -0.6f), 30f);
                if (cloth != null) AddNode(cloth, ResourceType.Cloth, 1, 0.4f);
                var stones = Model(root.transform, IslandArtDir + "/StonePile_01.fbx", "StonePile", new Vector3(2.6f, 0f, -1.4f), 0f);
                if (stones != null) AddNode(stones, ResourceType.Stone, 2, 0.35f);
                BkModel(root.transform, "Props/Barrel_1", new Vector3(2.9f, 0f, 1.3f), 40f);
                BkModel(root.transform, "Props/Barrel_2", new Vector3(3.6f, 0f, 0.4f), 110f);
                return PrefabUtility.SaveAsPrefabAsset(root, CampPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject Model(Transform parent, string path, string name, Vector3 position, float yaw)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null)
            {
                Debug.LogWarning("[PureNatureProfileBuilder] 모델 없음: " + path);
                return null;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.name = name;
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * go.transform.localRotation;
            return go;
        }

        private static void BkModel(Transform parent, string prefab, Vector3 position, float yaw)
        {
            var asset = BkPrefab(prefab);
            if (asset == null) return;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * go.transform.localRotation;
        }

        private static void AddBoxCollider(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            var box = go.AddComponent<BoxCollider>();
            box.center = go.transform.InverseTransformPoint(bounds.center);
            var size = go.transform.InverseTransformVector(bounds.size);
            box.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
        }

        private static void AddNode(GameObject go, ResourceType type, int amount, float radius)
        {
            var node = go.AddComponent<ResourceNode>();
            var so = new SerializedObject(node);
            so.FindProperty("_type").enumValueIndex = (int)type;
            so.FindProperty("_amount").intValue = amount;
            so.FindProperty("_chopSeconds").floatValue = 0f;
            so.FindProperty("_respawnSeconds").floatValue = 20f;
            so.FindProperty("_interactRadius").floatValue = radius;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------------- 3) 환경 프리팹 ----------------

        private static readonly string[] EnvironmentRoots =
        {
            "Directional Light", "Global Volume", "Reflection Probe", "Water", "Underwater Box Volume", "Underwater Fog Volume", "Fx", "Environment Manager",
        };

        private static GameObject BuildEnvironmentPrefab()
        {
            var previousActive = SceneManager.GetActiveScene();
            var demo = EditorSceneManager.OpenScene(DemoScenePath, OpenSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(demo);
                var container = new GameObject("PN_IslandEnvironment");
                SceneManager.MoveGameObjectToScene(container, demo);

                foreach (var root in demo.GetRootGameObjects())
                {
                    if (Array.IndexOf(EnvironmentRoots, root.name) < 0) continue;
                    root.transform.SetParent(container.transform, true);
                }
                container.transform.position = new Vector3(0f, -DemoSeaLevel, 0f);

                Light sun = null;
                GameObject water = null;
                ReflectionProbe probe = null;
                foreach (Transform child in container.transform)
                {
                    switch (child.name)
                    {
                        case "Directional Light":
                            sun = child.GetComponent<Light>();
                            break;
                        case "Water":
                            foreach (var c in child.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                            water = child.gameObject;
                            break;
                        case "Global Volume":
                            SetReference(child, "sharedProfile", LoadOrCreatePostProcess());
                            break;
                        case "Underwater Box Volume":
                            foreach (var box in child.GetComponents<BoxCollider>()) box.size = new Vector3(OceanSize, box.size.y, OceanSize);
                            break;
                        case "Underwater Fog Volume":
                            child.localScale = new Vector3(OceanSize, child.localScale.y, OceanSize);
                            ClearReference(child, "targetCamera");
                            break;
                        case "Reflection Probe":
                            probe = child.GetComponent<ReflectionProbe>();
                            if (probe != null)
                            {
                                probe.mode = ReflectionProbeMode.Realtime;
                                probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                                probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
                                probe.resolution = 256;
                                probe.size = new Vector3(OceanSize, 200f, OceanSize);
                            }
                            break;
                        case "Fx":
                            // 물방울·플랑크톤은 섬마다 시드로 흩어 놓으므로 데모 위치 것은 뺍니다.
                            for (int i = child.childCount - 1; i >= 0; i--)
                            {
                                var fx = child.GetChild(i);
                                // 빛줄기(LightShafts)는 데모 섬 위치에 고정돼 있어 우리 섬에서는 엉뚱한 풀밭 위에 흰 쐐기로 보이므로 뺍니다.
                                if (fx.name.StartsWith("Bubbles") || fx.name.StartsWith("Plankton") || fx.name.StartsWith("LightShafts")) Object.DestroyImmediate(fx.gameObject);
                            }
                            break;
                    }
                }

                if (water != null) TileOcean(water);

                // 데모 씬의 하늘·안개·환경광을 그대로 들고 갑니다.
                var atmosphere = container.AddComponent<IslandAtmosphere>();
                var aso = new SerializedObject(atmosphere);
                aso.FindProperty("_skybox").objectReferenceValue = RenderSettings.skybox;
                aso.FindProperty("_sun").objectReferenceValue = sun;
                aso.FindProperty("_fog").boolValue = RenderSettings.fog;
                aso.FindProperty("_fogMode").intValue = (int)RenderSettings.fogMode;
                aso.FindProperty("_fogColor").colorValue = RenderSettings.fogColor;
                aso.FindProperty("_fogDensity").floatValue = RenderSettings.fogDensity;
                aso.FindProperty("_fogStart").floatValue = RenderSettings.fogStartDistance;
                aso.FindProperty("_fogEnd").floatValue = RenderSettings.fogEndDistance;
                aso.FindProperty("_ambientMode").intValue = (int)RenderSettings.ambientMode;
                aso.FindProperty("_ambientSky").colorValue = RenderSettings.ambientSkyColor;
                aso.FindProperty("_ambientEquator").colorValue = RenderSettings.ambientEquatorColor;
                aso.FindProperty("_ambientGround").colorValue = RenderSettings.ambientGroundColor;
                aso.FindProperty("_reflectionProbe").objectReferenceValue = probe;
                aso.ApplyModifiedPropertiesWithoutUndo();

                var cycle = container.AddComponent<DayNightCycle>();
                var cso = new SerializedObject(cycle);
                cso.FindProperty("_sun").objectReferenceValue = sun;
                cso.ApplyModifiedPropertiesWithoutUndo();
                var ui = container.AddComponent<DayNightToggleUI>();
                var uso = new SerializedObject(ui);
                uso.FindProperty("_cycle").objectReferenceValue = cycle;
                uso.FindProperty("_font").objectReferenceValue = FindKoreanFont();
                uso.ApplyModifiedPropertiesWithoutUndo();

                return PrefabUtility.SaveAsPrefabAsset(container, EnvironmentPrefabPath);
            }
            finally
            {
                // 데모 씬은 저장하지 않고 닫아 원래 상태를 지킵니다.
                if (previousActive.IsValid()) SceneManager.SetActiveScene(previousActive);
                EditorSceneManager.CloseScene(demo, true);
            }
        }

        /// <summary>
        /// 데모 포스트프로세스의 복사본. 원본은 블룸이 넓게 번져 쿼터뷰의 밝은 모래가 눈부시므로 줄입니다.
        /// 처음 만들 때만 값을 바꿔, 이후 Inspector에서 조정한 값은 지킵니다.
        /// Editor 어셈블리가 URP를 참조하지 않아 SerializedObject로 다룹니다.
        /// </summary>
        private static Object LoadOrCreatePostProcess()
        {
            var existing = AssetDatabase.LoadMainAssetAtPath(PostProcessPath);
            if (existing != null) return existing;
            if (!AssetDatabase.CopyAsset(DemoPostProcessPath, PostProcessPath))
            {
                Debug.LogWarning("[PureNatureProfileBuilder] 포스트프로세스 복사 실패: " + DemoPostProcessPath);
                return AssetDatabase.LoadMainAssetAtPath(DemoPostProcessPath);
            }
            foreach (var part in AssetDatabase.LoadAllAssetsAtPath(PostProcessPath))
            {
                if (part == null || part.name != "Bloom") continue;
                var so = new SerializedObject(part);
                SetParameter(so, "threshold", 1.1f);
                SetParameter(so, "intensity", 0.4f);
                SetParameter(so, "scatter", 0.65f);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(part);
            }
            AssetDatabase.SaveAssets();
            return AssetDatabase.LoadMainAssetAtPath(PostProcessPath);
        }

        private static void SetParameter(SerializedObject so, string name, float value)
        {
            var v = so.FindProperty(name + ".m_Value");
            var o = so.FindProperty(name + ".m_OverrideState");
            if (v != null) v.floatValue = value;
            if (o != null) o.boolValue = true;
        }

        private static void TileOcean(GameObject water)
        {
            var t = water.transform;
            // 파도 높이를 줄인 복사본을 씁니다(BK 원본은 그대로). 꼭짓점 파도가 높으면 물가 선이 삼각형마다 꺾여 톱니처럼 보입니다.
            var renderer = water.GetComponent<Renderer>();
            if (renderer != null && renderer.sharedMaterial != null)
            {
                var ocean = AssetDatabase.LoadAssetAtPath<Material>(OceanMaterialPath);
                if (ocean == null)
                {
                    ocean = new Material(renderer.sharedMaterial);
                    AssetDatabase.CreateAsset(ocean, OceanMaterialPath);
                }
                if (ocean.HasProperty("_WavesHeight")) ocean.SetFloat("_WavesHeight", 0.12f);
                // BK_Water에서 물 불투명도는 깊이/Edges Fade이고, 거품도 같은 값(깊이/Edges Fade, 1로 자르지 않음)을 곱합니다.
                // 원본(Edges Fade 0.01)은 수심 1cm부터 물이 불투명한데 거품은 수심 4~10cm에서야 진해져,
                // 그 사이에 얕은 물 색(밝은 청록)이 띠로 보였습니다. Edges Fade만 키우면 거품도 같은 비율로 사라집니다.
                // 그래서 Edges Fade 0.1로 불투명도가 거품과 같은 속도로 올라오게 하고(띠 구간은 거의 투명),
                // 줄어든 배율만큼 Foam Power를 올리고, Foam Distance로 거품 폭을 원본과 비슷하게 맞춥니다.
                if (ocean.HasProperty("_EdgesFade")) ocean.SetFloat("_EdgesFade", 0.1f);
                if (ocean.HasProperty("_FoamPower")) ocean.SetFloat("_FoamPower", 0.9f);
                if (ocean.HasProperty("_FoamDistance")) ocean.SetFloat("_FoamDistance", 2f);
                // 테셀레이션은 거리와 상관없이 삼각형을 이 배수로 쪼갭니다(16이면 바다 판 하나가 약 5만 삼각형).
                // 파도 높이가 0.12m라 8로도 물결 모양 차이가 거의 없고, 삼각형 수는 약 4분의 1이 됩니다.
                if (ocean.HasProperty("_TessValue")) ocean.SetFloat("_TessValue", 8f);
                EditorUtility.SetDirty(ocean);
                renderer.sharedMaterial = ocean;
            }

            // 바다 아래면(WaterUnder)도 같은 셰이더라 위에서 보이지 않아도 테셀레이션 비용을 그대로 냅니다.
            // 물속에서만 보이는 면이라 테셀레이션 1인 복사본으로 바꿉니다(BK 원본 Ocean_under는 그대로).
            foreach (var under in water.GetComponentsInChildren<Renderer>(true))
            {
                if (under == renderer || under.sharedMaterial == null || !under.sharedMaterial.HasProperty("_TessValue")) continue;
                var underMat = AssetDatabase.LoadAssetAtPath<Material>(OceanUnderMaterialPath);
                if (underMat == null)
                {
                    underMat = new Material(under.sharedMaterial);
                    AssetDatabase.CreateAsset(underMat, OceanUnderMaterialPath);
                }
                underMat.SetFloat("_TessValue", 1f);
                EditorUtility.SetDirty(underMat);
                under.sharedMaterial = underMat;
            }
            var center = t.localPosition;
            t.localScale = new Vector3(OceanTileSize / 10f, t.localScale.y, OceanTileSize / 10f);
            float start = -(OceanTiles - 1) * 0.5f * OceanTileSize;
            for (int z = 0; z < OceanTiles; z++)
                for (int x = 0; x < OceanTiles; x++)
                {
                    var tile = x == 0 && z == 0 ? water : Object.Instantiate(water, t.parent);
                    tile.name = x == 0 && z == 0 ? "Water" : $"Water ({x},{z})";
                    tile.transform.localPosition = center + new Vector3(start + x * OceanTileSize, 0f, start + z * OceanTileSize);
                }
        }

        private static void ClearReference(Transform t, string field) => SetReference(t, field, null);

        private static void SetReference(Transform t, string field, Object value)
        {
            foreach (var mb in t.GetComponents<MonoBehaviour>())
            {
                if (mb == null) continue;
                var so = new SerializedObject(mb);
                var prop = so.FindProperty(field);
                if (prop == null || prop.propertyType != SerializedPropertyType.ObjectReference) continue;
                prop.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static Font FindKoreanFont()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Font Pretendard", new[] { "Assets/_Project/Shared/Art/Fonts" }))
            {
                var font = AssetDatabase.LoadAssetAtPath<Font>(AssetDatabase.GUIDToAssetPath(guid));
                if (font != null) return font;
            }
            return null;
        }

        // ---------------- 4) 프로필 ----------------

        private static void FillProfile(IslandBiomeProfile profile, Dictionary<string, GameObject> harvest, GameObject camp, GameObject environment)
        {
            profile.Layers = new[]
            {
                Layer("Sand01"), Layer("SandBeach"), Layer("SandShells"), Layer("SandUnderwater"),
                Layer("Mud01"), Layer("Mud02"), Layer("Grass01"), Layer("Grass02"),
            };
            profile.Roles = new IslandSurfaceRoles { SeaFloor = 0, Beach = 1, Shells = 2, Shallow = 3, Mud = 4, Rock = 5, Grass = 6, GrassAlt = 7 };
            profile.TerrainMaterial = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(TerrainMaterialGuid));
            if (profile.TerrainMaterial == null) Debug.LogWarning("[PureNatureProfileBuilder] 데모 Terrain 머티리얼을 찾지 못해 기본 Terrain 머티리얼을 씁니다.");
            // 완만한 물가가 지형 단순화(LOD)로 뭉개지면 파도선이 계단처럼 꺾여 보이므로 정밀하게 그립니다.
            profile.HeightmapPixelError = 1f;
            profile.EnvironmentPrefab = environment;
            profile.StartCampPrefab = camp;

            // 필수 구조물(L01): 사용자가 만든 잔해 프랍(Features/WorldGen/Art/WreckageProps)과 Pure Nature 나무.
            GameObject Wreck(string name)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{WreckageDir}/{name}.prefab");
                if (prefab == null) Debug.LogWarning("[PureNatureProfileBuilder] 잔해 프랍 없음: " + name);
                return prefab;
            }
            profile.FuelCanPrefab = Wreck("CE_FuelCan_Standard");
            profile.CrackedFuelCanPrefab = Wreck("CE_FuelCan_Cracked");
            profile.CargoPrefabs = Array.FindAll(new[] { Wreck("CE_Cargo_01_BrokenCrate"), Wreck("CE_Cargo_02_Duffel"), Wreck("CE_Cargo_03_Suitcase") }, p => p != null);
            profile.PlaneStandInPrefab = Wreck("CE_Cargo_04_TornFuselage");
            const string aircraft = "Assets/_Project/Features/WorldGen/Art/CoastalFloatplane/Prefabs/CE_CoastalFloatplane_";
            profile.DamagedPlanePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(aircraft + "Damaged.prefab");
            profile.RepairingPlanePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(aircraft + "Repairing.prefab");
            profile.RepairedPlanePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(aircraft + "Repaired.prefab");
            const string pond = "Assets/_Project/Features/WorldGen/Art/FreshwaterPond/";
            profile.PondWaterMaterial = AssetDatabase.LoadAssetAtPath<Material>(pond + "Materials/CE_Freshwater.mat");
            profile.PondShorePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(pond + "Prefabs/CE_Pond_Shore.prefab");
            profile.CaveEntrancePrefabs = Array.FindAll(new[] { Wreck("CE_Cave_01_CoastalArch"), Wreck("CE_Cave_02_SlantedCrevice") }, p => p != null);
            profile.BigTreePrefabs = Array.FindAll(new[] { BkPrefab("Trees/Coconut1"), BkPrefab("Trees/Coconut5") }, p => p != null);

            GameObject H(string name) => harvest.TryGetValue(name, out var p) ? p : null;
            // 순서가 배치 우선순위입니다(큰 것 먼저). 높이는 해수면 기준 m, 해안 거리는 땅 + / 물 -.
            // 식물 배율(12/07): BK 모델이 이미 실제 크기라 1.75m 생존자 옆에서 나무가 지나치게 커 보였다. 실제 크기 안쪽으로 줄였다
            // (덤불 약 1~3.5m, 판다누스 약 4.5~10m, 코코넛 약 2~16m).
            profile.Objects = new[]
            {
                // 돌산 조각: 배치는 IslandRockFormations가 시드로 조합합니다(데모 씬의 세운 기둥 + 눕힌 받침).
                Formation("돌산 기둥", IslandFormationPart.Pillar, BkPrefab("Rocks/IslandCliff1")),
                Formation("돌산 받침", IslandFormationPart.Base, BkPrefab("Rocks/IslandCliff1"), BkPrefab("Rocks/IslandCliff2")),
                Formation("돌산 주변 바위", IslandFormationPart.Boulder, BkPrefab("Rocks/Boulder_8"), BkPrefab("Rocks/Boulder_10"), BkPrefab("Rocks/Boulder_11")),
                // 낱개 바위는 바닥이 뜨지 않게 주변에서 가장 낮은 지면에 맞춥니다(fit).
                Obj("해안 바위", Rule(spacing: 70f, chance: 0.35f, minY: -3f, maxY: 8f, minCoast: -8f, maxCoast: 10f, cluster: (140f, 0f), scale: (0.4f, 0.8f), sink: 3f, radius: 14f, fit: 15f),
                    BkPrefab("Rocks/IslandCliff1"), BkPrefab("Rocks/IslandCliff2")),
                Obj("모래 위 바위", Rule(spacing: 80f, chance: 0.25f, minY: -2f, maxY: 2.5f, minCoast: -6f, maxCoast: 6f, scale: (0.3f, 0.7f), sink: 3f, radius: 14f, fit: 15f),
                    BkPrefab("Rocks/IslandCliff1_Sand"), BkPrefab("Rocks/IslandClif2_Sand")),
                Obj("수중 바위", Rule(spacing: 70f, chance: 0.45f, minY: -40f, maxY: -8f, minCoast: -400f, maxCoast: -25f, cluster: (130f, -0.1f), scale: (0.5f, 1.2f), sink: 3f, radius: 12f, fit: 15f),
                    BkPrefab("Rocks/IslandCliff1_underwater"), BkPrefab("Rocks/IslandCliff2_underwater")),
                Obj("코코넛 야자 (나무 채집)", Rule(spacing: 9f, chance: 0.65f, minY: 0.8f, maxY: 60f, minCoast: 6f, maxCoast: 110f, maxSlope: 32f, cluster: (90f, -0.25f), scale: (0.5f, 0.9f), radius: 2f),
                    H("Coconut1"), H("Coconut2"), H("Coconut3"), H("Coconut4"), H("Coconut5"), H("Coconut6")),
                Obj("판다누스 (나무 채집)", Rule(spacing: 11f, chance: 0.45f, minY: 1.5f, maxY: 95f, minCoast: 15f, maxCoast: 1000f, maxSlope: 30f, cluster: (120f, 0f), scale: (0.4f, 0.7f), radius: 2.2f),
                    H("Pandanace1"), H("Pandanace2"), H("Pandanace3")),
                OakEntry(H),
                BananaEntry(H(BananaName)),
                Obj("큰 바위", Rule(spacing: 8f, chance: 0.35f, minY: -22f, maxY: 95f, minCoast: -40f, maxCoast: 1000f, maxSlope: 50f, cluster: (60f, 0.1f), scale: (0.5f, 2.4f), align: 0.6f, sink: 0.3f, radius: 2.5f),
                    BkPrefab("Rocks/Boulder_8"), BkPrefab("Rocks/Boulder_9"), BkPrefab("Rocks/Boulder_10"), BkPrefab("Rocks/Boulder_11"), BkPrefab("Rocks/Boulder_14"), BkPrefab("Rocks/Boulder_15")),
                Obj("작은 바위 (돌 채집)", Rule(spacing: 20f, chance: 0.4f, minY: 0.5f, maxY: 60f, minCoast: 8f, maxCoast: 1000f, maxSlope: 30f, scale: (0.55f, 0.85f), align: 0.5f, radius: 1.2f),
                    H("Boulder_12"), H("Boulder_13")),
                Obj("덤불", Rule(spacing: 6f, chance: 0.5f, minY: 1f, maxY: 90f, minCoast: 14f, maxCoast: 1000f, maxSlope: 38f, cluster: (50f, -0.3f), scale: (0.5f, 1f), radius: 1.2f, terrainTree: true),
                    BkPrefab("Trees/Bush1"), BkPrefab("Trees/Bush2"), BkPrefab("Trees/Bush3")),
                Obj("조개·불가사리", Rule(spacing: 10f, chance: 0.08f, minY: -0.6f, maxY: 1.6f, minCoast: -3f, maxCoast: 8f, scale: (0.6f, 1.6f), align: 1f, radius: 0.5f), false,
                    BkPrefab("Seashells/Starfish1"), BkPrefab("Seashells/Starfish2"), BkPrefab("Seashells/Shell1_Up"), BkPrefab("Seashells/Shell1_Down"), BkPrefab("Seashells/Shell2"), BkPrefab("Seashells/Pearl")),
                Obj("떠밀려 온 통", Rule(spacing: 110f, chance: 0.35f, minY: 0.2f, maxY: 2.2f, minCoast: 1f, maxCoast: 10f, maxSlope: 15f, scale: (1f, 1f), align: 0.8f, radius: 1.5f),
                    BkPrefab("Props/Barrel_1"), BkPrefab("Props/Barrel_2"), BkPrefab("Props/Barrel_3")),
                Obj("해적 유해", Rule(spacing: 380f, chance: 0.5f, minY: 0.3f, maxY: 2.5f, minCoast: 2f, maxCoast: 10f, maxSlope: 12f, scale: (1f, 1f), align: 1f, radius: 2f), false,
                    BkPrefab("Pirate/Pirate")),
                Obj("물방울", Rule(spacing: 80f, chance: 0.35f, minY: -40f, maxY: -6f, minCoast: -1000f, maxCoast: -15f, scale: (1f, 1f), radius: 3f), false,
                    BkPrefab("Fx/Bubbles")),
                Obj("플랑크톤", Rule(spacing: 300f, chance: 0.5f, minY: -40f, maxY: -8f, minCoast: -1000f, maxCoast: -30f, scale: (1f, 1f), radius: 5f), false,
                    BkPrefab("Fx/Plankton")),
            };

            profile.FormationPlants = Array.FindAll(new[]
            {
                BkPrefab("Trees/Bush1"), BkPrefab("Trees/Bush2"), BkPrefab("Trees/Bush3"), BkPrefab("Trees/Pandanace1"), BkPrefab("Trees/Pandanace3"),
                BkPrefab("Trees/Coconut1"), BkPrefab("Trees/Coconut5"), Oak("CE_Oak_Broad"), Oak("CE_Oak_Ridge"), Oak("CE_Oak_Tall"),
            }, plant => plant != null);

            var details = new List<IslandBiomeProfile.DetailEntry>();
            foreach (var d in Details)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(d.Guid));
                if (prefab == null)
                {
                    Debug.LogWarning($"[PureNatureProfileBuilder] 디테일 프리팹 없음: {d.Name} ({d.Guid})");
                    continue;
                }
                details.Add(new IslandBiomeProfile.DetailEntry
                {
                    Name = prefab.name,
                    Prefab = prefab,
                    MinWidth = d.MinWidth, MaxWidth = d.MaxWidth, MinHeight = d.MinHeight, MaxHeight = d.MaxHeight,
                    NoiseSpread = d.NoiseSpread, Density = d.Density, NoiseSeed = d.NoiseSeed,
                    HealthyColor = new Color(0.263f, 0.976f, 0.165f), DryColor = new Color(0.804f, 0.737f, 0.102f),
                    Rule = d.Rule,
                });
            }
            profile.Details = details.ToArray();
            EditorUtility.SetDirty(profile);
        }

        private static IslandScatterRule Rule(float spacing, float chance, float minY, float maxY, float minCoast, float maxCoast,
            float minSlope = 0f, float maxSlope = 90f, (float scale, float threshold)? cluster = null, (float min, float max)? scale = null,
            float align = 0f, float sink = 0f, float radius = 1f, bool terrainTree = false, bool mainOnly = false, float fit = 0f)
        {
            var s = scale ?? (1f, 1f);
            var c = cluster ?? (0f, 0f);
            return new IslandScatterRule
            {
                AsTerrainTree = terrainTree, Spacing = spacing, Chance = chance,
                MinHeight = minY, MaxHeight = maxY, MinCoast = minCoast, MaxCoast = maxCoast, MinSlope = minSlope, MaxSlope = maxSlope,
                ClusterScale = c.scale, ClusterThreshold = c.threshold, MinScale = s.min, MaxScale = s.max,
                AlignToNormal = align, Sink = sink, Radius = radius, MainIslandOnly = mainOnly, FitRadius = fit,
            };
        }

        private static IslandBiomeProfile.ObjectEntry Formation(string name, IslandFormationPart part, params GameObject[] prefabs) =>
            Obj(name, new IslandScatterRule { Formation = part }, true, prefabs);

        private static IslandBiomeProfile.ObjectEntry Obj(string name, IslandScatterRule rule, params GameObject[] prefabs) => Obj(name, rule, true, prefabs);

        private static IslandBiomeProfile.ObjectEntry Obj(string name, IslandScatterRule rule, bool obstacle, params GameObject[] prefabs)
        {
            var list = new List<GameObject>();
            foreach (var p in prefabs) if (p != null) list.Add(p);
            if (list.Count == 0) Debug.LogWarning("[PureNatureProfileBuilder] 프리팹이 없어 건너뜀: " + name);
            return new IslandBiomeProfile.ObjectEntry { Name = name, Prefabs = list.ToArray(), Obstacle = obstacle, Rule = rule };
        }

        // ---------------- 공용 ----------------

        public static GameObject BkPrefab(string relative)
        {
            string path = $"{BkRoot}/Prefabs/{relative}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) Debug.LogWarning("[PureNatureProfileBuilder] 프리팹 없음: " + path);
            return prefab;
        }

        private static TerrainLayer Layer(string name)
        {
            string path = $"{BkRoot}/Textures/Surfaces/TerrainLayers/{name}.terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null) Debug.LogWarning("[PureNatureProfileBuilder] TerrainLayer 없음: " + path);
            return layer;
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // 데모 지형(Terrain_Island.asset)의 디테일 41종. 크기·밀도는 원본 그대로, 높이·해안 범위는 데모 분포를 해수면 0m 기준으로 옮긴 값입니다.
        private readonly struct DetailDef
        {
            public readonly string Name, Guid;
            public readonly float MinWidth, MaxWidth, MinHeight, MaxHeight, NoiseSpread, Density;
            public readonly int NoiseSeed;
            public readonly IslandDetailRule Rule;

            public DetailDef(string name, string guid, float minW, float maxW, float minH, float maxH, float spread, float density, int noiseSeed,
                float minY, float maxY, float minCoast, float maxCoast, float maxSlope, float patchScale, float patchThreshold, int coverage)
            {
                Name = name; Guid = guid; MinWidth = minW; MaxWidth = maxW; MinHeight = minH; MaxHeight = maxH;
                NoiseSpread = spread; Density = density; NoiseSeed = noiseSeed;
                Rule = new IslandDetailRule
                {
                    MinHeight = minY, MaxHeight = maxY, MinCoast = minCoast, MaxCoast = maxCoast, MaxSlope = maxSlope,
                    PatchScale = patchScale, PatchThreshold = patchThreshold, Coverage = coverage,
                };
            }
        }

        private static readonly DetailDef[] Details =
        {
            new DetailDef("Grass1", "02ef8db388f544d6ac807b67758063ee", 0.5f, 1.1f, 0.5f, 1.1f, 2.36f, 2.5f, 959277944, 1f, 80f, 12f, 1000f, 32f, 40f, -0.3f, 255),
            new DetailDef("Grass2", "5b7f82bb880d4b07a816096326b25e8e", 1f, 2f, 1f, 3f, 0.1f, 2f, 830944943, 1f, 80f, 12f, 1000f, 32f, 40f, -0.3f, 255),
            new DetailDef("LandDetail2", "8959c2ce095d4eb387e0d89f3c0f9d0e", 1f, 2f, 1f, 3f, 0.1f, 2f, 1231923288, 1f, 80f, 10f, 1000f, 35f, 30f, 0.1f, 210),
            new DetailDef("LandDetail3", "5dff9e8c44d24df5804ce691f95aa057", 1f, 3f, 0.1f, 0.2f, 0.37f, 2f, 448214489, 1f, 80f, 10f, 1000f, 35f, 30f, 0.1f, 210),
            new DetailDef("LandDetail4", "50735f34b7da42889b94713ababe17ba", 0.5f, 1.25f, 0.5f, 1f, 0.1f, 2f, 2085924513, 1f, 80f, 10f, 1000f, 35f, 30f, 0.1f, 210),
            new DetailDef("LandDetail5", "91ab9175b39e4243a065b27a4d33d883", 0.5f, 2f, 0.5f, 2f, 1.25f, 2f, 1146655578, 1.5f, 80f, 14f, 1000f, 35f, 25f, 0.4f, 190),
            new DetailDef("LandDetail6", "115611a83bf24e1a8c7df487cd1a544d", 0.5f, 2f, 0.5f, 2f, 62.6f, 2f, 1939955033, 1.5f, 80f, 14f, 1000f, 35f, 25f, 0.4f, 190),
            new DetailDef("LandDetail7", "8faf8407a2f1417aafc7fc355f9674ff", 1f, 2f, 1f, 2f, 0.1f, 2f, 1034769186, 0.4f, 20f, 4f, 70f, 30f, 25f, 0.35f, 200),
            new DetailDef("Aloe1", "37c6058d649849399ecd8453f0d0e9d5", 0.7f, 1f, 0.7f, 1f, 0.1f, 1f, 1828971340, 1.5f, 80f, 14f, 1000f, 35f, 25f, 0.4f, 190),
            new DetailDef("Aloe2", "d91d1eb25948408988cbd8c28d2987c8", 1f, 1.5f, 1f, 1.5f, 0.49f, 1f, 1783121251, 1.5f, 80f, 14f, 1000f, 35f, 25f, 0.4f, 190),
            new DetailDef("LandDetail10", "83eb4858addf4de5ad6fea60dc7ab7e4", 1f, 2.2f, 1f, 2.2f, 1.52f, 1f, 334757220, 1.5f, 80f, 14f, 1000f, 35f, 25f, 0.4f, 190),
            new DetailDef("BigKelp1", "0ada26a7892244f69a8ccc4485666d6c", 1f, 2f, 1f, 2f, 0.1f, 1f, 467286907, -36f, -12f, -1000f, -25f, 90f, 35f, 0.2f, 200),
            new DetailDef("BigKelp2", "f615095358c34e0abde5aada38e99392", 1f, 2f, 1f, 2f, 0.1f, 2f, 162670347, -36f, -12f, -1000f, -25f, 90f, 35f, 0.2f, 200),
            new DetailDef("BigKelp3", "2cdd450925354b4897276ac7dca30fd4", 1f, 2f, 1f, 2f, 0.1f, 2f, 1090513410, -36f, -12f, -1000f, -25f, 90f, 35f, 0.2f, 200),
            new DetailDef("BigKelp4", "ca89717752a54e1391c7ad11b45aac45", 1f, 2f, 1f, 2f, 0.1f, 2f, 2043737850, -36f, -12f, -1000f, -25f, 90f, 35f, 0.2f, 200),
            new DetailDef("Algae1", "308ccda5b49b45929c5570164daac185", 0.5f, 2f, 0.5f, 2f, 2.5f, 1.5f, 591085822, -36f, -2.5f, -1000f, -4f, 90f, 30f, 0.15f, 200),
            new DetailDef("Algae2", "917ff4d24e124413b9e6e05c83ddfc57", 0.5f, 1f, 0.5f, 1f, 0.49f, 1.5f, 41874592, -36f, -1.5f, -1000f, -3f, 90f, 35f, -0.15f, 230),
            new DetailDef("UnderwaterDetail17", "bbc4af3385124f729976b8f648f1a36b", 2f, 3f, 2f, 3f, 0.1f, 1f, 1232094993, -36f, -10f, -1000f, -20f, 90f, 30f, 0.4f, 180),
            new DetailDef("UnderwaterDetail18", "af6435ce01ed4b07a9876d5a2a549ae6", 2f, 3f, 2f, 3f, 0.1f, 2f, 1932073526, -36f, -10f, -1000f, -20f, 90f, 30f, 0.4f, 180),
            new DetailDef("UnderwaterDetail19", "9c2e2688a86840c3815db54389860696", 1f, 2f, 1f, 2f, 0.1f, 1f, 633225185, -30f, -2f, -1000f, -4f, 90f, 25f, 0.45f, 180),
            new DetailDef("UnderwaterDetail20", "c0911f7f298a442bb87957393e0c860b", 2f, 3f, 2f, 3f, 0.83f, 1f, 748286568, -30f, -2f, -1000f, -4f, 90f, 25f, 0.45f, 180),
            new DetailDef("UnderwaterDetail21", "aac536e0964a45cd8fa4c44ed5a841fe", 0.5f, 2f, 0.5f, 2f, 1.63f, 1f, 688808916, -30f, -2f, -1000f, -4f, 90f, 28f, 0.2f, 200),
            new DetailDef("UnderwaterDetail22", "a30e6a01d6c0475e84d220056e8e7562", 1f, 2f, 1f, 2f, 1.45f, 1.5f, 1720827067, -30f, -2f, -1000f, -4f, 90f, 28f, 0.2f, 200),
            new DetailDef("UnderwaterDetail23", "07fdede194d94e49a2c186928a594af1", 1f, 4f, 2f, 4f, 1.78f, 2f, 1357326715, -30f, -2f, -1000f, -4f, 90f, 28f, 0.2f, 200),
            new DetailDef("UnderwaterDetail24", "fe1645c52f964625912fc5a52d34478c", 1f, 3f, 1f, 3f, 1.24f, 1f, 1778454570, -30f, -2f, -1000f, -4f, 90f, 25f, 0.45f, 180),
            new DetailDef("UnderwaterDetail25", "c784e2d4a255446880090fde4edbf00b", 2f, 3f, 2f, 3f, 0.1f, 1f, 818561403, -36f, -10f, -1000f, -20f, 90f, 30f, 0.4f, 180),
            new DetailDef("UnderwaterDetail26", "6fcda190f6414e3890615a08db8285c9", 2f, 4f, 2f, 4f, 0.1f, 1f, 1532321720, -30f, -2f, -1000f, -4f, 90f, 25f, 0.45f, 180),
            new DetailDef("UnderwaterDetail27", "5e387b35591e4f70a2da5e6c74908b85", 1f, 2f, 1f, 2f, 1.21f, 1f, 1231828286, -30f, -2f, -1000f, -4f, 90f, 25f, 0.45f, 180),
            new DetailDef("UnderwaterDetail28", "5a86b3af8ec94ef7b7ed809e45a0a6ee", 1.5f, 2.5f, 1.5f, 2.5f, 2.78f, 1f, 1531032550, -30f, -2f, -1000f, -4f, 90f, 25f, 0.45f, 180),
            new DetailDef("UnderwaterDetail29", "687915fedab24aeeb1c60296f528b0cc", 2f, 3f, 2f, 3f, 7.52f, 1f, 2001021936, -30f, -2f, -1000f, -4f, 90f, 25f, 0.45f, 180),
            new DetailDef("UnderwaterDetail30", "411453c396204e1d862bcdbdc7df40c6", 1f, 2f, 1f, 2f, 0.1f, 2f, 1997720546, -30f, -2f, -1000f, -4f, 90f, 25f, 0.45f, 180),
            new DetailDef("UnderwaterDetail31", "16a3d35c7bdb4aeeb606a67ca7de6c47", 1f, 2f, 1f, 2f, 0.1f, 2f, 1610485394, -30f, -2f, -1000f, -4f, 90f, 25f, 0.45f, 180),
            new DetailDef("UnderwaterDetail32", "80284cb139bf41a0b0dab9fd59df6f0c", 1f, 2f, 1f, 2f, 0.1f, 2f, 1169693468, -30f, -2f, -1000f, -4f, 90f, 25f, 0.45f, 180),
            new DetailDef("UnderwaterDetail33", "48f8fadd47c34f59a8af6fab33427629", 3f, 5f, 3f, 5f, 0.1f, 2f, 987674785, -30f, -2f, -1000f, -4f, 90f, 25f, 0.45f, 180),
            new DetailDef("UnderwaterDetail34", "12d37abacd3f43eea12e7882c30eed12", 3f, 6f, 3f, 6f, 0.1f, 2f, 1709297063, -30f, -2f, -1000f, -4f, 90f, 25f, 0.45f, 180),
            new DetailDef("UnderwaterDetail35", "1f3e565352f9425b99cb8abf9b181275", 3f, 5f, 3f, 5f, 0.1f, 2f, 725349513, -30f, -2f, -1000f, -4f, 90f, 25f, 0.45f, 180),
            new DetailDef("UnderwaterDetail36", "c316696271d443f0801e6d3170923cb9", 1f, 2f, 1f, 2f, 0.1f, 1f, 592742972, -30f, -2f, -1000f, -4f, 90f, 25f, 0.45f, 180),
            new DetailDef("UnderwaterDetail37", "af662f9e525345b69d660577f28a9963", 1f, 2f, 1f, 2f, 0.1f, 1f, 135523063, -30f, -2f, -1000f, -4f, 90f, 25f, 0.45f, 180),
            new DetailDef("UnderwaterDetail38", "7d03dc9f310343948ec2d7a3fbaa83a7", 1f, 2f, 1f, 2f, 0.1f, 1f, 997443371, -8f, -0.6f, -60f, -1f, 90f, 20f, 0.35f, 180),
            new DetailDef("LandDetail39", "d8263c51c41b4b129412274da254178a", 3f, 3f, 1f, 1f, 0.1f, 2f, 434935118, 0.4f, 20f, 4f, 70f, 30f, 25f, 0.35f, 200),
            new DetailDef("LandDetail40", "b2616d17fa2545dda9e12db5bbc27895", 3f, 3f, 1f, 1f, 0.1f, 2f, 1821972626, 0.4f, 20f, 4f, 70f, 30f, 25f, 0.35f, 200)
        };
    }
}
