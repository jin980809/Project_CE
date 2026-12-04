using ProjectCE.Features.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectCE.Editor
{
    // 탑뷰 조작을 바로 해 볼 수 있는 테스트 씬을 만든다.
    // 씬 파일을 텍스트로 만들지 않고 에디터에서 생성해야 GUID·참조가 깨지지 않는다.
    public static class TopViewTestSceneBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/Test/TopViewTest.unity";

        [MenuItem("ProjectCE/Test/Build TopView Test Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.47f, 0.5f);

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(10f, 1f, 10f); // 100m x 100m
            Paint(ground, new Color(0.36f, 0.45f, 0.32f));

            // 방향과 속도를 눈으로 확인할 기준 상자들.
            var markers = new GameObject("Markers").transform;
            for (int x = -4; x <= 4; x++)
            for (int z = -4; z <= 4; z++)
            {
                if (x == 0 && z == 0) continue;
                if ((x + z) % 2 != 0) continue;
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.name = $"Marker_{x}_{z}";
                box.transform.SetParent(markers);
                box.transform.position = new Vector3(x * 10f, 0.5f, z * 10f);
                Paint(box, z > 0 ? new Color(0.75f, 0.55f, 0.35f) : new Color(0.45f, 0.5f, 0.7f));
            }

            var player = BuildPlayer();

            var cam = new GameObject("Main Camera");
            cam.tag = "MainCamera";
            cam.AddComponent<Camera>().fieldOfView = 50f;
            cam.AddComponent<AudioListener>();
            cam.AddComponent<TopViewCamera>().SetTarget(player);

            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"탑뷰 테스트 씬을 만들었습니다: {ScenePath}");
        }

        private static TopViewMover BuildPlayer()
        {
            var player = new GameObject("Player");
            player.transform.position = new Vector3(0f, 0.05f, 0f);

            var controller = player.AddComponent<CharacterController>();
            controller.height = 1.8f;
            controller.radius = 0.35f;
            controller.center = new Vector3(0f, 0.9f, 0f);

            // 몸(캡슐)과 앞쪽 표시(코). 탑뷰에서 몸이 어디를 보는지 바로 보이게 한다.
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(player.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f);
            Paint(body, new Color(0.9f, 0.85f, 0.75f));

            var nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
            nose.name = "Nose";
            Object.DestroyImmediate(nose.GetComponent<Collider>());
            nose.transform.SetParent(player.transform, false);
            nose.transform.localPosition = new Vector3(0f, 1.3f, 0.4f);
            nose.transform.localScale = new Vector3(0.2f, 0.2f, 0.4f);
            Paint(nose, new Color(0.85f, 0.25f, 0.2f));

            return player.AddComponent<TopViewMover>();
        }

        private static void Paint(GameObject go, Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return;
            var mat = new Material(shader) { color = color };
            go.GetComponent<Renderer>().sharedMaterial = mat;
        }
    }
}
