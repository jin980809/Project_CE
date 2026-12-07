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
        static readonly Color PondMark = Hex(0x6ec3ea), CliffMark = Hex(0x5a5650), CaveMark = Hex(0x1e1b18), WolfMark = Hex(0x9aa0b8), BoarMark = Hex(0xb07a52);
        static readonly Color PlaneMark = Hex(0xf2f2ea), FuelMark = Hex(0xe0281e), SmallFuelMark = Hex(0xf2c018), CargoMark = Hex(0x7a5530);
        const float ShallowDepth = 6f, MaxSize = 1024, MinSize = 256, SteepSlope = 38f;

        public static Texture2D Paint(IslandMap map)
        {
            var f = map.Field;
            float metersPerPixel = Mathf.Clamp(f.Cell * .5f, f.Size / MaxSize, f.Size / MinSize);
            int size = Mathf.Max(1, Mathf.RoundToInt(f.Size / metersPerPixel));
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float z = f.Origin + (y + .5f) * metersPerPixel;
                for (int x = 0; x < size; x++)
                    pixels[y * size + x] = Ground(map, f.Origin + (x + .5f) * metersPerPixel, z, metersPerPixel);
            }

            var scatter = map.Rules.Scatter;
            foreach (var t in map.TerrainTrees)
                Dot(pixels, size, t.Position, 1.2f * t.Scale, f.Origin, metersPerPixel, Tree);
            foreach (var o in map.Objects)
            {
                var rule = scatter[o.Rule];
                // 작은 풀·조개까지 찍으면 지도가 점투성이가 되므로 덤불 크기 이상만 그립니다.
                if (rule.Formation == IslandFormationPart.None && rule.Radius < 1f) continue;
                bool rock = rule.Formation != IslandFormationPart.None;
                float radius = Mathf.Max(rock ? 2f : 1.2f, rule.Radius * o.Scale);
                Dot(pixels, size, o.Position, radius, f.Origin, metersPerPixel, rock ? Rock : Tree);
            }

            // 필수 구조물(레벨 요청서 L01). 확인하기 쉽게 지도에 표시합니다.
            foreach (var l in map.Landmarks)
            {
                switch (l.Kind)
                {
                    case IslandLandmarkKind.Pond: Dot(pixels, size, l.Position, l.Radius, f.Origin, metersPerPixel, PondMark); break;
                    case IslandLandmarkKind.Plateau: Ring(pixels, size, l.Position, l.Radius + 1.2f, f.Origin, metersPerPixel, CliffMark); break;
                    case IslandLandmarkKind.Cave: Dot(pixels, size, l.Position, l.Radius, f.Origin, metersPerPixel, CaveMark); break;
                    case IslandLandmarkKind.WolfDen: Ring(pixels, size, l.Position, l.Radius, f.Origin, metersPerPixel, WolfMark); break;
                    case IslandLandmarkKind.BoarDen: Ring(pixels, size, l.Position, l.Radius, f.Origin, metersPerPixel, BoarMark); break;
                    case IslandLandmarkKind.BigTree: Dot(pixels, size, l.Position, 5f, f.Origin, metersPerPixel, Tree); break;
                    case IslandLandmarkKind.Plane: Dot(pixels, size, l.Position, 5f, f.Origin, metersPerPixel, PlaneMark); break;
                }
            }
            foreach (var l in map.Landmarks)
            {
                if (l.Kind == IslandLandmarkKind.FuelCan) Dot(pixels, size, l.Position, 3.5f, f.Origin, metersPerPixel, l.Small ? SmallFuelMark : FuelMark);
                else if (l.Kind == IslandLandmarkKind.ClueCargo || l.Kind == IslandLandmarkKind.Cargo) Dot(pixels, size, l.Position, 2f, f.Origin, metersPerPixel, CargoMark);
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "IslandMap",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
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

        static void Ring(Color32[] pixels, int size, Vector3 world, float radiusMeters, float origin, float metersPerPixel, Color32 color)
        {
            int steps = Mathf.Max(24, Mathf.CeilToInt(2f * Mathf.PI * radiusMeters / metersPerPixel));
            for (int i = 0; i < steps; i++)
            {
                float a = i * 2f * Mathf.PI / steps;
                Dot(pixels, size, world + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radiusMeters, metersPerPixel, origin, metersPerPixel, color);
            }
        }

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
    }
}
