using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectCE.Core;
using ProjectCE.Features.Construction;
using ProjectCE.Features.Inventory;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectCE.Editor
{
    /// <summary>
    /// 단계 건설·판자·철거·재료 수급에 필요한 에셋(모델 임포트, 반투명 재질, 완성 프리팹, 설계도)과
    /// 씬 연결을 에디터 API로 만듭니다. SurvivalTest·WorldGenTest 빌더가 호출하고, 작업자(_workerBehaviour)는 호출한 쪽이 연결합니다.
    /// </summary>
    public static class ConstructionSetup
    {
        private const string Root = "Assets/_Project/Features/Construction";
        private const string ArtDir = Root + "/Art/Models";
        private const string MatDir = Root + "/Art/Materials";
        private const string PrefabDir = Root + "/Prefabs/Structures";
        private const string BlueprintDir = "Assets/_Project/Data/Construction/Blueprints";
        private const string ShaderPath = Root + "/Art/Shaders/ConstructionReveal.shader";
        private const string EnvDir = "Assets/_Project/Shared/Art/Environment/Island/Models";
        private static readonly float[] PlankHeights = { .43f, .92f };

        private struct StageDef
        {
            public string Name;
            public float Seconds;
            public (ResourceType type, int amount)[] Costs;

            public StageDef(string name, float seconds, params (ResourceType, int)[] costs)
            {
                Name = name;
                Seconds = seconds;
                Costs = costs;
            }
        }

        private struct Def
        {
            public string Id, DisplayName, ModelPath;
            public StageDef[] Stages;
            public bool FencePost, Plank, CampfireLight;
        }

        private const ResourceType Wood = ResourceType.Wood;
        private const ResourceType Stone = ResourceType.Stone;
        private const ResourceType Cloth = ResourceType.Cloth;

        // 1~5 숫자키 순서와 같습니다. 단계 이름·시간·재료는 여기서 조정합니다.
        private static readonly Def[] Defs =
        {
            new Def { Id = "FencePost", DisplayName = "목책", ModelPath = ArtDir + "/FencePost_01.fbx", FencePost = true,
                Stages = new[] { new StageDef("목책 세우기", 3f, (Wood, 1)) } },
            new Def { Id = "Tent", DisplayName = "텐트", ModelPath = ArtDir + "/Tent_Staged.fbx",
                Stages = new[] { new StageDef("나무 세우기", 4f, (Wood, 3)), new StageDef("천막 덮기", 4f, (Cloth, 3)) } },
            new Def { Id = "Campfire", DisplayName = "모닥불", ModelPath = ArtDir + "/Campfire_Staged.fbx", CampfireLight = true,
                Stages = new[] { new StageDef("돌 놓기", 2f, (Stone, 4)), new StageDef("나무 놓기", 2f, (Wood, 2)), new StageDef("불 피우기", 1.5f, (Wood, 1)) } },
            new Def { Id = "WoodHut", DisplayName = "오두막", ModelPath = ArtDir + "/WoodHut_01.fbx",
                Stages = new[]
                {
                    new StageDef("토대 짓기", 4f, (Stone, 6)), new StageDef("기둥 세우기", 3f, (Wood, 4)),
                    new StageDef("벽 세우기", 5f, (Wood, 8)), new StageDef("지붕 얹기", 4f, (Wood, 4), (Cloth, 2)),
                } },
            new Def { Id = "Plank", DisplayName = "판자", Plank = true,
                Stages = new[] { new StageDef("판자 대기", 3f, (Wood, 2)) } },
        };

        public static void ConfigureModels(Dictionary<string, Material> envMats)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { ArtDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var mi = (ModelImporter)AssetImporter.GetAtPath(path);
                mi.animationType = ModelImporterAnimationType.None;
                mi.importAnimation = false;
                mi.importCameras = false;
                mi.importLights = false;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                mi.bakeAxisConversion = true;
                // 손에 드는 도구는 충돌체가 필요 없습니다.
                string file = Path.GetFileName(path);
                mi.addCollider = !file.StartsWith("ConstructionHammer") && !file.StartsWith("Axe");
                foreach (var kv in envMats)
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
                mi.SaveAndReimport();
            }
        }

        // ---------------- Resource nodes ----------------

        /// <summary>씬에 흩어 놓은 나무·돌무더기·천 꾸러미에 재료 수급 컴포넌트를 붙입니다.</summary>
        public static void SetupResourceNodes(Transform props)
        {
            var stump = Load<GameObject>(EnvDir + "/TreeStump_01.fbx");
            int trees = 0, stones = 0, cloths = 0;
            foreach (Transform child in props)
            {
                string n = child.name;
                if (n.StartsWith("Tree_"))
                {
                    var stumpInstance = (GameObject)PrefabUtility.InstantiatePrefab(stump, child);
                    stumpInstance.name = "Stump";
                    stumpInstance.transform.localPosition = Vector3.zero;
                    stumpInstance.transform.localRotation = Quaternion.identity;
                    stumpInstance.SetActive(false);
                    AddNode(child.gameObject, ResourceType.Wood, 3, 3f, .45f, stumpInstance);
                    trees++;
                }
                else if (n.StartsWith("StonePile"))
                {
                    AddNode(child.gameObject, ResourceType.Stone, 2, 0f, .35f, null);
                    stones++;
                }
                else if (n.StartsWith("ClothBundle"))
                {
                    AddNode(child.gameObject, ResourceType.Cloth, 1, 0f, .4f, null);
                    cloths++;
                }
            }
            Debug.Log($"[ConstructionSetup] 재료 지점: 나무 {trees}, 돌무더기 {stones}, 천 꾸러미 {cloths}");
        }

        private static void AddNode(GameObject go, ResourceType type, int amount, float chopSeconds, float radius, GameObject depleted)
        {
            // 다시 자라야 하므로 정적 배칭에서 뺍니다.
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = false;
            var node = go.AddComponent<ResourceNode>();
            var so = new SerializedObject(node);
            so.FindProperty("_type").enumValueIndex = (int)type;
            so.FindProperty("_amount").intValue = amount;
            so.FindProperty("_chopSeconds").floatValue = chopSeconds;
            so.FindProperty("_respawnSeconds").floatValue = 10f;
            so.FindProperty("_interactRadius").floatValue = radius * go.transform.localScale.x;
            so.FindProperty("_depletedVisual").objectReferenceValue = depleted;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------------- Assets ----------------

        public static ConstructionBlueprint[] CreateBlueprints(out GameObject plankPrefab, bool includeHut = true)
        {
            Directory.CreateDirectory(PrefabDir);
            Directory.CreateDirectory(BlueprintDir);
            plankPrefab = CreatePlankPrefab();
            var result = new List<ConstructionBlueprint>();
            for (int i = 0; i < Defs.Length; i++)
            {
                var d = Defs[i];
                if (!includeHut && d.Id == "WoodHut") continue;
                GameObject prefab;
                Vector2 footprint;
                float height;
                if (d.Plank)
                {
                    prefab = plankPrefab;
                    footprint = new Vector2(1f, .2f);
                    height = 1.1f;
                }
                else
                {
                    prefab = CreateStructurePrefab(d, out Bounds b);
                    footprint = new Vector2(b.size.x, b.size.z);
                    height = Mathf.Max(0.3f, b.max.y);
                }
                string path = $"{BlueprintDir}/BP_{d.Id}.asset";
                var bp = AssetDatabase.LoadAssetAtPath<ConstructionBlueprint>(path);
                if (bp == null)
                {
                    bp = ScriptableObject.CreateInstance<ConstructionBlueprint>();
                    AssetDatabase.CreateAsset(bp, path);
                }
                var so = new SerializedObject(bp);
                so.FindProperty("_displayName").stringValue = d.DisplayName;
                so.FindProperty("_completedPrefab").objectReferenceValue = prefab;
                so.FindProperty("_footprint").vector2Value = footprint;
                so.FindProperty("_height").floatValue = height;
                so.FindProperty("_isFencePost").boolValue = d.FencePost;
                so.FindProperty("_isPlank").boolValue = d.Plank;
                var stages = so.FindProperty("_stages");
                stages.arraySize = d.Stages.Length;
                for (int s = 0; s < d.Stages.Length; s++)
                {
                    var stage = stages.GetArrayElementAtIndex(s);
                    stage.FindPropertyRelative("_name").stringValue = d.Stages[s].Name;
                    stage.FindPropertyRelative("_seconds").floatValue = d.Stages[s].Seconds;
                    var costs = stage.FindPropertyRelative("_costs");
                    costs.arraySize = d.Stages[s].Costs.Length;
                    for (int c = 0; c < d.Stages[s].Costs.Length; c++)
                    {
                        var cost = costs.GetArrayElementAtIndex(c);
                        cost.FindPropertyRelative("_type").enumValueIndex = (int)d.Stages[s].Costs[c].type;
                        cost.FindPropertyRelative("_amount").intValue = d.Stages[s].Costs[c].amount;
                    }
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                result.Add(bp);
            }
            AssetDatabase.SaveAssets();
            return result.ToArray();
        }

        // 길이 1m(로컬 X) 판자 두 줄. 실제 길이는 ConstructionSite가 목책 사이 거리에 맞춰 늘입니다.
        private static GameObject CreatePlankPrefab()
        {
            var root = new GameObject("Construct_Plank");
            foreach (float h in PlankHeights)
            {
                var rail = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(ArtDir + "/FencePlank_01.fbx"), root.transform);
                rail.name = "Rail";
                rail.transform.localPosition = new Vector3(0f, h, 0f);
                Bounds bounds = RendererBounds(rail);
                var collider = root.AddComponent<BoxCollider>();
                collider.center = root.transform.InverseTransformPoint(bounds.center);
                collider.size = bounds.size;
            }
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/Construct_Plank.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static GameObject CreateStructurePrefab(Def d, out Bounds bounds)
        {
            var root = new GameObject("Construct_" + d.Id);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(d.ModelPath), root.transform);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;

            // 설치 검사는 피벗을 바닥 중심으로 보므로 모델의 수평 중심을 피벗에 맞춥니다.
            bounds = RendererBounds(model);
            if (model.GetComponentInChildren<Collider>() == null)
            {
                var collider = root.AddComponent<BoxCollider>();
                collider.center = root.transform.InverseTransformPoint(bounds.center);
                collider.size = bounds.size;
            }
            model.transform.localPosition = new Vector3(-bounds.center.x, 0f, -bounds.center.z);
            bounds = RendererBounds(model);

            if (d.CampfireLight)
            {
                var light = new GameObject("Campfire_Light").AddComponent<Light>();
                light.transform.SetParent(root.transform, false);
                light.transform.localPosition = new Vector3(0f, 0.6f, 0f);
                light.type = LightType.Point;
                light.color = new Color(1f, 0.55f, 0.2f);
                light.range = 8f;
                light.intensity = 4f;
                light.shadows = LightShadows.Soft;
            }
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/Construct_{d.Id}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static Bounds RendererBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        public static (Material valid, Material invalid, Material unfinished) CreatePreviewMaterials()
        {
            Directory.CreateDirectory(MatDir);
            return (
                Transparent("M_PlacementValid", new Color(0.35f, 0.95f, 0.55f, 0.42f)),
                Transparent("M_PlacementInvalid", new Color(1f, 0.25f, 0.2f, 0.42f)),
                Transparent("M_Unfinished", new Color(0.75f, 0.88f, 1f, 0.22f)));
        }

        private static Material Transparent(string name, Color color)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ---------------- Scene ----------------

        /// <param name="island">설치 표면으로 쓸 지면 루트. null이면 붙이지 않습니다(Terrain은 BuildSurface.Is가 알아서 지면으로 봅니다).</param>
        public static void SetupScene(GameObject island, GameObject player)
        {
            if (island != null) island.AddComponent<BuildSurface>();

            var blueprints = ModularConstructionSetup.CreateBlueprints();
            var mats = CreatePreviewMaterials();
            AssetDatabase.SaveAssets();

            var system = new GameObject("ConstructionSystem");

            var controller = system.AddComponent<ConstructionController>();
            ModularConstructionSetup.Assign(controller, blueprints);
            var cso = new SerializedObject(controller);
            cso.FindProperty("_resourcesBehaviour").objectReferenceValue = player.GetComponent<PlayerInventory>();
            cso.FindProperty("_validPreviewMaterial").objectReferenceValue = mats.valid;
            cso.FindProperty("_invalidPreviewMaterial").objectReferenceValue = mats.invalid;
            cso.FindProperty("_unfinishedMaterial").objectReferenceValue = mats.unfinished;
            cso.FindProperty("_revealShader").objectReferenceValue = Load<Shader>(ShaderPath);
            cso.ApplyModifiedPropertiesWithoutUndo();

            system.AddComponent<ConstructionHud>();
        }

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a == null) Debug.LogError("[ConstructionSetup] 에셋 없음: " + path);
            return a;
        }
    }
}
