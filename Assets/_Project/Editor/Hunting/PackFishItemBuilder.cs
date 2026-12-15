using System.IO;
using ProjectCE.Core;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor.Hunting
{
    // 인벤토리 날생선 모델(바닥에 떨어진 것·손에 든 것·제작 미리보기·모닥불 꼬치)을 Animal pack 농어로 바꾼다(preview/animal 12-15).
    // 팩 물고기는 뼈로 움직이는(Skinned) 모델인데 인벤토리 쪽 코드는 MeshFilter 상자로 방향을 찾으므로,
    // 기본 자세를 고정 메시로 구워 MeshFilter 프리팹을 만들고 ItemHeldModels의 Fish 항목에 넣는다.
    // 되돌리기: ItemHeldModels(Inventory/Art/Resources)의 Fish 항목 Prefab을 Inventory/Art/HeldItems/Prefabs/fish.prefab으로.
    public static class PackFishItemBuilder
    {
        const string Rig = "Assets/_Project/Features/Hunting/Resources/Hunting/Models/Pack/Perch/perch_fish_rig_exp.FBX";
        const string Material = "Assets/_Project/Features/Hunting/Resources/Hunting/Materials/Pack/PackPerch.mat";
        const string Folder = "Assets/_Project/Features/Hunting/Art/PackItems";
        const string MeshPath = Folder + "/PackFishItem.asset";
        const string PrefabPath = Folder + "/PackFishItem.prefab";
        // 원본 농어 길이 0.58m × Size ≈ 0.52m(바다에서 잡는 물고기 크기에 맞춤, 예전 fish.fbx는 약 0.35m).
        const float Size = .9f;
        // 인벤토리·사냥 코드가 모양 상자로 방향을 찾는 규칙에 맞춘다(ItemModelShape.Fish):
        // 원점에서 더 가까운 끝이 머리, 원점에서 더 튀어나온 쪽이 등. 그래서 몸 가운데에서 살짝 옮긴다.
        static readonly Vector3 Nudge = new Vector3(0, .02f, .03f);

        [MenuItem("ProjectCE/Hunting/Use Pack Fish As Inventory Fish")]
        public static void Build()
        {
            var rig = AssetDatabase.LoadAssetAtPath<GameObject>(Rig);
            var material = AssetDatabase.LoadAssetAtPath<Material>(Material);
            if (!rig || !material)
            {
                Debug.LogError("[PackFishItem] 농어 모델이나 머티리얼이 없어요: " + Rig);
                return;
            }
            var mesh = Bake(rig);
            Directory.CreateDirectory(Folder);
            var oldMesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            if (oldMesh)
            {
                EditorUtility.CopySerialized(mesh, oldMesh);
                Object.DestroyImmediate(mesh);
                mesh = oldMesh;
            }
            else AssetDatabase.CreateAsset(mesh, MeshPath);

            var go = new GameObject("PackFishItem", typeof(MeshFilter), typeof(MeshRenderer));
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
            Object.DestroyImmediate(go);

            if (!Assign(prefab)) return;
            AssetDatabase.SaveAssets();
            Debug.Log("[PackFishItem] 인벤토리 날생선 모델을 팩 농어로 바꿨어요: " + PrefabPath);
        }

        // 기본 자세의 스킨 메시를 모델 뿌리 기준 고정 메시로 굽는다. 몸 가운데를 원점으로 옮기고 Size를 곱한다.
        static Mesh Bake(GameObject rig)
        {
            var instance = Object.Instantiate(rig);
            try
            {
                var skin = instance.GetComponentInChildren<SkinnedMeshRenderer>();
                var baked = new Mesh();
                skin.BakeMesh(baked, true);
                var toRoot = instance.transform.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                var vertices = baked.vertices;
                var normals = baked.normals;
                var tangents = baked.tangents;
                var box = new Bounds(toRoot.MultiplyPoint3x4(vertices[0]), Vector3.zero);
                for (int i = 0; i < vertices.Length; i++)
                {
                    vertices[i] = toRoot.MultiplyPoint3x4(vertices[i]);
                    box.Encapsulate(vertices[i]);
                    if (i < normals.Length) normals[i] = toRoot.MultiplyVector(normals[i]).normalized;
                    if (i < tangents.Length)
                    {
                        var t = toRoot.MultiplyVector(tangents[i]).normalized;
                        tangents[i] = new Vector4(t.x, t.y, t.z, tangents[i].w);
                    }
                }
                for (int i = 0; i < vertices.Length; i++) vertices[i] = (vertices[i] - box.center) * Size + Nudge;
                var mesh = new Mesh { name = "PackFishItem" };
                mesh.indexFormat = baked.indexFormat;
                mesh.vertices = vertices;
                if (normals.Length == vertices.Length) mesh.normals = normals;
                if (tangents.Length == vertices.Length) mesh.tangents = tangents;
                mesh.uv = baked.uv;
                mesh.subMeshCount = baked.subMeshCount;
                for (int s = 0; s < baked.subMeshCount; s++) mesh.SetTriangles(baked.GetTriangles(s), s);
                mesh.RecalculateBounds();
                Object.DestroyImmediate(baked);
                return mesh;
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        // ItemHeldModels(Resources)의 Fish 항목 Prefab을 바꾼다. 항목이 없으면 바꾸지 않고 알린다.
        static bool Assign(GameObject prefab)
        {
            var models = Resources.Load<ScriptableObject>("ItemHeldModels");
            if (!models)
            {
                Debug.LogError("[PackFishItem] Resources/ItemHeldModels를 찾지 못했어요");
                return false;
            }
            var so = new SerializedObject(models);
            var entries = so.FindProperty("_entries");
            for (int i = 0; i < entries.arraySize; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("Item").intValue != (int)ResourceType.Fish) continue;
                entry.FindPropertyRelative("Prefab").objectReferenceValue = prefab;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(models);
                return true;
            }
            Debug.LogError("[PackFishItem] ItemHeldModels에 Fish 항목이 없어요");
            return false;
        }
    }
}
