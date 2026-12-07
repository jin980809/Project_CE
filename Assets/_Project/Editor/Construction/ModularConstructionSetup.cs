using System.IO;
using System.Linq;
using ProjectCE.Core;
using ProjectCE.Features.Construction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectCE.Editor
{
    public static class ModularConstructionSetup
    {
        private const string PrefabRoot = "Assets/_Project/Features/Construction/Prefabs/Modular";
        private const string PathRoot = "Assets/_Project/Data/Construction/Modular";
        private const string MaterialPath = "Assets/_Project/Features/Construction/Art/Materials/ModularWood.mat";
        private const float PlatformHeight = .3f;
        private const float WallDepth = ConstructionSnap.WallDepth;
        private const float WallWidth = ConstructionSnap.Tile;
        private const float RoofPitch = 25f;
        private const float RoofThickness = .18f;
        private static readonly float RoofRise = ConstructionSnap.Tile * Mathf.Tan(RoofPitch * Mathf.Deg2Rad);
        private const float StairWidth = 1.1f;
        private const float StairRun = ConstructionSnap.Tile - WallDepth - .06f;
        private const float StairRise = ConstructionSnap.WallHeight;

        [MenuItem("ProjectCE/Test/Enable Modular Construction")]
        public static void EnableInTestScene()
        {
            var scene = EditorSceneManager.GetActiveScene();
            var controller = Object.FindFirstObjectByType<ConstructionController>();
            if ((scene.name != "SurvivalTest" && scene.name != "WorldGenTest") ||
                controller == null || controller.gameObject.scene != scene || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("편집 모드에서 ConstructionSystem이 있는 SurvivalTest 또는 WorldGenTest를 여세요.");
                return;
            }
            Undo.RecordObject(controller, "Enable Modular Construction");
            Assign(controller, CreateBlueprints());
            EditorSceneManager.MarkSceneDirty(scene);
        }

        internal static void Assign(ConstructionController controller, ConstructionBlueprint[] blueprints)
        {
            var serialized = new SerializedObject(controller);
            var array = serialized.FindProperty("_blueprints");
            array.arraySize = blueprints.Length;
            for (int i = 0; i < blueprints.Length; i++)
                array.GetArrayElementAtIndex(i).objectReferenceValue = blueprints[i];
            var plank = blueprints.FirstOrDefault(blueprint => blueprint.IsPlank);
            var fences = controller.GetComponent<FenceConnections>();
            if (plank != null)
            {
                if (fences == null) fences = Undo.AddComponent<FenceConnections>(controller.gameObject);
                var fenceSetup = new SerializedObject(fences);
                fenceSetup.FindProperty("_guidePrefab").objectReferenceValue = plank.CompletedPrefab;
                fenceSetup.ApplyModifiedProperties();
            }
            serialized.FindProperty("_fences").objectReferenceValue = fences;
            serialized.ApplyModifiedProperties();
        }

        internal static ConstructionBlueprint[] CreateBlueprints()
        {
            Directory.CreateDirectory(PathRoot);
            Directory.CreateDirectory(PrefabRoot);
            AssetDatabase.Refresh();
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(.48f, .31f, .19f) };
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            var result = new[]
            {
                Create(ConstructionPiece.Foundation, "토대", new Vector2(3, 3), PlatformHeight, 6, material),
                Create(ConstructionPiece.Wall, "벽", new Vector2(WallWidth, WallDepth), ConstructionSnap.WallHeight, 4, material),
                Create(ConstructionPiece.Doorway, "문틀", new Vector2(WallWidth, WallDepth), ConstructionSnap.WallHeight, 4, material),
                Create(ConstructionPiece.Floor, "바닥·천장", new Vector2(3, 3), PlatformHeight, 5, material),
                Create(ConstructionPiece.Stairs, "계단", new Vector2(StairWidth, StairRun), StairRise, 6, material),
                Create(ConstructionPiece.Roof, "경사 지붕", new Vector2(3, 3), RoofRise + RoofThickness, 5, material),
                Create(ConstructionPiece.WindowWall, "창문 벽", new Vector2(WallWidth, WallDepth), ConstructionSnap.WallHeight, 4, material)
            };
            var camp = ConstructionSetup.CreateBlueprints(out _, includeHut: false);
            AssetDatabase.SaveAssets();
            return result.Concat(camp.OrderBy(item => item.IsPlank ? 3 : item.IsFencePost ? 2 : item.DisplayName == "텐트" ? 0 : 1)).ToArray();
        }

        private static ConstructionBlueprint Create(ConstructionPiece piece, string label, Vector2 footprint, float height, int wood, Material material)
        {
            string prefabPath = $"{PrefabRoot}/{piece}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null || ConstructionSnap.IsWall(piece) || piece == ConstructionPiece.Stairs)
            {
                var root = new GameObject(piece.ToString());
                try
                {
                    var stage = new GameObject("Stage_1").transform;
                    stage.SetParent(root.transform, false);
                    if (piece == ConstructionPiece.Doorway)
                    {
                        float post = (WallWidth - 1.3f) / 2f;
                        for (int side = -1; side <= 1; side += 2)
                            Block(stage, material, new Vector3(side * (1.3f + post) / 2f, height / 2f, 0), new Vector3(post, height, WallDepth));
                        Block(stage, material, new Vector3(0, height - .19f, 0), new Vector3(1.3f, .38f, WallDepth));
                    }
                    else if (piece == ConstructionPiece.WindowWall)
                    {
                        const float openingWidth = 1.35f;
                        const float sillHeight = .95f;
                        const float openingTop = 1.83f;
                        float sideWidth = (WallWidth - openingWidth) * .5f;
                        for (int side = -1; side <= 1; side += 2)
                            Block(stage, material, new Vector3(side * (openingWidth + sideWidth) * .5f, height * .5f, 0f),
                                new Vector3(sideWidth, height, WallDepth));
                        Block(stage, material, Vector3.up * (sillHeight * .5f), new Vector3(openingWidth, sillHeight, WallDepth));
                        Block(stage, material, Vector3.up * ((openingTop + height) * .5f),
                            new Vector3(openingWidth, height - openingTop, WallDepth));
                    }
                    else if (piece == ConstructionPiece.Stairs)
                    {
                        // 보이는 계단은 발판으로 만들고, 이동 충돌면은 연속 경사로를 씁니다.
                        const int steps = 14;
                        const float run = StairRun;
                        for (int i = 0; i < steps; i++)
                            Block(stage, material, new Vector3(0, height * (i + 1) / steps - .08f, -run / 2f + run * (i + .5f) / steps),
                                new Vector3(StairWidth, .16f, run / steps), false);
                        var ramp = new GameObject("RampCollider").transform;
                        ramp.SetParent(root.transform, false);
                        // 충돌면은 층 바닥 경계까지 이어 발판 끝의 여백에 발이 빠지지 않게 합니다.
                        float landingRun = ConstructionSnap.Tile;
                        ramp.localRotation = Quaternion.Euler(-Mathf.Atan2(height, landingRun) * Mathf.Rad2Deg, 0, 0);
                        const float thickness = .035f;
                        ramp.localPosition = Vector3.up * (height / 2f) - ramp.localRotation * Vector3.up * (thickness / 2f);
                        ramp.gameObject.AddComponent<BoxCollider>().size = new Vector3(StairWidth, thickness, new Vector2(landingRun, height).magnitude);
                    }
                    else if (piece == ConstructionPiece.Roof)
                    {
                        var panel = Block(stage, material, Vector3.up * ((RoofRise + RoofThickness) * .5f),
                            new Vector3(ConstructionSnap.Tile, RoofThickness, ConstructionSnap.Tile / Mathf.Cos(RoofPitch * Mathf.Deg2Rad)));
                        panel.localRotation = Quaternion.Euler(-RoofPitch, 0f, 0f);
                    }
                    else
                        Block(stage, material, Vector3.up * (height / 2f), new Vector3(footprint.x, height, footprint.y));
                    prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                }
                finally { Object.DestroyImmediate(root); }
            }

            string path = $"{PathRoot}/{piece}.asset";
            var blueprint = AssetDatabase.LoadAssetAtPath<ConstructionBlueprint>(path);
            bool isNew = blueprint == null;
            if (isNew) blueprint = ScriptableObject.CreateInstance<ConstructionBlueprint>();
            var so = new SerializedObject(blueprint);
            so.FindProperty("_piece").enumValueIndex = (int)piece;
            so.FindProperty("_displayName").stringValue = label;
            so.FindProperty("_completedPrefab").objectReferenceValue = prefab;
            so.FindProperty("_footprint").vector2Value = footprint;
            so.FindProperty("_height").floatValue = height;
            var stages = so.FindProperty("_stages");
            stages.arraySize = 1;
            var stageData = stages.GetArrayElementAtIndex(0);
            stageData.FindPropertyRelative("_name").stringValue = "조립";
            stageData.FindPropertyRelative("_seconds").floatValue = 2.5f;
            var costs = stageData.FindPropertyRelative("_costs");
            costs.arraySize = 1;
            var cost = costs.GetArrayElementAtIndex(0);
            cost.FindPropertyRelative("_type").enumValueIndex = (int)ResourceType.Wood;
            cost.FindPropertyRelative("_amount").intValue = wood;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (isNew) AssetDatabase.CreateAsset(blueprint, path);
            return blueprint;
        }

        private static Transform Block(Transform parent, Material material, Vector3 position, Vector3 size, bool solid = true)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.transform.SetParent(parent, false);
            block.transform.localPosition = position;
            block.transform.localScale = size;
            block.GetComponent<Renderer>().sharedMaterial = material;
            if (!solid) Object.DestroyImmediate(block.GetComponent<BoxCollider>());
            return block.transform;
        }
    }
}
