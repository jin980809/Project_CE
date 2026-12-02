using ProjectCE.Features.Hunting;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectCE.Editor.Hunting
{
    // 섬(레벨) 없이 사냥 시스템만 확인하는 테스트 씬을 만든다.
    // 씬 파일을 텍스트로 만들면 GUID·참조가 깨지기 쉬워서(팀 규칙 3번) 에디터 스크립트로 만든다.
    // 메뉴: ProjectCE > Hunting > Build Test Scene. 만든 씬과 .meta는 Unity가 저장한 그대로 커밋한다.
    public static class HuntingTestSceneBuilder
    {
        const string ScenePath = "Assets/_Project/Scenes/Test/HuntingTest.unity";
        // IslandField와 같은 번호: 지면 28, 장애물(나무·바위) 29.
        const int GroundLayer = 28, ObstacleLayer = 29;

        [MenuItem("ProjectCE/Hunting/Build Test Scene")]
        static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) &&
                !EditorUtility.DisplayDialog("Hunting test scene", ScenePath + " 이(가) 이미 있습니다. 새로 만들까요?", "새로 만들기", "취소"))
                return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var sun = new GameObject("Afternoon sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1, .94f, .83f);
            sun.intensity = 1.16f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = new Quaternion(.38896418f, -.26709485f, .118918285f, .87362784f);

            var camera = new GameObject("Main Camera") { tag = "MainCamera" };
            camera.AddComponent<Camera>();
            camera.AddComponent<AudioListener>();
            camera.transform.SetPositionAndRotation(new Vector3(-9.3f, 15, -15.7f), Quaternion.Euler(40, 32, 0));

            // 지면: 60 x 60m 평면. 동물 랙돌(0번)과 허리띠(30번)는 이 레이어에 넣지 않는다.
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.layer = GroundLayer;
            ground.transform.localScale = new Vector3(6, 1, 6);
            ground.isStatic = true;

            var obstacles = new GameObject("Obstacles").transform;
            Rock(obstacles, new Vector3(6, 0, 4), new Vector3(1.6f, 1.1f, 1.3f), 20);
            Rock(obstacles, new Vector3(-7, 0, -3), new Vector3(2.2f, 1.4f, 1.6f), -35);
            Rock(obstacles, new Vector3(-2, 0, 9), new Vector3(1.2f, .8f, 1.2f), 60);

            // 다람쥐·새 나무 세 그루 (CritterTree). 가지는 보기용이라 충돌체가 없다(섬의 빈 가지와 같음).
            var trees = new GameObject("Critter trees").transform;
            Tree(trees, "Tree A", new Vector3(8, 0, -6));
            Tree(trees, "Tree B", new Vector3(-9, 0, 7));
            Tree(trees, "Tree C", new Vector3(12, 0, 9));

            var spots = new GameObject("Hunt spots").transform;
            Spot(spots, "Rats 1", HuntSpot.Kind.Rats, new Vector3(4, 0, -4), 3);
            Spot(spots, "Rats 2", HuntSpot.Kind.Rats, new Vector3(-6, 0, 3), 3);
            Spot(spots, "Rats 3", HuntSpot.Kind.Rats, new Vector3(2, 0, 12), 3);
            Spot(spots, "Rabbits", HuntSpot.Kind.Rabbits, Vector3.zero, 18);
            Spot(spots, "Campfire", HuntSpot.Kind.Campfire, new Vector3(-2.5f, 0, -3.5f), 0);
            // 첫 적대 동물. 시작 자리에서 17m쯤 떨어진 곳이라 바로 달려들지는 않는다.
            Spot(spots, "Boar", HuntSpot.Kind.Boar, new Vector3(12, 0, 12), 3);

            // 사냥 루트. IslandField가 Start에서 자식 Renderer 전부에 페인트 재질을 씌우므로,
            // 레벨 오브젝트(지면, 바위, 나무)는 여기 밑에 두지 않는다. 플레이어·토끼 모델은 Play할 때 비어 있는 자리에 채워진다.
            var root = new GameObject("Hunting").transform;
            var player = Child(root, "Survivor", new Vector3(0, 0, -1), 0, 1);
            var rabbits = new Transform[5];
            var rabbitSpots = new[] { new Vector3(1.5f, 0, 1.1f), new Vector3(-1.8f, 0, .8f), new Vector3(3.2f, 0, -.65f),
                                      new Vector3(-3.1f, 0, 2.1f), new Vector3(.5f, 0, 3.6f) };
            for (int i = 0; i < rabbits.Length; i++)
                rabbits[i] = Child(root, "Rabbit " + (i + 1), rabbitSpots[i], i * 73, 1.4f);

            var field = root.gameObject.AddComponent<IslandField>();
            var so = new SerializedObject(field);
            so.FindProperty("_landscape").objectReferenceValue = null; // 섬 없음: 섬 전용 처리는 모두 건너뛴다.
            so.FindProperty("_player").objectReferenceValue = player;
            so.FindProperty("_groundLayers").intValue = 1 << GroundLayer;
            so.FindProperty("_obstacleLayers").intValue = 1 << ObstacleLayer;
            var list = so.FindProperty("_rabbits");
            list.arraySize = rabbits.Length;
            for (int i = 0; i < rabbits.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = rabbits[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);
            Selection.activeTransform = root;
            Debug.Log("Hunting test scene saved: " + ScenePath);
        }

        static Transform Child(Transform parent, string name, Vector3 position, float yaw, float scale)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.SetLocalPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            t.localScale = Vector3.one * scale;
            return t;
        }

        static void Rock(Transform parent, Vector3 at, Vector3 size, float yaw)
        {
            var rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rock.name = "Rock";
            rock.layer = ObstacleLayer;
            rock.isStatic = true;
            rock.transform.SetParent(parent, false);
            rock.transform.SetLocalPositionAndRotation(at + Vector3.up * size.y * .5f, Quaternion.Euler(0, yaw, 0));
            rock.transform.localScale = size;
        }

        static void Tree(Transform parent, string name, Vector3 foot)
        {
            const float Height = 4.5f, Radius = .16f;
            var tree = new GameObject(name).transform;
            tree.SetParent(parent, false);
            tree.localPosition = foot;

            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.name = "Trunk";
            trunk.layer = ObstacleLayer;
            trunk.isStatic = true;
            trunk.transform.SetParent(tree, false);
            trunk.transform.localPosition = Vector3.up * Height * .5f;
            trunk.transform.localScale = new Vector3(Radius * 2, Height * .5f, Radius * 2);

            // 가지 셋: 줄기 축에서 시작해 바깥 위로 뻗고, 끝에 새 자리.
            var perches = new Transform[3];
            var starts = new Transform[3];
            for (int i = 0; i < 3; i++)
            {
                float up = 2.2f + i * .8f, angle = i * 130;
                var way = Quaternion.Euler(0, angle, 0) * new Vector3(0, .35f, 1).normalized;
                var start = new GameObject("Branch " + i).transform;
                start.SetParent(tree, false);
                start.localPosition = Vector3.up * up;
                var seat = new GameObject("Perch " + i).transform;
                seat.SetParent(tree, false);
                seat.localPosition = start.localPosition + way * 1.1f;
                perches[i] = seat;
                starts[i] = start;

                var limb = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                limb.name = "Limb " + i;
                Object.DestroyImmediate(limb.GetComponent<Collider>());
                limb.transform.SetParent(tree, false);
                limb.transform.SetLocalPositionAndRotation((start.localPosition + seat.localPosition) * .5f,
                    Quaternion.FromToRotation(Vector3.up, way));
                limb.transform.localScale = new Vector3(.07f, .55f, .07f);
            }

            var critterTree = tree.gameObject.AddComponent<CritterTree>();
            var so = new SerializedObject(critterTree);
            so.FindProperty("_height").floatValue = Height - .3f;
            so.FindProperty("_baseRadius").floatValue = Radius;
            so.FindProperty("_topRadius").floatValue = Radius * .7f;
            var perchList = so.FindProperty("_perches");
            var startList = so.FindProperty("_branchStarts");
            perchList.arraySize = startList.arraySize = 3;
            for (int i = 0; i < 3; i++)
            {
                perchList.GetArrayElementAtIndex(i).objectReferenceValue = perches[i];
                startList.GetArrayElementAtIndex(i).objectReferenceValue = starts[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Spot(Transform parent, string name, HuntSpot.Kind kind, Vector3 at, float radius)
        {
            var spot = new GameObject(name).AddComponent<HuntSpot>();
            spot.transform.SetParent(parent, false);
            spot.transform.localPosition = at;
            var so = new SerializedObject(spot);
            so.FindProperty("_kind").enumValueIndex = (int)kind;
            so.FindProperty("_radius").floatValue = radius;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
