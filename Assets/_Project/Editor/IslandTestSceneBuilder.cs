using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectCE.Features.Player;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ProjectCE.Editor
{
    /// <summary>
    /// Blender에서 만든 캐릭터(리깅·애니메이션)와 섬 소품을 임포트 설정하고,
    /// 플레이어 테스트 프리팹과 섬 테스트 씬(Scenes/Test/IslandTest)을 만들어 줍니다.
    /// 씬·프리팹을 텍스트로 만지지 않고 에디터 API로 만들기 위한 스크립트입니다. 여러 번 실행해도 덮어쓰기만 합니다.
    /// </summary>
    public static class IslandTestSceneBuilder
    {
        private const string CharDir = "Assets/_Project/Features/Player/Art/Character";
        private const string CharFbx = CharDir + "/CastEmber_Male.fbx";
        private const string CharMatPath = CharDir + "/M_CastEmber_Male.mat";
        private const string ControllerPath = "Assets/_Project/Features/Player/Animations/Player_Test.controller";
        private const string PrefabPath = "Assets/_Project/Features/Player/Prefabs/Player_Test.prefab";
        private const string EnvDir = "Assets/_Project/Shared/Art/Environment/Island";
        private const string EnvMatDir = EnvDir + "/Materials";
        private const string ScenePath = "Assets/_Project/Scenes/Test/IslandTest.unity";
        private const string InputPath = "Assets/_Project/Settings/Input/InputSystem_Actions.inputactions";

        // 블렌드 트리 임계값 = 애니메이션 보폭에 맞춘 실제 이동 속도(m/s). PlayerMovement 기본값과 같게 둡니다.
        private const float WalkSpeed = 1.2f;
        private const float RunSpeed = 3.3f;

        [MenuItem("ProjectCE/Test/Build Island Test Scene")]
        public static void BuildAll()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            ConfigureCharacterTextures();
            var clips = ConfigureCharacterModel();
            var charMat = CreateCharacterMaterial();
            var envMats = CreateEnvironmentMaterials();
            ConfigureEnvironmentModels(envMats);
            ConstructionSetup.ConfigureModels(envMats);
            var controller = CreateAnimatorController(clips);
            var prefab = CreatePlayerPrefab(controller, charMat);
            BuildScene(prefab, envMats);
            Debug.Log("[IslandTestSceneBuilder] 완료: " + ScenePath);
        }

        // ---------------- Character ----------------

        private static void ConfigureCharacterTextures()
        {
            SetTexture(CharDir + "/CastEmber_Male_BaseColor.png", TextureImporterType.Default, true);
            SetTexture(CharDir + "/CastEmber_Male_Normal.png", TextureImporterType.NormalMap, false);
            SetTexture(CharDir + "/CastEmber_Male_MetallicSmoothness.png", TextureImporterType.Default, false);
            SetTexture(CharDir + "/CastEmber_Male_Occlusion.png", TextureImporterType.Default, false);
        }

        private static void SetTexture(string path, TextureImporterType type, bool srgb)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null) { Debug.LogError("텍스처 없음: " + path); return; }
            ti.textureType = type;
            ti.sRGBTexture = srgb;
            ti.maxTextureSize = 2048;
            ti.SaveAndReimport();
        }

        private static Dictionary<string, AnimationClip> ConfigureCharacterModel()
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(CharFbx);
            // Humanoid는 A포즈 기준 리타깃 과정에서 Blender 동작이 틀어져서, 키 그대로 재생하는 Generic을 씁니다.
            // (다른 캐릭터 애니메이션을 공유해야 할 때 Humanoid로 다시 검토)
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.motionNodeName = "";
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importAnimation = true;
            mi.importBlendShapes = false;
            mi.SaveAndReimport();

            // Blender 테이크 이름은 "Armature|Armature|Walk" 형태라서 마지막 이름만 클립 이름으로 씁니다.
            var clips = new List<ModelImporterClipAnimation>();
            foreach (var take in mi.importedTakeInfos)
            {
                string clipName = take.name.Split('|').Last();
                clips.Add(new ModelImporterClipAnimation
                {
                    name = clipName,
                    takeName = take.name,
                    firstFrame = take.startTime * take.sampleRate,
                    lastFrame = take.stopTime * take.sampleRate,
                    // 줍기는 한 번만 재생하고 Locomotion으로 돌아갑니다.
                    loopTime = clipName != "Pickup",
                    // 제자리 애니메이션이라 루트 이동·회전·높이는 포즈에 굽습니다(이동은 CharacterController가 담당).
                    lockRootRotation = true,
                    lockRootHeightY = true,
                    lockRootPositionXZ = true,
                    keepOriginalOrientation = true,
                    keepOriginalPositionY = true,
                    keepOriginalPositionXZ = true,
                });
            }
            mi.clipAnimations = clips.ToArray();
            mi.SaveAndReimport();

            var avatar = AssetDatabase.LoadAllAssetsAtPath(CharFbx).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isValid)
                Debug.LogWarning("[IslandTestSceneBuilder] 캐릭터 아바타가 올바르지 않습니다. FBX Rig 탭을 확인하세요.");

            return AssetDatabase.LoadAllAssetsAtPath(CharFbx).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__"))
                .ToDictionary(c => c.name, c => c);
        }

        private static Material CreateCharacterMaterial()
        {
            var mat = LoadOrCreateMaterial(CharMatPath);
            mat.SetTexture("_BaseMap", Load<Texture2D>(CharDir + "/CastEmber_Male_BaseColor.png"));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BumpMap", Load<Texture2D>(CharDir + "/CastEmber_Male_Normal.png"));
            mat.SetFloat("_BumpScale", 1f);
            mat.EnableKeyword("_NORMALMAP");
            // ORM 텍스처를 URP 형식(R=Metallic, A=Smoothness)으로 변환한 맵을 씁니다.
            mat.SetTexture("_MetallicGlossMap", Load<Texture2D>(CharDir + "/CastEmber_Male_MetallicSmoothness.png"));
            mat.SetFloat("_Smoothness", 1f);
            mat.SetFloat("_SmoothnessTextureChannel", 0f);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.SetTexture("_OcclusionMap", Load<Texture2D>(CharDir + "/CastEmber_Male_Occlusion.png"));
            mat.SetFloat("_OcclusionStrength", 1f);
            mat.EnableKeyword("_OCCLUSIONMAP");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static AnimatorController CreateAnimatorController(Dictionary<string, AnimationClip> clips)
        {
            AssetDatabase.DeleteAsset(ControllerPath);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            AddChild(tree, clips, "Idle", 0f);
            AddChild(tree, clips, "Walk", WalkSpeed);
            AddChild(tree, clips, "Run", RunSpeed);
            ConstructionSetup.AddActionStates(ctrl, clips);
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        private static void AddChild(BlendTree tree, Dictionary<string, AnimationClip> clips, string name, float threshold)
        {
            if (clips.TryGetValue(name, out var clip)) tree.AddChild(clip, threshold);
            else Debug.LogError("[IslandTestSceneBuilder] 클립 없음: " + name);
        }

        private static GameObject CreatePlayerPrefab(AnimatorController controller, Material charMat)
        {
            var root = new GameObject("Player_Test");
            var cc = root.AddComponent<CharacterController>();
            cc.height = 1.75f;
            cc.radius = 0.3f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.35f;
            cc.slopeLimit = 50f;

            var modelAsset = Load<GameObject>(CharFbx);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, root.transform);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;

            var animator = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                r.sharedMaterials = Enumerable.Repeat(charMat, r.sharedMaterials.Length).ToArray();

            // FBX 축 변환 결과와 상관없이 캐릭터가 +Z(앞)를 보게 맞춥니다.
            var bones = model.GetComponentsInChildren<Transform>();
            var foot = bones.FirstOrDefault(t => t.name == "LeftFoot");
            var toes = bones.FirstOrDefault(t => t.name == "LeftToeBase");
            if (foot != null && toes != null && root.transform.InverseTransformPoint(toes.position).z < root.transform.InverseTransformPoint(foot.position).z)
                model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * model.transform.localRotation;

            var move = root.AddComponent<PlayerMovement>();
            var so = new SerializedObject(move);
            so.FindProperty("_moveAction").objectReferenceValue = FindInputReference("Player/Move");
            so.FindProperty("_sprintAction").objectReferenceValue = FindInputReference("Player/Sprint");
            so.FindProperty("_animator").objectReferenceValue = animator;
            so.ApplyModifiedPropertiesWithoutUndo();
            ConstructionSetup.SetupPlayer(root, animator);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static Object FindInputReference(string name)
        {
            var obj = AssetDatabase.LoadAllAssetsAtPath(InputPath).FirstOrDefault(o => o != null && o.name == name);
            if (obj == null) Debug.LogError("[IslandTestSceneBuilder] Input Action을 찾지 못함: " + name);
            return obj;
        }

        // ---------------- Environment ----------------

        private static Dictionary<string, Material> CreateEnvironmentMaterials()
        {
            Directory.CreateDirectory(EnvMatDir);
            var defs = new (string name, Color color, float smooth)[]
            {
                ("M_Sand", new Color(0.86f, 0.76f, 0.55f), 0.1f),
                ("M_Grass", new Color(0.36f, 0.56f, 0.24f), 0.1f),
                ("M_Bark", new Color(0.42f, 0.29f, 0.18f), 0.1f),
                ("M_PalmLeaf", new Color(0.36f, 0.62f, 0.22f), 0.2f),
                ("M_Leaf", new Color(0.22f, 0.46f, 0.2f), 0.15f),
                ("M_Rock", new Color(0.52f, 0.51f, 0.49f), 0.15f),
                ("M_Log", new Color(0.32f, 0.2f, 0.12f), 0.1f),
                ("M_Wood", new Color(0.62f, 0.47f, 0.3f), 0.1f),
                ("M_Ash", new Color(0.14f, 0.13f, 0.12f), 0.05f),
                ("M_Rope", new Color(0.76f, 0.66f, 0.46f), 0.05f),
                ("M_Canvas", new Color(0.58f, 0.53f, 0.38f), 0.1f),
                ("M_CanvasDark", new Color(0.3f, 0.33f, 0.23f), 0.1f),
                ("M_Flame", new Color(1f, 0.55f, 0.15f), 0.0f),
            };
            var result = new Dictionary<string, Material>();
            foreach (var d in defs)
            {
                var m = LoadOrCreateMaterial($"{EnvMatDir}/{d.name}.mat");
                m.SetColor("_BaseColor", d.color);
                m.SetFloat("_Smoothness", d.smooth);
                m.SetFloat("_Metallic", 0f);
                // 잎은 얇은 한 장짜리 면이라 양면 렌더링
                if (d.name.Contains("Leaf") || d.name.StartsWith("M_Canvas")) { m.SetFloat("_Cull", 0f); m.doubleSidedGI = true; }
                if (d.name == "M_Flame")
                {
                    // 불꽃은 스스로 빛나 보이게 HDR 발광
                    m.SetColor("_EmissionColor", new Color(1f, 0.45f, 0.1f) * 3f);
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }
                EditorUtility.SetDirty(m);
                result[d.name] = m;
            }

            var water = LoadOrCreateMaterial($"{EnvMatDir}/M_Water.mat");
            water.SetColor("_BaseColor", new Color(0.12f, 0.45f, 0.55f, 0.72f));
            water.SetFloat("_Smoothness", 0.92f);
            water.SetFloat("_Surface", 1f);
            water.SetFloat("_Blend", 0f);
            water.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            water.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            water.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            water.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            water.SetFloat("_ZWrite", 0f);
            water.SetOverrideTag("RenderType", "Transparent");
            water.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            water.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(water);
            result["M_Water"] = water;
            AssetDatabase.SaveAssets();
            return result;
        }

        private static void ConfigureEnvironmentModels(Dictionary<string, Material> mats)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { EnvDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var mi = (ModelImporter)AssetImporter.GetAtPath(path);
                mi.animationType = ModelImporterAnimationType.None;
                mi.importAnimation = false;
                mi.importCameras = false;
                mi.importLights = false;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                // Blender(Z-up) → Unity(Y-up) 회전을 메시에 구워 루트 회전이 0이 되게 합니다.
                mi.bakeAxisConversion = true;
                string file = Path.GetFileNameWithoutExtension(path);
                // 지형·바위·모닥불은 메시 콜라이더, 나무는 씬에서 캡슐 콜라이더를 붙입니다.
                mi.addCollider = file.StartsWith("Island") || file.StartsWith("Rock") || file.StartsWith("Campfire")
                    || file.StartsWith("Fence") || file.StartsWith("Tent") || file.StartsWith("Building");
                foreach (var kv in mats)
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
                mi.SaveAndReimport();
            }
        }

        // ---------------- Scene ----------------

        private static void BuildScene(GameObject playerPrefab, Dictionary<string, Material> mats)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // 조명: 늦은 오후의 따뜻한 해 + 푸른 기운의 환경광 (모닥불 주황 vs 밤의 푸른 톤 방향)
            var sun = Object.FindFirstObjectByType<Light>();
            sun.name = "Sun";
            sun.transform.rotation = Quaternion.Euler(38f, -35f, 0f);
            sun.color = new Color(1f, 0.87f, 0.72f);
            sun.intensity = 1.4f;
            sun.shadows = LightShadows.Soft;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.5f, 0.6f, 0.78f);
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.45f, 0.5f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.2f, 0.17f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.006f;
            RenderSettings.fogColor = new Color(0.62f, 0.74f, 0.86f);

            var env = new GameObject("Environment").transform;
            var island = Spawn(EnvDir + "/Island_Ground.fbx", env, Vector3.zero, 0f, 1f);
            island.isStatic = true;
            CacheGround(island);

            var water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            water.name = "Water";
            water.transform.SetParent(env);
            water.transform.position = new Vector3(0f, 0.05f, 0f);
            water.transform.localScale = new Vector3(40f, 1f, 40f);
            Object.DestroyImmediate(water.GetComponent<Collider>());
            water.GetComponent<MeshRenderer>().sharedMaterial = mats["M_Water"];
            water.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            CreateBoundary(env, 25f);

            Physics.SyncTransforms();
            var rng = new System.Random(42);
            var props = new GameObject("Props").transform;
            props.SetParent(env);
            var campfirePos = new Vector3(2.5f, 0f, 2.5f);
            var buildingPos = new Vector3(5.5f, 0f, -5f);
            var tentPos = new Vector3(-2f, 0f, 5.5f);
            // (위치, 반경) — 플레이어가 직접 건설할 수 있도록 나무·바위 없이 비워 두는 캠프 영역.
            // 울타리·텐트·모닥불·건물은 미리 배치하지 않고 숫자키 건설로 만듭니다(ConstructionSetup).
            var occupied = new List<(Vector3 p, float r)>
            {
                (Vector3.zero, 1.5f), (campfirePos, 2f), (buildingPos, 5f), (tentPos, 2.5f),
            };

            // 해변(낮은 모래)에는 야자수, 안쪽 풀밭에는 활엽수·소나무
            Scatter(rng, props, occupied, new[] { "Tree_Palm_01", "Tree_Palm_02" }, 18, 12f, 24f, 0.25f, 1.1f, 2.5f, 0.85f, 1.2f, true);
            Scatter(rng, props, occupied, new[] { "Tree_Round_01" }, 9, 6f, 16f, 0.9f, 99f, 3.5f, 0.85f, 1.25f, true);
            Scatter(rng, props, occupied, new[] { "Tree_Pine_01" }, 7, 7f, 17f, 0.9f, 99f, 3.0f, 0.8f, 1.2f, true);
            Scatter(rng, props, occupied, new[] { "Rock_01", "Rock_02", "Rock_03" }, 24, 5f, 26f, -0.4f, 99f, 1.8f, 0.5f, 1.6f, false);
            Scatter(rng, props, occupied, new[] { "Bush_01" }, 18, 4f, 20f, 0.5f, 99f, 1.2f, 0.7f, 1.3f, false);
            // 재료 수급용: 풀밭의 작은 돌무더기, 해변의 천 꾸러미
            Scatter(rng, props, occupied, new[] { "StonePile_01" }, 12, 5f, 20f, 0.6f, 99f, 2.0f, 0.9f, 1.1f, false);
            Scatter(rng, props, occupied, new[] { "ClothBundle_01" }, 8, 14f, 26f, 0.25f, 1.1f, 2.5f, 0.9f, 1.1f, false);
            ConstructionSetup.SetupResourceNodes(props);

            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            player.transform.position = new Vector3(0f, GroundHeight(Vector3.zero) + 0.05f, 0f);
            player.transform.rotation = Quaternion.Euler(0f, 225f, 0f);

            var cam = Camera.main;
            cam.farClipPlane = 300f;
            cam.fieldOfView = 40f;
            var follow = cam.gameObject.AddComponent<QuarterViewCamera>();
            follow.Target = player.transform;
            follow.SnapToTarget();

            ConstructionSetup.SetupScene(island, player);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
        }

        private static void Scatter(System.Random rng, Transform parent, List<(Vector3 p, float r)> occupied, string[] names, int count,
            float minR, float maxR, float minY, float maxY, float spacing, float minScale, float maxScale, bool trunkCollider)
        {
            int placed = 0;
            for (int attempt = 0; attempt < count * 40 && placed < count; attempt++)
            {
                float a = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float r = Mathf.Lerp(minR, maxR, Mathf.Sqrt((float)rng.NextDouble()));
                var p = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                float y = GroundHeight(p);
                if (y < minY || y > maxY) continue;
                if (occupied.Any(o => new Vector2(o.p.x - p.x, o.p.z - p.z).magnitude < spacing + o.r)) continue;
                p.y = y - 0.05f;
                string n = names[rng.Next(names.Length)];
                float s = Mathf.Lerp(minScale, maxScale, (float)rng.NextDouble());
                var go = Spawn($"{EnvDir}/{n}.fbx", parent, p, (float)rng.NextDouble() * 360f, s);
                go.isStatic = true;
                if (trunkCollider)
                {
                    var col = go.AddComponent<CapsuleCollider>();
                    col.radius = 0.3f;
                    col.height = 4f;
                    col.center = new Vector3(0f, 2f, 0f);
                }
                occupied.Add((p, 0f));
                placed++;
            }
        }

        // 지형 삼각형(월드 좌표). 에디터 모드 물리 레이캐스트는 콜라이더 동기화가 불안정해서
        // 높이는 섬 메시를 직접 샘플링해서 구합니다.
        private static readonly List<Vector3> GroundTris = new List<Vector3>();

        private static void CacheGround(GameObject island)
        {
            GroundTris.Clear();
            foreach (var mf in island.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;
                var m = mf.transform.localToWorldMatrix;
                var verts = mesh.vertices;
                foreach (int index in mesh.triangles) GroundTris.Add(m.MultiplyPoint3x4(verts[index]));
            }
        }

        private static float GroundHeight(Vector3 p)
        {
            float best = -10f;
            for (int i = 0; i + 2 < GroundTris.Count; i += 3)
            {
                Vector3 a = GroundTris[i], b = GroundTris[i + 1], c = GroundTris[i + 2];
                if (p.x < Mathf.Min(a.x, b.x, c.x) || p.x > Mathf.Max(a.x, b.x, c.x)) continue;
                if (p.z < Mathf.Min(a.z, b.z, c.z) || p.z > Mathf.Max(a.z, b.z, c.z)) continue;
                float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(d) < 1e-6f) continue;
                float w1 = ((b.z - c.z) * (p.x - c.x) + (c.x - b.x) * (p.z - c.z)) / d;
                float w2 = ((c.z - a.z) * (p.x - c.x) + (a.x - c.x) * (p.z - c.z)) / d;
                float w3 = 1f - w1 - w2;
                if (w1 < -1e-4f || w2 < -1e-4f || w3 < -1e-4f) continue;
                best = Mathf.Max(best, w1 * a.y + w2 * b.y + w3 * c.y);
            }
            return best;
        }

        private static GameObject Spawn(string path, Transform parent, Vector3 pos, float yaw, float scale)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(path), parent);
            // FBX 루트에 남은 축 변환 회전·스케일을 덮어쓰지 않도록 곱해서 적용합니다.
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f) * go.transform.rotation);
            go.transform.localScale *= scale;
            Physics.SyncTransforms();
            return go;
        }

        private static void CreateBoundary(Transform parent, float radius)
        {
            // 바다로 걸어 나가지 않도록 섬 둘레에 보이지 않는 벽
            var root = new GameObject("Boundary").transform;
            root.SetParent(parent);
            const int segments = 36;
            float width = 2f * Mathf.PI * radius / segments + 0.5f;
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var wall = new GameObject("Wall_" + i).AddComponent<BoxCollider>();
                wall.transform.SetParent(root);
                wall.transform.position = new Vector3(Mathf.Cos(a) * radius, 2f, Mathf.Sin(a) * radius);
                wall.transform.rotation = Quaternion.LookRotation(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
                wall.size = new Vector3(width, 8f, 0.5f);
            }
        }

        // ---------------- Utils ----------------

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a == null) Debug.LogError("[IslandTestSceneBuilder] 에셋 없음: " + path);
            return a;
        }

        private static Material LoadOrCreateMaterial(string path)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }
    }
}
