using System.Collections.Generic;
using System.Linq;
using ProjectCE.Core;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor.Cosmetics
{
    /// <summary>
    /// 만든 머터리얼을 묶어 대기실이 읽는 옷 목록(<see cref="CosmeticCatalog"/>)을 만든다. CosmeticMaterialBuilder가 끝에 부른다.
    /// 이미 있으면 내용만 바꿔 GUID를 지킨다.
    /// </summary>
    internal static class CosmeticCatalogBuilder
    {
        private const string AssetPath = "Assets/_Project/Features/Player/Resources/" + CosmeticCatalog.ResourcePath + ".asset";

        // 부위마다: 폴더 이름, 기본 옷 이름, 아이콘에 찍을 모델 부분(null이면 전부), 찍는 방향
        private static readonly (CosmeticPart Part, string Item, string DefaultName, string Renderer, float Yaw)[] Parts =
        {
            (CosmeticPart.Hat, "Hat", "기본 밀짚", "IslandFedora", 205f),
            (CosmeticPart.Top, "Shirt", "기본 꽃무늬", "HawaiianShirt", 200f),
            (CosmeticPart.Bottom, "Shorts", "기본 모래색", "CottonShorts", 190f),
            (CosmeticPart.Shoes, "Sneakers", "기본 청록", null, 215f),
        };

        // 화면에 보이는 이름. 키 = "부위_옷 id"
        private static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            ["Hat_Red"] = "빨간 띠", ["Hat_Navy"] = "남색 띠", ["Hat_White"] = "흰 모자", ["Hat_Dark"] = "짙은 갈색", ["Hat_Souvenir"] = "산호 리본",
            ["Shirt_SunsetPalm"] = "노을 야자", ["Shirt_NavyWave"] = "남색 파도", ["Shirt_CreamLeaf"] = "크림 잎", ["Shirt_MintPineapple"] = "파인애플",
            ["Shorts_Navy"] = "남색", ["Shorts_Olive"] = "올리브", ["Shorts_Brick"] = "벽돌색", ["Shorts_Stripe"] = "줄무늬",
            ["Sneakers_White"] = "흰색", ["Sneakers_Black"] = "검정", ["Sneakers_Red"] = "빨강", ["Sneakers_Navy"] = "남색",
        };

        internal static void Build(List<CosmeticMaterialBuilder.Part> materials)
        {
            var options = new List<CosmeticOption>();
            foreach (var part in Parts)
            {
                var mine = materials.Where(m => m.Item == part.Item).ToList();

                Texture2D Icon(string variant, CosmeticOption.Swap[] swaps)
                {
                    var path = $"{CosmeticMaterialBuilder.Root}/{part.Item}/{part.Item}_{variant}_Icon.png";
                    CosmeticIconRenderer.Render(mine[0].Model, part.Renderer, swaps.ToDictionary(s => s.Source, s => s.Material), part.Yaw, path);
                    return ImportIcon(path);
                }

                // 기본 옷도 원래 아이템 아이콘을 쓰지 않고 같이 찍는다. 원래 것은 그림마다 옷 크기가 달라 나란히 놓으면 들쭉날쭉하다.
                var original = new CosmeticOption.Swap[0];
                options.Add(new CosmeticOption(part.Part, "", part.DefaultName, original, Icon("Default", original)));

                foreach (var variant in mine.GroupBy(m => m.Variant))
                {
                    var swaps = variant.Select(m => new CosmeticOption.Swap
                    {
                        Source = m.Source, Material = AssetDatabase.LoadAssetAtPath<Material>(m.Path),
                    }).ToArray();

                    // 아이템이 없는 옷은 대기실에서 골라도 섬에서 원래 옷이 된다.
                    if (!CosmeticItems.TryGet(CosmeticItems.ItemOf(part.Part, variant.Key), out _, out var itemId) || itemId != variant.Key)
                    {
                        Debug.LogError($"[CosmeticCatalogBuilder] {part.Item}_{variant.Key} 옷의 아이템이 없습니다. ResourceType, CosmeticItems, items.json에 추가하세요.");
                    }

                    var key = $"{part.Item}_{variant.Key}";
                    options.Add(new CosmeticOption(part.Part, variant.Key, Names.TryGetValue(key, out var name) ? name : variant.Key,
                        swaps, Icon(variant.Key, swaps)));
                }
            }

            var catalog = AssetDatabase.LoadAssetAtPath<CosmeticCatalog>(AssetPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<CosmeticCatalog>();
                catalog.SetOptions(options.ToArray());
                AssetDatabase.CreateAsset(catalog, AssetPath);
            }
            else
            {
                catalog.SetOptions(options.ToArray());
                EditorUtility.SetDirty(catalog);
                AssetDatabase.SaveAssetIfDirty(catalog);
            }

            Debug.Log($"[CosmeticCatalogBuilder] 옷 목록 {options.Count}개 완료: {AssetPath}");
        }

        private static Texture2D ImportIcon(string path)
        {
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (!importer.alphaIsTransparency || importer.mipmapEnabled)
            {
                // 화면에 작게 그릴 그림이라 흐려지지 않게 밉맵을 끈다. 가장자리에 검은 테가 생기지 않게 투명 설정을 켠다.
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.maxTextureSize = 256;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
