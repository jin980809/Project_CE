using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor.Inventory
{
    /// <summary>
    /// HeldItems/Models에 새로 들어온 FBX로 프리팹을 만들고 ItemHeldModels에 등록한다.
    /// 프리팹·.asset을 텍스트로 고치면 GUID·참조가 깨지기 쉬워서 에디터에서 만든다(AGENTS.md 규칙).
    /// 이미 등록된 아이템은 손대지 않으므로 여러 번 눌러도 된다.
    /// </summary>
    public static class HeldItemModelSetup
    {
        private const string Root = "Assets/_Project/Features/Inventory/Art/";
        private const string Models = Root + "HeldItems/Models/";
        private const string Prefabs = Root + "HeldItems/Prefabs/";
        private const string DataPath = Root + "Resources/ItemHeldModels.asset";

        // 아이템 ↔ FBX 이름. 창·낚시대는 길어서 등에 멘다(HeldItemView 기본 자리와 같게).
        private static readonly (ResourceType item, string model, ItemHeldModels.StowPlace stow)[] Items =
        {
            (ResourceType.Spear, "stone_spear", ItemHeldModels.StowPlace.BackLeft),
            (ResourceType.Fish, "fish", ItemHeldModels.StowPlace.None),
            (ResourceType.RoastFish, "roast_fish", ItemHeldModels.StowPlace.None),
            (ResourceType.FishingRod, "fishing_rod", ItemHeldModels.StowPlace.BackRight),
            (ResourceType.LadderKit, "ladder_kit", ItemHeldModels.StowPlace.None),
            (ResourceType.Coconut, "coconut", ItemHeldModels.StowPlace.None),
            (ResourceType.CoconutFlesh, "coconut_flesh", ItemHeldModels.StowPlace.None),
            (ResourceType.CoconutShell, "coconut_shell", ItemHeldModels.StowPlace.None),
            (ResourceType.ShellSeaWater, "shell_sea_water", ItemHeldModels.StowPlace.None),
            (ResourceType.ShellPondWater, "shell_pond_water", ItemHeldModels.StowPlace.None),
            (ResourceType.ShellBoiledWater, "shell_boiled_water", ItemHeldModels.StowPlace.None),
            // 맑은 물이라 끓인 물 껍데기 모델을 같이 쓴다.
            (ResourceType.ShellPureWater, "shell_boiled_water", ItemHeldModels.StowPlace.None),
            (ResourceType.ShellMedicalSaline, "shell_boiled_water", ItemHeldModels.StowPlace.None),
        };

        [MenuItem("ProjectCE/Inventory/새 손 모델 등록 (창·물고기·낚시대·사다리·코코넛)")]
        public static void Run()
        {
            var data = AssetDatabase.LoadAssetAtPath<ItemHeldModels>(DataPath);
            if (data == null)
            {
                Debug.LogError($"[HeldItemModelSetup] {DataPath}를 찾지 못했습니다.");
                return;
            }

            var so = new SerializedObject(data);
            var entries = so.FindProperty("_entries");
            int added = 0;
            foreach (var (item, model, stow) in Items)
            {
                if (data.TryGet(item, out _)) continue;
                var prefab = MakePrefab(model);
                if (prefab == null) continue;

                int i = entries.arraySize;
                entries.InsertArrayElementAtIndex(i);
                var e = entries.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("Item").intValue = (int)item;
                e.FindPropertyRelative("Prefab").objectReferenceValue = prefab;
                e.FindPropertyRelative("Scale").floatValue = 1f;
                e.FindPropertyRelative("HeldHand").enumValueIndex = (int)ItemHeldModels.Hand.Right;
                // 기존 항목과 같은 기본 자리(손 뼈에서 조금 앞).
                e.FindPropertyRelative("HeldPosition").vector3Value = new Vector3(0, 0, .03f);
                e.FindPropertyRelative("HeldRotation").vector3Value = Vector3.zero;
                e.FindPropertyRelative("HandOffset").vector3Value = Vector3.zero;
                e.FindPropertyRelative("HandRotation").vector3Value = Vector3.zero;
                e.FindPropertyRelative("Stow").enumValueIndex = (int)stow;
                e.FindPropertyRelative("StowPosition").vector3Value = Vector3.zero;
                e.FindPropertyRelative("StowRotation").vector3Value = Vector3.zero;
                added++;
            }
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            Debug.Log($"[HeldItemModelSetup] {added}개 등록 완료.");
        }

        // 기존 프리팹과 같은 모양: 빈 루트(원점·회전 0) 아래에 FBX를 그대로 넣는다.
        private static GameObject MakePrefab(string model)
        {
            string prefabPath = Prefabs + model + ".prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (existing != null) return existing;

            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Models + model + ".fbx");
            if (fbx == null)
            {
                Debug.LogError($"[HeldItemModelSetup] {Models}{model}.fbx가 없습니다.");
                return null;
            }

            var root = new GameObject(model);
            try
            {
                var child = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform);
                child.name = model;
                return PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
