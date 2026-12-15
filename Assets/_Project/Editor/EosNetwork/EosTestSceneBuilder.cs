using System.IO;
using Mirror;
using ProjectCE.Features.EosNetwork;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectCE.Editor
{
    /// <summary>
    /// EOS P2P 시험 씬을 만든다. 메뉴: ProjectCE/Network/Build EOS P2P Test Scene
    /// 게임 씬(LocalMulti)과 따로, EOS 연결 층만 PC 두 대로 시험한다. NetworkManager + EosTransport + 시험 화면만 있다.
    /// </summary>
    public static class EosTestSceneBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/Test/EosP2PTest.unity";

        [MenuItem("ProjectCE/Network/Build EOS P2P Test Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var go = new GameObject("Network");
            var transport = go.AddComponent<EosTransport>();
            var manager = go.AddComponent<NetworkManager>();
            var so = new SerializedObject(manager);
            so.FindProperty("transport").objectReferenceValue = transport;
            so.FindProperty("autoCreatePlayer").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
            go.AddComponent<EosTestPanel>();

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"[EOS] 시험 씬을 만들었습니다: {ScenePath}. PC 두 대에서 Play → 한 쪽 방 열기, 다른 쪽 주소 붙여넣고 접속.");
        }
    }
}
