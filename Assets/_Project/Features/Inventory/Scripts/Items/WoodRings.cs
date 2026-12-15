using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 잘린 나무 속의 나이테(12-15 사용자: 진짜 나무 내부처럼). 무늬 한 장은 줄기를 수평으로 자른 동그란 단면이고,
    /// 잘린 면의 각 점이 줄기 축에서 얼마나 떨어졌는지로 무늬를 입힌다. 그래서 비스듬히 파인 면에서도 나이테가 줄기 가운데를 중심으로 이어진다.
    /// </summary>
    internal static class WoodRings
    {
        /// <summary>정한 높이에서 본 줄기 한 갈래: 가운데, 위로 1만큼 갈 때 가운데가 옮겨 가는 정도(기운 줄기), 반지름, 그 높이의 점들.</summary>
        internal struct Stem
        {
            public Vector3 Center, Lean;
            public float Radius;
            public List<Vector3> Points;
        }

        // 가장 굵은 갈래의 이 비율보다 가는 것(뿌리)은 빼고, 많아도 MostStems개만 본다.
        private const float ThinStem = .3f;
        private const int MostStems = 4;
        private const int Size = 256;

        /// <summary>줄기를 높이 level 둘레로 얇게 자른 모양(section)에서 갈래를 찾는다. 굵은 순서.</summary>
        public static List<Stem> Stems(Mesh section, Vector3 up, float level)
        {
            var stems = new List<Stem>();
            Axes(up, out var right, out var forward);
            foreach (var piece in TreeStumpBuilder.Pieces(section))
            {
                float high = float.NegativeInfinity, low = float.PositiveInfinity;
                foreach (var v in piece)
                {
                    float h = Vector3.Dot(v, up);
                    high = Mathf.Max(high, h);
                    low = Mathf.Min(low, h);
                }
                if (high <= level || low >= level) continue;
                // 기운 정도는 윗테두리와 아랫테두리의 가운데로 잰다. 점들의 평균으로 재면 점이 몰린 쪽으로 끌려가
                // 이 얇은 띠에서는 기울기가 몇 배로 틀렸고, 파인 윗면이 중간에 수평으로 잘려 보였다(12-15 사용자).
                Vector3 over = RimCenter(piece, up, right, forward, high), under = RimCenter(piece, up, right, forward, low);
                var stem = new Stem { Center = (over + under) * .5f, Points = piece };
                float rise = Vector3.Dot(over - under, up);
                if (rise > 1e-5f) stem.Lean = Vector3.ProjectOnPlane(over - under, up) / rise;
                foreach (var v in piece)
                    stem.Radius = Mathf.Max(stem.Radius, Vector3.ProjectOnPlane(v - stem.Center, up).magnitude);
                stems.Add(stem);
            }
            stems.Sort((a, b) => b.Radius.CompareTo(a.Radius));
            stems.RemoveAll(s => s.Radius < stems[0].Radius * ThinStem);
            if (stems.Count > MostStems) stems.RemoveRange(MostStems, stems.Count - MostStems);
            return stems;
        }

        // 높이 h 테두리의 가운데(두 축으로 잰 폭의 한가운데). 점이 어디에 몰려 있든 같다.
        private static Vector3 RimCenter(List<Vector3> points, Vector3 up, Vector3 right, Vector3 forward, float h)
        {
            Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
            foreach (var v in points)
            {
                if (Mathf.Abs(Vector3.Dot(v, up) - h) > 1e-3f) continue;
                var at = new Vector2(Vector3.Dot(v, right), Vector3.Dot(v, forward));
                min = Vector2.Min(min, at);
                max = Vector2.Max(max, at);
            }
            var mid = (min + max) * .5f;
            return right * mid.x + forward * mid.y + up * h;
        }

        /// <summary>part의 잘린 면(wood 재질)에 나이테가 줄기 가운데를 중심으로 오게 UV를 다시 매긴다.</summary>
        public static void Map(TreeStumpBuilder.Part part, Material wood, Vector3 up, float level, List<Stem> stems)
        {
            if (part.Mesh == null || wood == null || stems.Count == 0) return;
            int sub = System.Array.IndexOf(part.Materials, wood);
            if (sub < 0) return;
            var vertices = part.Mesh.vertices;
            var uvs = new List<Vector4>();
            part.Mesh.GetUVs(0, uvs);
            while (uvs.Count < vertices.Length) uvs.Add(Vector4.zero);
            Axes(up, out var right, out var forward);
            foreach (int i in part.Mesh.GetTriangles(sub))
            {
                float best = float.PositiveInfinity;
                foreach (var stem in stems)
                {
                    var off = vertices[i] - stem.Center - stem.Lean * (Vector3.Dot(vertices[i], up) - level);
                    var at = new Vector2(Vector3.Dot(off, right), Vector3.Dot(off, forward)) / Mathf.Max(1e-4f, stem.Radius);
                    if (at.sqrMagnitude >= best) continue;
                    best = at.sqrMagnitude;
                    uvs[i] = Uv(at);
                }
            }
            part.Mesh.SetUVs(0, uvs);
        }

        /// <summary>면(법선 up) 위의 두 축. 나이테의 갈라진 금이 같은 쪽을 보도록 모두 이것을 쓴다.</summary>
        public static void Axes(Vector3 up, out Vector3 right, out Vector3 forward)
        {
            right = Vector3.ProjectOnPlane(Mathf.Abs(up.x) < .9f ? Vector3.right : Vector3.forward, up).normalized;
            forward = Vector3.Cross(up, right);
        }

        /// <summary>줄기 가운데에서 잰 자리(가장자리 = 길이 1)를 무늬의 UV로.</summary>
        public static Vector4 Uv(Vector2 at) => new Vector4(.5f + at.x * .5f, .5f + at.y * .5f, 0f, 0f);

        private static Texture2D _texture;

        /// <summary>나이테 무늬. 처음 쓸 때 한 번 그려 모든 나무가 같이 쓴다.</summary>
        public static Texture2D Texture()
        {
            if (_texture != null) return _texture;
            var pixels = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    pixels[y * Size + x] = Shade((x + .5f) / Size * 2f - 1f, (y + .5f) / Size * 2f - 1f);
            _texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true)
            {
                name = "Wood rings",
                wrapMode = TextureWrapMode.Clamp,
                // 비스듬히 봐도 나이테가 뭉개지지 않게.
                anisoLevel = 4,
            };
            _texture.SetPixels(pixels);
            _texture.Apply(true, true);
            return _texture;
        }

        private static readonly Color Pale = new Color(.82f, .66f, .45f), Late = new Color(.56f, .37f, .20f), Heart = new Color(.68f, .47f, .28f);
        // 가운데에서 밖으로 갈라진 금: 방향(라디안), 시작·끝(반지름 비율).
        private static readonly Vector3[] Cracks =
        {
            new Vector3(.5f, .05f, .62f), new Vector3(2.4f, .12f, .8f), new Vector3(3.9f, .03f, .45f), new Vector3(5.3f, .3f, .92f),
        };

        /// <summary>단면 가운데가 (0, 0), 줄기 가장자리가 길이 1인 자리의 색.</summary>
        internal static Color Shade(float x, float y)
        {
            float r = Mathf.Sqrt(x * x + y * y), a = Mathf.Atan2(y, x);
            // 나이테는 완전한 동그라미가 아니라 조금씩 찌그러지고 간격도 다르다.
            float bent = r * (1f + .035f * Mathf.Sin(a * 2f + .7f) + .025f * Mathf.Sin(a * 3f + 2.1f) + .012f * Mathf.Sin(a * 7f + 4f))
                + .03f * (Noise(x * 4f, y * 4f) - .5f);
            float ring = bent * 11f + .5f * Mathf.Sin(bent * 13f);
            float band = ring - Mathf.Floor(ring);
            // 안쪽은 천천히 짙어지고 바깥 끝에서 뚝 끊기는 나이테 줄.
            float late = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.35f, .88f, band)) * (1f - Mathf.InverseLerp(.92f, 1f, band));
            var color = Color.Lerp(Pale, Heart, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.15f, .6f, bent)));
            color = Color.Lerp(color, Late, late * (.45f + .3f * Noise(ring * .9f + 20f, a * 1.5f + 7f)));
            // 잔결: 가운데에서 밖으로 뻗는 가는 줄과 도끼로 벤 거친 얼룩.
            float shade = 1f + .1f * (Noise(a * 38f + 300f, r * 5f) - .5f) + .12f * (Noise(x * 22f + 50f, y * 22f + 50f) - .5f);
            foreach (var crack in Cracks)
            {
                if (r < crack.y || r > crack.z) continue;
                float way = Mathf.Repeat(a - crack.x + .12f * Mathf.Sin(r * 14f + crack.x) + Mathf.PI, Mathf.PI * 2f) - Mathf.PI;
                float width = .016f * Mathf.Sin(Mathf.InverseLerp(crack.y, crack.z, r) * Mathf.PI);
                shade *= Mathf.Lerp(.45f, 1f, Mathf.InverseLerp(width * .4f, width + .012f, Mathf.Abs(way) * r));
            }
            // 나무껍질에 닿는 가장자리는 짙다.
            shade *= Mathf.Lerp(1f, .72f, Mathf.InverseLerp(.88f, 1f, r));
            color *= shade;
            color.a = 1f;
            return color;
        }

        // 모든 PC에서 같은 부드러운 잡음(0~1).
        private static float Noise(float x, float y)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = Mathf.SmoothStep(0f, 1f, x - ix), fy = Mathf.SmoothStep(0f, 1f, y - iy);
            return Mathf.Lerp(Mathf.Lerp(Hash(ix, iy), Hash(ix + 1, iy), fx), Mathf.Lerp(Hash(ix, iy + 1), Hash(ix + 1, iy + 1), fx), fy);
        }

        private static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }
    }
}
