using System.IO;
using ProjectCE.Features.Outgame;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectCE.Editor
{
    // 아웃게임 씬을 만든다. 메뉴: ProjectCE/Outgame/Build Outgame Scene
    // 씬 파일을 텍스트로 만들지 않고 에디터에서 생성해야 GUID·참조가 깨지지 않는다.
    // 지금은 흐름 관리자 + 임시 화면(IMGUI)뿐이다. 진짜 화면은 UX 기획이 나오면 이 씬에 붙인다.
    public static class OutgameSceneBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/Main/Outgame.unity";

        [MenuItem("ProjectCE/Outgame/Build Outgame Scene")]
        public static void Build()
        {
            if (File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("아웃게임 씬", $"{ScenePath}가 이미 있습니다. 새로 만들어 덮어쓸까요?", "덮어쓰기", "취소"))
            {
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 카메라가 없으면 Game 창에 "No cameras rendering"이 겹쳐 보인다. 배경만 칠한다.
            var cam = new GameObject("Main Camera");
            cam.tag = "MainCamera";
            var camera = cam.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.12f, 0.13f, 0.16f);
            cam.AddComponent<AudioListener>();

            var outgame = new GameObject("Outgame");
            outgame.AddComponent<OutgameFlow>();
            outgame.AddComponent<OutgameDebugView>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"아웃게임 씬을 만들었습니다: {ScenePath} (Build Settings에는 넣지 않았습니다)");
        }
    }
}
