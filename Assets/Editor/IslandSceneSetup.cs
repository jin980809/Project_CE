using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class IslandSceneSetup
{
    const string ScenePath = "Assets/Scenes/Island.unity";
    static IslandSceneSetup()
    {
        EditorSceneManager.sceneOpened += (scene, mode) => { if (scene.path == ScenePath) Queue(); };
        Queue();
    }
    static void Queue() => EditorApplication.delayCall += Populate;

    static void Populate()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { Queue(); return; }
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scene = SceneManager.GetActiveScene();
        if (string.IsNullOrEmpty(scene.path) && !scene.isDirty)
            scene = EditorSceneManager.OpenScene(ScenePath);
        if (scene.path != ScenePath) return;
        var field = Object.FindFirstObjectByType<IslandField>();
        if (!field || field.landscape.childCount != 0) return;
        Insert(field.landscape, "Island");
        Insert(field.player, "Survivor");
        foreach (var rabbit in field.rabbits) Insert(rabbit, "FieldRabbit");
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        if (SceneView.lastActiveSceneView)
            SceneView.lastActiveSceneView.LookAt(Vector3.zero, Quaternion.Euler(30,32,0), 14);
    }
    static void Insert(Transform parent, string name)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Models/" + name + ".fbx");
        if (!asset) throw new System.InvalidOperationException("Missing model " + name);
        PrefabUtility.InstantiatePrefab(asset, parent);
    }
}
