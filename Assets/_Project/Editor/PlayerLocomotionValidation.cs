using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectCE.Editor
{
    /// <summary>FBX 교체 후 클립·프리팹 연결, 루프와 실제 스킨 변형을 확인합니다.</summary>
    public static class PlayerLocomotionValidation
    {
        private const string ModelPath = "Assets/_Project/Features/Player/Art/Character/CastEmber_Male.fbx";
        private const string PrefabPath = "Assets/_Project/Features/Player/Prefabs/Player_Test.prefab";
        private const string ControllerPath = "Assets/_Project/Features/Player/Animations/Player_Test.controller";
        private static string OutputDirectory => Path.GetFullPath(Path.Combine(Application.dataPath, "../ArtSource/Character"));
        private static string RequestPath => Path.Combine(OutputDirectory, "locomotion-validation.request");

        [InitializeOnLoadMethod]
        private static void ValidateRequestedImport()
        {
            // 작업 도구가 명시적으로 요청한 경우에만 실행합니다.
            if (File.Exists(RequestPath)) EditorApplication.delayCall += RunRequestedValidation;
        }

        private static void RunRequestedValidation()
        {
            if (!File.Exists(RequestPath)) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorApplication.delayCall += RunRequestedValidation;
                return;
            }
            File.Delete(RequestPath);
            Validate();
        }

        [MenuItem("ProjectCE/Test/Validate Player Locomotion")]
        public static void Validate()
        {
            var report = new StringBuilder();
            Scene preview = default;
            GameObject instance = null;
            try
            {
                AssetDatabase.ImportAsset(ModelPath, ImportAssetOptions.ForceSynchronousImport);
                var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
                Require(importer.animationType == ModelImporterAnimationType.Generic, "Generic 리그");
                var clips = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>()
                    .Where(c => !c.name.StartsWith("__preview__")).ToDictionary(c => c.name);
                var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
                Require(controller != null, "Animator Controller 참조");
                var state = controller.layers[0].stateMachine.states.First(s => s.state.name == "Locomotion").state;
                var tree = state.motion as BlendTree;
                Require(tree != null && tree.blendParameter == "Speed", "Speed 블렌드 트리");
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                Require(prefab != null, "플레이어 프리팹");
                preview = EditorSceneManager.NewPreviewScene();
                instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, preview);
                var animator = instance.GetComponentInChildren<Animator>();
                Require(animator != null && animator.runtimeAnimatorController == controller, "프리팹 Animator 연결");
                Require(!animator.applyRootMotion, "제자리 이동 설정");
                var transforms = animator.GetComponentsInChildren<Transform>();
                var renderers = animator.GetComponentsInChildren<SkinnedMeshRenderer>();
                Require(renderers.Length > 0 && renderers.All(r => r.sharedMesh != null && r.sharedMaterials.All(m => m != null)), "메시·머티리얼 참조");
                animator.enabled = false;

                foreach (string name in new[] { "Idle", "Walk", "Run" })
                {
                    Require(clips.TryGetValue(name, out var clip), name + " 클립");
                    Require(clip.isLooping, name + " 루프 설정");
                    float expectedFrames = name == "Idle" ? 120f : name == "Walk" ? 32f : 22f;
                    Require(Mathf.Abs(clip.length * 30f - expectedFrames) < .1f, name + " 프레임 범위");
                    var child = tree.children.Single(c => c.motion == clip);
                    float expectedSpeed = name == "Idle" ? 0f : name == "Walk" ? 1.2f : 3.3f;
                    Require(Mathf.Abs(child.threshold - expectedSpeed) < .001f, name + " 이동 속도 임계값");
                    clip.SampleAnimation(animator.gameObject, 0f);
                    var firstPositions = transforms.Select(t => t.localPosition).ToArray();
                    var firstRotations = transforms.Select(t => t.localRotation).ToArray();
                    clip.SampleAnimation(animator.gameObject, clip.length);
                    float loopPositionError = transforms.Select((t, i) => Vector3.Distance(t.localPosition, firstPositions[i])).Max();
                    float loopAngleError = transforms.Select((t, i) => Quaternion.Angle(t.localRotation, firstRotations[i])).Max();
                    Require(loopPositionError < .002f && loopAngleError < 1f, name + " 반복 경계");
                    float minimumHeight = float.PositiveInfinity;
                    var baked = new Mesh();
                    try
                    {
                        for (int sample = 0; sample < (int)expectedFrames; sample++)
                        {
                            clip.SampleAnimation(animator.gameObject, sample / 30f);
                            foreach (var renderer in renderers)
                            {
                                renderer.BakeMesh(baked);
                                foreach (var vertex in baked.vertices)
                                    minimumHeight = Mathf.Min(minimumHeight, instance.transform.InverseTransformPoint(renderer.transform.TransformPoint(vertex)).y);
                            }
                        }
                    }
                    finally { Object.DestroyImmediate(baked); }
                    Require(minimumHeight > -.025f, name + " 지면 관통");
                    report.AppendLine($"{name}: PASS, length={clip.length:F6}s, speed={child.threshold:F1}m/s, loopPosition={loopPositionError:F6}m, loopAngle={loopAngleError:F4}deg, minimumHeight={minimumHeight:F6}m");
                }
                report.AppendLine("PASS: FBX 클립, 루프, 프리팹, 블렌드 트리, 스킨 지면 검사 완료");
                Debug.Log("[PlayerLocomotionValidation] " + report);
            }
            catch (Exception error)
            {
                report.AppendLine("FAIL: " + error);
                Debug.LogError("[PlayerLocomotionValidation] " + error);
            }
            finally
            {
                if (instance != null) Object.DestroyImmediate(instance);
                if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview);
                Directory.CreateDirectory(OutputDirectory);
                File.WriteAllText(Path.Combine(OutputDirectory, "locomotion-validation.txt"), report.ToString());
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message + " 검사 실패");
        }
    }
}
