using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>조리 화면(CookingWindow)에 그리는 불빛과 불꽃.</summary>
    internal static class FireArt
    {
        private static Texture2D _glow;

        /// <summary>가운데가 진하고 가장자리로 갈수록 사라지는 빛(불빛·김). 단색 동그라미를 겹치면 테두리가 보여서 따로 만든다.</summary>
        public static void Glow(Rect rect, Color color)
        {
            if (_glow == null)
            {
                const int size = 64;
                _glow = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                var pixels = new Color[size * size];
                for (int i = 0; i < pixels.Length; i++)
                {
                    float x = (i % size + .5f) / size * 2 - 1, y = (i / size + .5f) / size * 2 - 1;
                    float a = Mathf.Clamp01(1 - Mathf.Sqrt(x * x + y * y));
                    pixels[i] = new Color(1, 1, 1, a * a * (3 - 2 * a));
                }
                _glow.SetPixels(pixels);
                _glow.Apply(false, true);
            }
            var old = GUI.color;
            GUI.color = old * color;
            GUI.DrawTexture(rect, _glow);
            GUI.color = old;
        }

        /// <summary>미리 만들어 둔 불꽃 48장(Station/Flames, 8×6)을 돌린다. offset을 달리하면 불꽃마다 다르게 움직인다.</summary>
        public static void Flame(Texture2D sheet, Rect rect, int offset)
        {
            if (sheet == null) return;
            const int cols = 8, rows = 6;
            int frame = ((int)(Time.unscaledTime * 28f) + offset) % (cols * rows);
            GUI.DrawTextureWithTexCoords(rect, sheet, new Rect(frame % cols / (float)cols, 1f - (frame / cols + 1f) / rows, 1f / cols, 1f / rows), true);
        }
    }
}
