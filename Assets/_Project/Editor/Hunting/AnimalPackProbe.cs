using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor.Hunting
{
    // Animal pack 리그의 크기·뼈 위치를 글로 뽑는다. 머리 방향과 몸 크기를 코드 상수로 옮길 때 쓴다.
    // 메뉴: ProjectCE > Hunting > Probe Animal Pack (결과는 윈도 임시 폴더의 AnimalPackProbe.txt)
    public static class AnimalPackProbe
    {
        [MenuItem("ProjectCE/Hunting/Probe Animal Pack")]
        static void Probe()
        {
            var text = new StringBuilder();
            foreach (var folder in AssetDatabase.GetSubFolders(PackAnimalImport.Models.TrimEnd('/')).OrderBy(f => f))
            {
                var rigPath = AssetDatabase.FindAssets("t:GameObject", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
                    .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p).ToLowerInvariant().Contains("rig"));
                if (rigPath == null) continue;
                var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(rigPath));
                var renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>();
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                text.AppendLine("== " + Path.GetFileName(folder) + " " + Path.GetFileName(rigPath) +
                                " bounds min " + bounds.min.ToString("F3") + " max " + bounds.max.ToString("F3") +
                                " mesh " + string.Join(",", renderers.Select(r => r.name + "/" + r.sharedMesh.vertexCount + "v")));
                foreach (var t in model.GetComponentsInChildren<Transform>())
                {
                    int depth = 0;
                    for (var p = t; p != model.transform; p = p.parent) depth++;
                    text.AppendLine(new string(' ', depth) + t.name + " " + t.position.ToString("F3"));
                }
                Object.DestroyImmediate(model);
            }
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "AnimalPackProbe.txt"), text.ToString());
            Debug.Log("Animal pack probe: " + Path.Combine(Path.GetTempPath(), "AnimalPackProbe.txt"));
        }
    }
}
