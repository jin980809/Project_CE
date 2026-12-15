using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectCE.Features.Hunting;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectCE.Editor.Hunting
{
    // Animal pack deluxe 동물을 한 씬에 늘어놓아 임포트(크기·머티리얼·클립 구간)를 눈으로 확인한다.
    // 한 줄에 동물 하나, 칸마다 그 동물의 클립 하나를 반복 재생한다. 위에 "동물 / 클립" 이름이 뜬다.
    // 메뉴: ProjectCE > Hunting > Build Animal Pack Preview Scene
    public static class AnimalPackPreviewSceneBuilder
    {
        const string ScenePath = "Assets/_Project/Scenes/Test/AnimalPackPreview.unity";
        const float Gap = .8f;

        [MenuItem("ProjectCE/Hunting/Build Animal Pack Preview Scene")]
        static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) &&
                !EditorUtility.DisplayDialog("Animal pack preview", ScenePath + " 이(가) 이미 있습니다. 새로 만들까요?", "새로 만들기", "취소"))
                return;

            // 머티리얼이 리그보다 늦게 만들어졌으면 리그에 아직 기본 머티리얼이 붙어 있으므로, 리그를 다시 임포트해 붙인다.
            foreach (var guid in AssetDatabase.FindAssets("t:GameObject", new[] { PackAnimalImport.Models.TrimEnd('/') }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!Path.GetFileNameWithoutExtension(path).ToLowerInvariant().Contains("rig")) continue;
                var renderer = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentInChildren<Renderer>();
                if (renderer && renderer.sharedMaterial && renderer.sharedMaterial.name.StartsWith("Pack")) continue;
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1, .95f, .86f);
            sun.intensity = 1.2f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(45, -30, 0);

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(12, 1, 12);
            ground.transform.position = new Vector3(25, 0, 25);

            var root = new GameObject("Animals").transform;
            float z = 0, widest = 0;
            foreach (var folder in AssetDatabase.GetSubFolders(PackAnimalImport.Models.TrimEnd('/')).OrderBy(f => f))
            {
                var animal = Path.GetFileName(folder);
                var rigPath = AssetDatabase.FindAssets("t:GameObject", new[] { folder })
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p).ToLowerInvariant().Contains("rig"));
                if (rigPath == null)
                {
                    Debug.LogWarning("Animal pack preview: 리그 FBX 없음 " + folder);
                    continue;
                }
                var rig = AssetDatabase.LoadAssetAtPath<GameObject>(rigPath);
                var clips = new List<AnimationClip>();
                foreach (var guid in AssetDatabase.FindAssets("t:AnimationClip", new[] { folder }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    clips.AddRange(AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                        .Where(c => !c.name.StartsWith("__")));
                }
                clips = clips.Distinct().OrderBy(c => c.name).ToList();

                var size = Size(rig);
                float step = Mathf.Max(size.x, size.z) + Gap;
                var row = new GameObject(animal).transform;
                row.SetParent(root, false);
                row.localPosition = new Vector3(0, 0, z);
                Label(row, animal + "  (길이 " + size.z.ToString("0.00") + "m, 높이 " + size.y.ToString("0.00") + "m)",
                    new Vector3(-1.5f, .2f, 0), .25f, TextAnchor.MiddleRight);

                // 첫 칸은 클립 없는 기본 자세.
                var cells = new List<AnimationClip> { null };
                cells.AddRange(clips);
                for (int i = 0; i < cells.Count; i++)
                {
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(rig);
                    instance.name = animal + " " + (cells[i] ? cells[i].name : "rest");
                    instance.transform.SetParent(row, false);
                    instance.transform.localPosition = new Vector3(i * step, 0, 0);
                    if (cells[i]) instance.AddComponent<PackClipPreview>().Setup(cells[i]);
                    Label(row, cells[i] ? cells[i].name : "rest", new Vector3(i * step, size.y + .15f, 0), .12f, TextAnchor.LowerCenter);
                }
                widest = Mathf.Max(widest, cells.Count * step);
                z += Mathf.Max(size.x, size.z) + Gap * 2;
            }

            var camera = new GameObject("Main Camera") { tag = "MainCamera" };
            camera.AddComponent<Camera>();
            camera.AddComponent<AudioListener>();
            camera.transform.SetPositionAndRotation(new Vector3(widest * .5f, z * .6f, -z * .35f), Quaternion.Euler(40, 0, 0));

            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("Animal pack preview: " + ScenePath + " 저장. 동물 " + root.childCount + "종.");
        }

        // 모델을 잠깐 꺼내 렌더러 크기를 잰다(가로 x, 높이 y, 길이 z).
        static Vector3 Size(GameObject prefab)
        {
            var probe = Object.Instantiate(prefab);
            var renderers = probe.GetComponentsInChildren<Renderer>();
            var bounds = renderers.Length > 0 ? renderers[0].bounds : new Bounds(Vector3.zero, Vector3.one);
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            Object.DestroyImmediate(probe);
            return bounds.size;
        }

        static void Label(Transform parent, string text, Vector3 at, float size, TextAnchor anchor)
        {
            var label = new GameObject("Label " + text).AddComponent<TextMesh>();
            label.transform.SetParent(parent, false);
            label.transform.localPosition = at;
            label.transform.localRotation = Quaternion.Euler(30, 0, 0);
            label.text = text;
            label.anchor = anchor;
            // 글자 높이가 size(m) 정도 되게: TextMesh 높이 ≈ characterSize × fontSize / 10.
            label.fontSize = 48;
            label.characterSize = size * 10 / 48;
            label.color = Color.black;
        }
    }
}
