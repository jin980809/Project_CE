using System.Collections.Generic;
using System.Linq;
using ProjectCE.Features.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectCE.Editor
{
    /// <summary>
    /// 새 플레이어 모델(Tripo, Mixamo 뼈대)을 휴머노이드로 설정하고 애니메이션을 눌러 보는 테스트 씬(Scenes/Test/PlayerModelTest)을 만든다.
    /// - 임포트 설정(.meta)은 텍스트로 고치지 않고 여기서 ModelImporter로 바꾼다(팀 규칙 3번).
    /// - 게임 속 생존자(Hunting/Survivor)는 건드리지 않는다. Archer·Belt 등이 그 모델의 뼈 이름에 묶여 있어서다.
    /// 다시 실행해도 같은 결과가 나온다(설정·재질은 덮어쓰고 씬은 새로 만든다).
    /// </summary>
    public static class PlayerModelTestSceneBuilder
    {
        private const string ArtRoot = "Assets/_Project/Features/Player/Art/Character";
        private const string ModelPath = "Assets/_Project/Features/Player/Resources/Player/Survivor_Male.fbx";
        private const string MaterialPath = "Assets/_Project/Features/Player/Resources/Player/Survivor_Male.mat";
        private const string BaseColorPath = ArtRoot + "/Textures/Survivor_Male_BaseColor.jpg";
        private const string NormalPath = ArtRoot + "/Textures/Survivor_Male_Normal.jpg";
        private const string MetallicSmoothnessPath = ArtRoot + "/Textures/Survivor_Male_MetallicSmoothness.png";
        private const string ConvertedClipFolder = "Assets/_Project/Features/Player/Resources/Player/Animations";
        private const string ScenePath = "Assets/_Project/Scenes/Test/PlayerModelTest.unity";

        // Tripo는 키 1m로 내보낸다. 지금 플레이어 모델 키(1.75m)에 맞춰 임포트 배율을 정한다.
        private const float TargetHeight = 1.75f;

        [MenuItem("ProjectCE/Test/Build Player Model Test Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            if (!ConfigureModel())
            {
                return;
            }

            Material material = CreateMaterial();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(3f, 1f, 3f);

            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                renderer.sharedMaterials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();
            }

            Animator animator = model.GetComponent<Animator>();
            if (animator == null)
            {
                animator = model.AddComponent<Animator>();
            }

            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            List<AnimationClip> clips = CollectClips();
            var previewer = model.AddComponent<AnimationPreviewer>();
            var so = new SerializedObject(previewer);
            SerializedProperty list = so.FindProperty("_clips");
            list.arraySize = clips.Count;
            for (int i = 0; i < clips.Count; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
            }

            so.ApplyModifiedPropertiesWithoutUndo();

            PlaceCamera(animator);
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"[PlayerModelTest] 씬 생성 완료: {ScenePath} (클립 {clips.Count}개). Play를 누르고 왼쪽 목록에서 클립을 고르세요.");
        }

        private static bool ConfigureModel()
        {
            if (!(AssetImporter.GetAtPath(ModelPath) is ModelImporter importer))
            {
                Debug.LogError("[PlayerModelTest] 모델을 찾지 못했습니다: " + ModelPath);
                return false;
            }

            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = true;
            importer.clipAnimations = importer.defaultClipAnimations.Select(c =>
            {
                // "Armature|walk" → "Walk"
                string take = c.takeName.Contains("|") ? c.takeName.Substring(c.takeName.LastIndexOf('|') + 1) : c.takeName;
                c.name = take.Length > 0 ? char.ToUpperInvariant(take[0]) + take.Substring(1) : take;
                c.loopTime = true;
                c.lockRootRotation = true;
                c.lockRootHeightY = true;
                c.lockRootPositionXZ = true;
                c.keepOriginalOrientation = true;
                c.keepOriginalPositionY = true;
                c.keepOriginalPositionXZ = true;
                return c;
            }).ToArray();
            importer.SaveAndReimport();

            float height = MeasureHeight();
            if (height <= 0.01f)
            {
                Debug.LogError("[PlayerModelTest] 모델 높이를 재지 못했습니다.");
                return false;
            }

            if (Mathf.Abs(height - TargetHeight) > 0.02f)
            {
                importer.globalScale *= TargetHeight / height;
                importer.SaveAndReimport();
            }

            EnforceTPose(importer);

            Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isHuman || !avatar.isValid)
            {
                Debug.LogError("[PlayerModelTest] 휴머노이드 아바타가 만들어지지 않았습니다. 모델 Inspector의 Rig 탭 → Configure에서 뼈 매핑을 확인하세요.");
                return false;
            }

            Debug.Log($"[PlayerModelTest] 휴머노이드 설정 완료 (임포트 배율 {importer.globalScale:0.###}, 키 {MeasureHeight():0.00}m)");
            return true;
        }

        /// <summary>메시 정점으로 키를 잰다. 뼈가 아니라 머리카락 끝까지가 키다.</summary>
        private static float MeasureHeight()
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));
            try
            {
                float min = float.MaxValue, max = float.MinValue;
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (smr.sharedMesh == null)
                    {
                        continue;
                    }

                    Matrix4x4 m = smr.transform.localToWorldMatrix;
                    foreach (Vector3 v in smr.sharedMesh.vertices)
                    {
                        float y = m.MultiplyPoint3x4(v).y;
                        min = Mathf.Min(min, y);
                        max = Mathf.Max(max, y);
                    }
                }

                return max > min ? max - min : 0f;
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>
        /// Tripo 모델은 A자 자세로 나온다. 아바타의 기준 자세를 T자로 바꿔 두어야 다른 모델의 클립(Manny 변환 클립 등)에서 팔이 맞는다.
        /// 모델 Inspector의 Configure → Pose → Enforce T-Pose와 같은 일을 한다.
        /// </summary>
        private static void EnforceTPose(ModelImporter importer)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));
            try
            {
                Animator animator = go.GetComponent<Animator>();
                if (animator == null || !animator.isHuman)
                {
                    return;
                }

                var bones = new Dictionary<HumanBodyBones, Transform>();
                for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
                {
                    Transform t = animator.GetBoneTransform((HumanBodyBones)i);
                    if (t != null)
                    {
                        bones[(HumanBodyBones)i] = t;
                    }
                }

                HumanoidTPose.Enforce(bones);

                var byName = new Dictionary<string, Transform>();
                foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
                {
                    if (!byName.ContainsKey(t.name))
                    {
                        byName.Add(t.name, t);
                    }
                }

                HumanDescription description = importer.humanDescription;
                SkeletonBone[] skeleton = description.skeleton;
                for (int i = 0; i < skeleton.Length; i++)
                {
                    if (byName.TryGetValue(skeleton[i].name, out Transform t) && t != go.transform)
                    {
                        skeleton[i].position = t.localPosition;
                        skeleton[i].rotation = t.localRotation;
                    }
                }

                description.skeleton = skeleton;
                importer.humanDescription = description;
                importer.SaveAndReimport();
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private static Material CreateMaterial()
        {
            SetTextureType(NormalPath, TextureImporterType.NormalMap, false);
            SetTextureType(MetallicSmoothnessPath, TextureImporterType.Default, false);
            SetTextureType(BaseColorPath, TextureImporterType.Default, true);

            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            bool created = material == null;
            if (created)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Survivor_Male" };
            }

            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(BaseColorPath));
            material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(NormalPath));
            material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(MetallicSmoothnessPath));
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            material.SetFloat("_Smoothness", 1f); // 맵의 알파(1 - 거칠기)를 그대로 쓴다
            material.SetFloat("_SmoothnessTextureChannel", 0f);

            if (created)
            {
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            else
            {
                EditorUtility.SetDirty(material);
            }

            AssetDatabase.SaveAssets();
            return material;
        }

        private static void SetTextureType(string path, TextureImporterType type, bool srgb)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer))
            {
                Debug.LogWarning("[PlayerModelTest] 텍스처를 찾지 못했습니다: " + path);
                return;
            }

            if (importer.textureType == type && importer.sRGBTexture == srgb)
            {
                return;
            }

            importer.textureType = type;
            importer.sRGBTexture = srgb;
            importer.SaveAndReimport();
        }

        /// <summary>모델에 들어 있는 클립(Idle·Walk·Run·Swim) + Manny 변환 도구로 만든 클립.</summary>
        private static List<AnimationClip> CollectClips()
        {
            var clips = AssetDatabase.LoadAllAssetsAtPath(ModelPath)
                .OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__"))
                .OrderBy(c => c.name)
                .ToList();

            if (AssetDatabase.IsValidFolder(ConvertedClipFolder))
            {
                clips.AddRange(AssetDatabase.FindAssets("t:AnimationClip", new[] { ConvertedClipFolder })
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .OrderBy(p => p)
                    .Select(AssetDatabase.LoadAssetAtPath<AnimationClip>)
                    .Where(c => c != null && c.humanMotion));
            }

            return clips;
        }

        /// <summary>발끝 방향을 정면으로 보고 비스듬한 앞쪽에 카메라를 둔다. 정면이 +Z가 아니면 알려 준다(팀 규칙: 정면 +Z).</summary>
        private static void PlaceCamera(Animator animator)
        {
            Vector3 forward = Vector3.forward;
            Transform foot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            Transform toes = animator.GetBoneTransform(HumanBodyBones.LeftToes);
            if (foot != null && toes != null)
            {
                Vector3 f = Vector3.ProjectOnPlane(toes.position - foot.position, Vector3.up);
                if (f.sqrMagnitude > 1e-6f)
                {
                    forward = f.normalized;
                }
            }

            if (Vector3.Angle(forward, Vector3.forward) > 30f)
            {
                Debug.LogWarning($"[PlayerModelTest] 모델 정면이 +Z가 아닙니다(정면 방향 {forward}). 게임에 넣기 전에 방향을 맞춰야 합니다.");
            }

            Camera camera = Camera.main;
            if (camera == null)
            {
                return;
            }

            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 target = new Vector3(0f, TargetHeight * 0.55f, 0f);
            camera.transform.position = target + forward * 3.2f + right * 1.2f + Vector3.up * 0.3f;
            camera.transform.LookAt(target);
        }
    }
}
