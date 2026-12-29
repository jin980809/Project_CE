using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor.Cosmetics
{
    public static class CosmeticMaterialBuilder
    {
        internal const string Root = "Assets/_Project/Features/Player/Art/Cosmetics";
        private const string Outfit = "Assets/_Project/Features/Player/Resources/Player/IslandHawaiianOutfit.fbx";
        private const string Sneakers = "Assets/_Project/Features/Inventory/Art/Resources/Wearables/sneakers_survivor_skinned.fbx";

        internal readonly struct Part
        {
            public readonly string Item;
            public readonly string Variant;
            public readonly string Model;
            public readonly string Source;
            public readonly string Path;
            public readonly string Print;
            public readonly Color Tint;

            // 단색이 지정되지 않은 원단만 같은 폴더의 무늬를 사용한다.
            public Part(string item, string variant, string slot, string source, string hex)
            {
                Item = item;
                Variant = variant;
                Model = item == "Sneakers" ? Sneakers : Outfit;
                Source = source;
                string prefix = $"{Root}/{item}/{item}_{variant}";
                Path = $"{prefix}_{slot}.mat";
                Print = hex == null ? $"{prefix}_Print.png" : null;
                Tint = Color.white;
                if (hex == null) return;
                if (!ColorUtility.TryParseHtmlString(hex, out var color))
                    throw new System.ArgumentException($"잘못된 색상 {hex} ({Path})");
                Tint = color;
            }
        }

        internal static List<Part> GetParts()
        {
            var parts = new List<Part>();

            void Shirt(string variant, string binding)
            {
                parts.Add(new Part("Shirt", variant, "Fabric", "Faded sea green linen", null));
                parts.Add(new Part("Shirt", variant, "Binding", "Linen binding", binding));
            }

            void Shorts(string variant, string fabric, string binding)
            {
                parts.Add(new Part("Shorts", variant, "Fabric", "Sand canvas", fabric));
                parts.Add(new Part("Shorts", variant, "Binding", "Canvas binding", binding));
            }

            void Hat(string variant, string ribbon, string crown = null, string brim = null, string edge = null)
            {
                parts.Add(new Part("Hat", variant, "Ribbon", "Charcoal ribbon", ribbon));
                if (crown == null) return;
                parts.Add(new Part("Hat", variant, "Crown", "Natural woven straw", crown));
                parts.Add(new Part("Hat", variant, "Brim", "Sunlit straw brim", brim));
                parts.Add(new Part("Hat", variant, "Edge", "Braided straw edge", edge));
            }

            void Shoes(string variant, string upper, string overlays, string toe, string tabs)
            {
                parts.Add(new Part("Sneakers", variant, "Upper", "Deep teal woven upper", upper));
                parts.Add(new Part("Sneakers", variant, "Overlays", "Slate suede overlays", overlays));
                parts.Add(new Part("Sneakers", variant, "ToeGuard", "Dark teal toe guard", toe));
                parts.Add(new Part("Sneakers", variant, "Tabs", "Signal orange tabs", tabs));
            }

            Shirt("SunsetPalm", "#B94A32");
            Shirt("NavyWave", "#16223A");
            Shirt("CreamLeaf", "#5F7F52");
            Shirt("MintPineapple", "#4F9C84");

            Shorts("Navy", "#2E3F5C", "#1D2A40");
            Shorts("Olive", "#5E6B3C", "#3F4828");
            Shorts("Brick", "#A84B3A", "#713026");
            Shorts("Stripe", null, "#2E3F5C");

            Hat("Red", "#B8392E");
            Hat("Navy", "#22345A");
            Hat("White", "#2B2B2B", "#E9DFC7", "#F3EAD5", "#D5C6A9");
            Hat("Dark", "#D8A03A", "#5B4028", "#6D4E32", "#462F20");
            // 선착장 기념품점에서만 판다(Souvenirs.ShopOnly).
            Hat("Souvenir", "#EE7F73", "#8CCBBE", "#A9DCD0", "#F6ECD2");

            Shoes("White", "#E8E6DF", "#C9C7BF", "#B5B3AB", "#3D7EA6");
            Shoes("Black", "#26272B", "#3A3B40", "#17181A", "#C23B2E");
            Shoes("Red", "#A93A32", "#7C2A25", "#5A1E1B", "#F0C24B");
            Shoes("Navy", "#2A3E63", "#40557C", "#1B2942", "#E8794A");
            return parts;
        }

        [MenuItem("ProjectCE/Cosmetics/옷 색상 머터리얼 만들기")]
        public static void Run()
        {
            var parts = GetParts();
            var sources = new Dictionary<(string model, string name), Material>();
            var prints = parts.Where(p => p.Print != null).Select(p => p.Print).Distinct().ToArray();

            // 마지막 입력 하나가 빠져도 앞쪽 무늬의 임포트 설정이나 기존 머터리얼이 바뀌면 안 된다.
            var errors = new List<string>();
            foreach (var group in parts.GroupBy(p => p.Model))
            {
                var materials = AssetDatabase.LoadAllAssetsAtPath(group.Key).OfType<Material>().ToArray();
                foreach (string name in group.Select(p => p.Source).Distinct())
                {
                    var source = materials.FirstOrDefault(m => m.name == name);
                    if (source == null)
                        errors.Add($"원본 머터리얼 없음: {name} ({group.Key})");
                    else if (!source.HasProperty("_BaseColor") || !source.HasProperty("_BaseMap"))
                        errors.Add($"_BaseColor 또는 _BaseMap 없음: {name} ({group.Key})");
                    else
                        sources.Add((group.Key, name), source);
                }
            }

            foreach (string path in prints)
            {
                if (AssetDatabase.LoadAssetAtPath<Texture2D>(path) == null ||
                    !(AssetImporter.GetAtPath(path) is TextureImporter))
                    errors.Add($"무늬 이미지 또는 TextureImporter 없음: {path}");
            }

            foreach (var part in parts)
            {
                if (File.Exists(part.Path) && AssetDatabase.LoadMainAssetAtPath(part.Path) is not Material)
                    errors.Add($"기존 파일을 머터리얼로 열 수 없음: {part.Path}");
            }

            if (errors.Count > 0)
            {
                Debug.LogError("[CosmeticMaterialBuilder] 저장을 중단했습니다.\n" + string.Join("\n", errors));
                return;
            }

            var textures = new Dictionary<string, Texture2D>();
            foreach (string path in prints)
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                if (importer.wrapModeU != TextureWrapMode.Repeat || importer.wrapModeV != TextureWrapMode.Repeat ||
                    !importer.sRGBTexture || importer.maxTextureSize != 512)
                {
                    importer.wrapMode = TextureWrapMode.Repeat;
                    importer.sRGBTexture = true;
                    importer.maxTextureSize = 512;
                    importer.SaveAndReimport();
                }

                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (texture == null)
                {
                    Debug.LogError($"[CosmeticMaterialBuilder] 다시 가져온 무늬를 열 수 없습니다: {path}");
                    return;
                }
                textures.Add(path, texture);
            }

            // 모자와 운동화는 PNG가 없어 첫 실행 전에는 폴더가 없다.
            foreach (string folder in new[] { "Hat", "Sneakers" })
            {
                if (!AssetDatabase.IsValidFolder($"{Root}/{folder}"))
                    AssetDatabase.CreateFolder(Root, folder);
            }

            int created = 0;
            foreach (var part in parts)
            {
                var target = AssetDatabase.LoadAssetAtPath<Material>(part.Path);
                if (target == null)
                {
                    target = new Material(sources[(part.Model, part.Source)]);
                    target.name = Path.GetFileNameWithoutExtension(part.Path);
                    Apply(target, part, textures);
                    AssetDatabase.CreateAsset(target, part.Path);
                    created++;
                }
                else
                {
                    // 기존 에셋의 GUID와 다른 속성을 유지하고 이 도구가 관리하는 두 값만 갱신한다.
                    Apply(target, part, textures);
                    EditorUtility.SetDirty(target);
                    AssetDatabase.SaveAssetIfDirty(target);
                }
            }
            Debug.Log($"[CosmeticMaterialBuilder] 머터리얼 {parts.Count}개 완료 (생성 {created}, 갱신 {parts.Count - created})");
            // 대기실이 읽는 옷 목록도 같은 표(GetParts)로 만들어 둘이 어긋나지 않게 한다.
            CosmeticCatalogBuilder.Build(parts);
        }

        private static void Apply(Material material, Part part, Dictionary<string, Texture2D> textures)
        {
            material.SetTexture("_BaseMap", part.Print == null ? null : textures[part.Print]);
            material.SetColor("_BaseColor", part.Tint);
        }
    }
}
