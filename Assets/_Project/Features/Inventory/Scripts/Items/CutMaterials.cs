using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 찍어서 드러난 속의 재질(12-15): 나무는 나이테가 보이는 속살(<see cref="WoodRings"/>), 바위는 풀·모래가 덮이지 않은 밝은 돌.
    /// 새 셰이더는 빌드에서 빠져 분홍색이 될 수 있어서, 모델이 이미 쓰는 재질을 복사해 값만 바꾼다. 원래 재질마다 하나씩 같이 쓴다.
    /// </summary>
    internal static class CutMaterials
    {
        private const string WoodName = "Cut trunk wood";
        // 바위 무늬 한 장이 덮는 크기(1m당 반복)와 겉면보다 밝은 정도.
        private const float StoneTiling = .5f, StoneBright = 1.6f;

        private static readonly Dictionary<Material, Material> Made = new Dictionary<Material, Material>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache() => Made.Clear();

        /// <summary>materials 중 나무껍질 재질로 만든 속살. 나무껍질 재질이 없으면 null(단면도 원래 재질로 막는다).</summary>
        public static Material Wood(Material[] materials)
        {
            // 이미 파인 모양을 또 자를 때는 속살 재질도 섞여 있다. 속살에서 또 만들지 않고 그대로 쓴다.
            var bark = Array.Find(materials, m => TreeStumpBuilder.IsTrunk(m) && m.name != WoodName);
            if (bark == null) return Array.Find(materials, m => m != null && m.name == WoodName);
            if (Made.TryGetValue(bark, out var wood) && wood != null) return wood;
            // 이름에 trunk가 있어야 잎을 쳐 낼 때(TrunkOnly) 줄기로 남는다. 바람 값은 그대로 두어 껍질과 같이 흔들린다.
            wood = new Material(bark) { name = WoodName };
            // 이끼 같은 덧층에도 같은 무늬를 넣어 위를 보는 면에 이끼가 끼지 않게 한다.
            foreach (string color in new[] { "_Color", "_2ndColor" })
                if (wood.HasColor(color)) wood.SetColor(color, Color.white);
            foreach (string map in new[] { "_MainTex", "_LayerAlbedoMap" })
            {
                if (!wood.HasTexture(map)) continue;
                Put(wood, map, WoodRings.Texture());
                wood.SetTextureScale(map, Vector2.one);
                wood.SetTextureOffset(map, Vector2.zero);
            }
            Put(wood, "_BumpMap", Texture2D.normalTexture);
            Put(wood, "_LayerNormalMap", Texture2D.normalTexture);
            foreach (string name in new[] { "_MetallicPower", "_SmoothnessPower", "_OcclusionPower", "_VertexOcclusionPower",
                "_LayerMetallicPower", "_LayerSmoothnessPower", "_LayerOcclusionPower" }) Set(wood, name, 0f);
            return Made[bark] = wood;
        }

        /// <summary>바위의 깨진 면.</summary>
        public static Material Stone(Material[] materials)
        {
            var rock = Array.Find(materials, m => m != null);
            if (rock == null) return null;
            if (Made.TryGetValue(rock, out var stone) && stone != null) return stone;
            stone = new Material(rock) { name = "Cut stone" };
            if (rock.HasTexture("_MainTex") && rock.HasTexture("_LayerAlbedo"))
            {
                // 깨진 면에는 UV가 없으므로, 바위 무늬를 세 방향에서 비추는 칸(_LayerAlbedo)으로 옮긴다.
                Put(stone, "_LayerAlbedo", rock.GetTexture("_MainTex"));
                Put(stone, "_MainTex", Texture2D.whiteTexture);
                Put(stone, "_BumpMap", Texture2D.normalTexture);
                Set(stone, "_Tiling2", StoneTiling);
            }
            Set(stone, "_SmoothnessPower", 0f);
            Set(stone, "_OcclusionPower", 0f);
            if (stone.HasColor("_Color"))
            {
                var color = stone.GetColor("_Color") * StoneBright;
                color.a = 1f;
                stone.SetColor("_Color", color);
            }
            // 위를 보는 면을 덮는 풀·모래 층의 세기는 _2ndColor의 알파다.
            if (stone.HasColor("_2ndColor"))
            {
                var layer = stone.GetColor("_2ndColor");
                layer.a = 0f;
                stone.SetColor("_2ndColor", layer);
            }
            return Made[rock] = stone;
        }

        private static void Put(Material material, string name, Texture texture)
        {
            if (material.HasTexture(name)) material.SetTexture(name, texture);
        }

        private static void Set(Material material, string name, float value)
        {
            if (material.HasFloat(name)) material.SetFloat(name, value);
        }
    }
}
