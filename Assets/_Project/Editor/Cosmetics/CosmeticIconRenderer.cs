using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor.Cosmetics
{
    /// <summary>
    /// 색·무늬를 바꾼 옷의 아이콘을 찍는다. 원래 아이템 아이콘(InventoryIcons)과 비슷한 각도로, 배경은 투명하게.
    /// 옷 모델에 새 머터리얼을 입혀 찍으므로 머터리얼을 바꾸고 메뉴를 다시 누르면 아이콘도 따라 바뀐다.
    /// </summary>
    internal static class CosmeticIconRenderer
    {
        private const int Size = 256;
        // 그림 가장자리에 남기는 여백(한 변에 대한 비율)
        private const float Margin = .04f;
        // 위에서 내려다보는 각도
        private const float Pitch = 20f;

        /// <param name="rendererName">모델에서 찍을 부분. null이면 전부.</param>
        /// <param name="swaps">원본 머터리얼 이름 → 바꿀 머터리얼</param>
        /// <param name="yaw">옆으로 돌리는 각도. 180이 정면</param>
        internal static void Render(string modelPath, string rendererName, Dictionary<string, Material> swaps, float yaw, string pngPath)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            var preview = new PreviewRenderUtility();
            var meshes = new List<Mesh>();
            try
            {
                var source = Object.Instantiate(model);
                source.hideFlags = HideFlags.HideAndDontSave;
                var root = new GameObject("Icon") { hideFlags = HideFlags.HideAndDontSave };
                foreach (var skin in source.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (rendererName != null && skin.name != rendererName)
                    {
                        continue;
                    }

                    // 뼈대 없이 모양만 굳혀서 찍는다. 스킨 메시는 파일에 적힌 범위가 실제와 달라 화면 맞추기가 어긋난다.
                    var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                    skin.BakeMesh(mesh, true);
                    meshes.Add(mesh);
                    var part = new GameObject(skin.name) { hideFlags = HideFlags.HideAndDontSave };
                    part.transform.SetParent(root.transform, false);
                    part.transform.SetPositionAndRotation(skin.transform.position, skin.transform.rotation);
                    part.transform.localScale = skin.transform.lossyScale;
                    part.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var materials = skin.sharedMaterials;
                    for (var i = 0; i < materials.Length; i++)
                    {
                        if (materials[i] != null && swaps.TryGetValue(materials[i].name, out var replacement))
                        {
                            materials[i] = replacement;
                        }
                    }

                    part.AddComponent<MeshRenderer>().sharedMaterials = materials;
                }

                Object.DestroyImmediate(source);
                root.transform.rotation = Quaternion.Euler(-Pitch, 0f, 0f) * Quaternion.Euler(0f, yaw, 0f);
                preview.AddSingleGO(root);

                var bounds = Measure(root);
                var camera = preview.camera;
                camera.orthographic = true;
                camera.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.y) / (1f - Margin * 2f);
                camera.transform.SetPositionAndRotation(bounds.center - Vector3.forward * (bounds.extents.z + 1f), Quaternion.identity);
                camera.nearClipPlane = .1f;
                camera.farClipPlane = bounds.size.z + 2f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                preview.ambientColor = new Color(.72f, .72f, .72f);
                preview.lights[0].intensity = 1.6f;
                preview.lights[0].transform.rotation = Quaternion.Euler(40f, 35f, 0f);
                preview.lights[1].intensity = .5f;
                preview.lights[1].transform.rotation = Quaternion.Euler(10f, -60f, 0f);

                var black = Shoot(preview, Color.black);
                var white = Shoot(preview, Color.white);
                File.WriteAllBytes(pngPath, CutOut(black, white));
                Object.DestroyImmediate(black);
                Object.DestroyImmediate(white);
            }
            finally
            {
                preview.Cleanup();
                foreach (var mesh in meshes)
                {
                    Object.DestroyImmediate(mesh);
                }
            }
        }

        private static Bounds Measure(GameObject root)
        {
            var bounds = new Bounds();
            var first = true;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                foreach (var vertex in filter.sharedMesh.vertices)
                {
                    var point = filter.transform.TransformPoint(vertex);
                    if (first)
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        first = false;
                    }

                    bounds.Encapsulate(point);
                }
            }

            return bounds;
        }

        private static Texture2D Shoot(PreviewRenderUtility preview, Color background)
        {
            preview.BeginStaticPreview(new Rect(0, 0, Size, Size));
            preview.camera.backgroundColor = background;
            preview.Render(true, false);
            return preview.EndStaticPreview();
        }

        // 미리보기 그림에는 투명도가 없다. 검은 배경과 흰 배경으로 두 번 찍어, 배경이 비친 만큼을 투명도로 계산한다.
        private static byte[] CutOut(Texture2D onBlack, Texture2D onWhite)
        {
            var black = onBlack.GetPixels();
            var white = onWhite.GetPixels();
            var pixels = new Color[black.Length];
            for (var i = 0; i < pixels.Length; i++)
            {
                var alpha = Mathf.Clamp01(1f - (white[i].g - black[i].g));
                if (alpha > .004f)
                {
                    pixels[i] = new Color(black[i].r / alpha, black[i].g / alpha, black[i].b / alpha, alpha);
                }
            }

            var result = new Texture2D(onBlack.width, onBlack.height, TextureFormat.RGBA32, false);
            result.SetPixels(pixels);
            var png = result.EncodeToPNG();
            Object.DestroyImmediate(result);
            return png;
        }
    }
}
