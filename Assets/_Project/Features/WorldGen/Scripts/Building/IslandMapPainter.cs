using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 생성된 섬 데이터(IslandMap)로 지도 그림을 그립니다(미니맵·전체 지도용). 색은 HUD 시안의 미니맵과 맞춥니다.
    /// 바다는 깊을수록 어둡고, 땅은 해변·풀·비탈로 나누며 북서쪽에서 빛이 오는 음영을 넣어 높낮이가 보이게 합니다.
    /// 나무·덤불은 짙은 점, 돌산은 회색 점으로 찍습니다. 그림의 v = 1이 +Z(북쪽)입니다.
    /// </summary>
    public static class IslandMapPainter
    {
        static readonly Color DeepSea = Hex(0x24506a), ShallowSea = Hex(0x3a87a8);
        static readonly Color Sand = Hex(0xc9b48a), Grass = Hex(0x3f6a44), Rock = Hex(0x8a8478), Tree = Hex(0x2c4f33);
        static readonly Color PondMark = Hex(0x6ec3ea), DeepRiverMark = Hex(0x1d4f9c), CaveMark = Hex(0x1e1b18), MudMark = Hex(0x6b4f3a);
        static readonly Color PlaneMark = Hex(0xf2f2ea);
        // 밝히지 않은 곳: 빈 양피지 종이색.
        static readonly Color Parchment = Hex(0xd8c8a2);
        const float ShallowDepth = 6f, MaxSize = 1024, MinSize = 256, SteepSlope = 38f;

        public static Texture2D Paint(IslandMap map)
        {
            var pixels = PaintPixels(map, out int size);
            return MakeTexture("IslandMap", size, pixels);
        }

        /// <summary>그림의 색 배열만 만듭니다. 텍스처를 만들지 않아 다른 스레드에서도 돌릴 수 있습니다(대기실 미니맵).</summary>
        public static Color32[] PaintPixels(IslandMap map, out int size)
        {
            var f = map.Field;
            float metersPerPixel = PixelSize(f);
            int res = Mathf.Max(1, Mathf.RoundToInt(f.Size / metersPerPixel));
            var pixels = new Color32[res * res];
            for (int y = 0; y < res; y++)
            {
                float z = f.Origin + (y + .5f) * metersPerPixel;
                for (int x = 0; x < res; x++)
                    pixels[y * res + x] = Ground(map, f.Origin + (x + .5f) * metersPerPixel, z, metersPerPixel);
            }

            IslandSurfacePainter.ForPondCells(map, res, (z, x, edge, cell) =>
            {
                if (edge >= 0f) pixels[z * res + x] = PondMark;
            }, mud: false);
            // 멧돼지 진흙탕은 마실 수 없으므로 연못과 다른 색으로 그린다.
            IslandSurfacePainter.ForPondCells(map, res, (z, x, edge, cell) =>
            {
                if (edge >= 0f) pixels[z * res + x] = MudMark;
            }, mud: true);
            var scatter = map.Rules.Scatter;
            foreach (var t in map.TerrainTrees)
                Dot(pixels, res, t.Position, 1.2f * t.Scale, f.Origin, metersPerPixel, Tree);
            foreach (var o in map.Objects)
            {
                var rule = scatter[o.Rule];
                // 작은 풀·조개까지 찍으면 지도가 점투성이가 되므로 덤불 크기 이상만 그립니다.
                if (rule.Formation == IslandFormationPart.None && rule.Radius < 1f) continue;
                bool rock = rule.Formation != IslandFormationPart.None;
                float radius = Mathf.Max(rock ? 2f : 1.2f, rule.Radius * o.Scale);
                Dot(pixels, res, o.Position, radius, f.Origin, metersPerPixel, rock ? Rock : Tree);
            }
            // 강은 물가의 돌과 나무에 덮여 끊겨 보이지 않게 그 위에 그린다.
            if (map.River != null)
                foreach (var r in map.River.Points)
                {
                    if (f.SampleCoast(r.At.x, r.At.y) <= 0f) continue;
                    // 헤엄쳐야 하는 깊은 구간은 짙은 파랑.
                    bool deep = r.Depth > IslandLandmarks.RiverWadeDepth;
                    Dot(pixels, res, new Vector3(r.At.x, 0f, r.At.y), Mathf.Max(r.HalfWidth, 3f), f.Origin, metersPerPixel, deep ? DeepRiverMark : PondMark);
                }

            // 필수 구조물(레벨 요청서 L01). 확인하기 쉽게 지도에 표시합니다.
            foreach (var l in map.Landmarks)
            {
                switch (l.Kind)
                {
                    case IslandLandmarkKind.BananaSpring: Dot(pixels, res, l.Position, 3f, f.Origin, metersPerPixel, PondMark); break;
                    case IslandLandmarkKind.Cave: Dot(pixels, res, l.Position, l.Radius, f.Origin, metersPerPixel, CaveMark); break;
                    case IslandLandmarkKind.BigTree: Dot(pixels, res, l.Position, 5f, f.Origin, metersPerPixel, Tree); break;
                    case IslandLandmarkKind.Plane: Dot(pixels, res, l.Position, 5f, f.Origin, metersPerPixel, PlaneMark); break;
                }
            }
            // 연료통·화물 잔해는 그리지 않는다(기획서 9-3: 연료통은 섬에 놓인 단서로 찾는다, 12-11 사용자 결정).
            size = res;
            return pixels;
        }

        /// <summary>
        /// 아직 밝히지 않은 곳에 보여 줄 빈 양피지(12-11 사용자 결정: 섬 모양·해안선·바다 모두 보이지 않음).
        /// 크기·범위는 <see cref="Paint"/>와 같습니다(밝힌 곳만 지도 그림과 섞으려고).
        /// </summary>
        public static Texture2D PaintBlank(IslandMap map)
        {
            var f = map.Field;
            int size = Mathf.Max(1, Mathf.RoundToInt(f.Size / PixelSize(f)));
            var pixels = new Color32[size * size];
            Color32 paper = Parchment;
            for (int i = 0; i < pixels.Length; i++) pixels[i] = paper;
            return MakeTexture("IslandMapBlank", size, pixels);
        }

        static float PixelSize(IslandHeightField f) => Mathf.Clamp(f.Cell * .5f, f.Size / MaxSize, f.Size / MinSize);

        // 지도는 밝힌 곳만 섞어 그리므로(MapHud) CPU에서 읽을 수 있게 둡니다.
        static Texture2D MakeTexture(string name, int size, Color32[] pixels)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }

        static Color32 Ground(IslandMap map, float x, float z, float step)
        {
            var f = map.Field;
            float h = f.SampleHeight(x, z);
            float coast = f.SampleCoast(x, z);
            if (coast <= 0f) return Color.Lerp(ShallowSea, DeepSea, Mathf.Clamp01(-h / ShallowDepth));
            Color color;
            if (coast < map.Params.BeachWidth && h < map.Params.BeachHeight + 1f) color = Sand;
            else if (f.SampleSlope(x, z) > SteepSlope) color = Rock;
            else color = Color.Lerp(Grass, Grass * 1.25f, Mathf.Clamp01(h / 20f));
            // 북서쪽 빛: 그쪽을 향한 비탈은 밝게, 반대쪽은 어둡게.
            float d = Mathf.Max(step, 1f);
            float dx = f.SampleHeight(x + d, z) - f.SampleHeight(x - d, z);
            float dz = f.SampleHeight(x, z + d) - f.SampleHeight(x, z - d);
            float light = Mathf.Clamp((-dx + dz) / (2f * d) * .6f, -.25f, .25f);
            color *= 1f + light;
            color.a = 1f;
            return color;
        }

        static void Dot(Color32[] pixels, int size, Vector3 world, float radiusMeters, float origin, float metersPerPixel, Color32 color)
        {
            float cx = (world.x - origin) / metersPerPixel, cy = (world.z - origin) / metersPerPixel;
            float radius = Mathf.Max(1f, radiusMeters / metersPerPixel);
            int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - radius)), x1 = Mathf.Min(size - 1, Mathf.CeilToInt(cx + radius));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - radius)), y1 = Mathf.Min(size - 1, Mathf.CeilToInt(cy + radius));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + .5f - cx, dy = y + .5f - cy;
                    if (dx * dx + dy * dy <= radius * radius) pixels[y * size + x] = color;
                }
        }

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
    }
}
