using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 높이맵으로 섬 지도 그림을 그립니다(미니맵·전체 지도용). 색은 HUD 시안의 미니맵과 맞춥니다.
    /// 바다는 깊을수록 어둡고, 땅은 모래·풀·바위로 나누며 북서쪽에서 빛이 오는 음영을 넣어 높낮이가 보이게 합니다.
    /// 나무와 덤불은 짙은 점으로 찍습니다.
    /// </summary>
    public static class IslandMapPainter
    {
        static readonly Color DeepSea = Hex(0x24506a), ShallowSea = Hex(0x3a87a8), Pond = Hex(0x2f7ea3);
        static readonly Color Sand = Hex(0xc9b48a), Grass = Hex(0x3f6a44), Rock = Hex(0x8a8478), Tree = Hex(0x2c4f33);
        const float ShallowDepth = 3f, MaxSize = 1024, MinSize = 256;

        public static Texture2D Paint(IslandHeightmap map, IslandGenSettings settings)
        {
            float metersPerPixel = Mathf.Clamp(map.CellSize * .5f, map.WidthMeters / MaxSize, map.WidthMeters / MinSize);
            int width = Mathf.Max(1, Mathf.RoundToInt(map.WidthMeters / metersPerPixel));
            int height = Mathf.Max(1, Mathf.RoundToInt(map.DepthMeters / metersPerPixel));
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float z = map.OriginZ + (y + .5f) * metersPerPixel;
                for (int x = 0; x < width; x++)
                {
                    float wx = map.OriginX + (x + .5f) * metersPerPixel;
                    pixels[y * width + x] = Ground(map, settings, wx, z, metersPerPixel);
                }
            }
            foreach (var prop in map.Props)
            {
                if (prop.Kind != WorldPropKind.Oak && prop.Kind != WorldPropKind.Pine && prop.Kind != WorldPropKind.Bush) continue;
                float radius = (prop.Kind == WorldPropKind.Bush ? .9f : 1.6f) * prop.Scale / metersPerPixel;
                Dot(pixels, width, height, (prop.X - map.OriginX) / metersPerPixel, (prop.Z - map.OriginZ) / metersPerPixel, Mathf.Max(1f, radius), Tree);
            }
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "IslandMap",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        static Color32 Ground(IslandHeightmap map, IslandGenSettings settings, float x, float z, float step)
        {
            float h = map.SampleHeight(x, z);
            if (map.IsPond(x, z)) return Pond;
            if (h < 0f) return Color.Lerp(ShallowSea, DeepSea, Mathf.Clamp01(-h / ShallowDepth));
            float slope = map.SampleSlope(x, z);
            Color color;
            switch (TerrainSurfaceRules.Classify(h, 1f / Mathf.Sqrt(1f + slope * slope), settings))
            {
                case TerrainSurface.Sand: color = Sand; break;
                case TerrainSurface.Rock: color = Rock; break;
                default: color = Color.Lerp(Grass, Grass * 1.25f, Mathf.Clamp01(h / 20f)); break;
            }
            // 북서쪽 빛: 그쪽을 향한 비탈은 밝게, 반대쪽은 어둡게.
            float d = Mathf.Max(step, 1f);
            float dx = map.SampleHeight(x + d, z) - map.SampleHeight(x - d, z);
            float dz = map.SampleHeight(x, z + d) - map.SampleHeight(x, z - d);
            float light = Mathf.Clamp((-dx + dz) / (2f * d) * .6f, -.25f, .25f);
            color *= 1f + light;
            color.a = 1f;
            return color;
        }

        static void Dot(Color32[] pixels, int width, int height, float cx, float cy, float radius, Color32 color)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - radius)), x1 = Mathf.Min(width - 1, Mathf.CeilToInt(cx + radius));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - radius)), y1 = Mathf.Min(height - 1, Mathf.CeilToInt(cy + radius));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + .5f - cx, dy = y + .5f - cy;
                    if (dx * dx + dy * dy <= radius * radius) pixels[y * width + x] = color;
                }
        }

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
    }
}
