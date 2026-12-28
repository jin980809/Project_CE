using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Shared.UI
{
    /// <summary>
    /// 인게임 UI 리소스(Resources "Shared/UI/Ingame", 프레임·게이지·창 아이콘·미니맵·조작 기호 34장)를 읽어 두고 그린다.
    /// IMGUI의 DrawTexture는 스프라이트 테두리를 모르므로, 모서리가 늘어나지 않게 여기서 9칸으로 나눠 그린다.
    /// 파일이 없으면 null을 돌려서 <see cref="GameUi"/>가 예전 그리기(코드로 칠한 상자)로 돌아가게 한다.
    /// </summary>
    public static class GameSkin
    {
        const string Root = "Shared/UI/Ingame/";

        // 없는 파일도 null로 기억해서 매 프레임 Resources를 다시 뒤지지 않는다.
        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

        public enum Gauge { Health, Stamina, Water, Food, Progress, Effect }

        public static Texture2D Get(string path)
        {
            if (cache.TryGetValue(path, out var tex)) return tex;
            tex = Resources.Load<Texture2D>(Root + path);
            cache[path] = tex;
            return tex;
        }

        // 이어 까는 그림은 가장자리에서 되풀이되게 한다(가져오기 설정과 상관없이).
        static Texture2D Tile(string path)
        {
            var tex = Get(path);
            if (tex != null && tex.wrapMode != TextureWrapMode.Repeat) tex.wrapMode = TextureWrapMode.Repeat;
            return tex;
        }

        public static Texture2D Panel => Get("Frames/Panel");
        /// <summary>창 바탕 판자(이어 깔기).</summary>
        public static Texture2D Planks => Tile("Frames/Planks");
        /// <summary>머리줄 밑 밧줄(가로로 이어 깔기).</summary>
        public static Texture2D Rope => Tile("Frames/Rope");
        public static Texture2D Button => Get("Frames/Button");
        public static Texture2D ButtonActive => Get("Frames/ButtonActive");
        public static Texture2D Slot => Get("Frames/Slot");
        public static Texture2D SlotHover => Get("Frames/SlotHover");
        public static Texture2D SlotSelected => Get("Frames/SlotSelected");
        public static Texture2D Track => Get("Gauges/Track");
        public static Texture2D Bezel => Get("Map/Bezel");
        public static Texture2D MapMask => Get("Map/Mask");

        public static Texture2D Fill(Gauge kind) => Get("Gauges/" + kind);

        /// <summary>창 머리 아이콘: Backpack, Craft, Workbench, Campfire, Distiller, Chest, Map, Party, Dialogue.</summary>
        public static Texture2D Header(string name) => Get("Headers/" + name);

        /// <summary>조작 기호: Plus, Minus, Close, Check, Back, Next.</summary>
        public static Texture2D Control(string name) => Get("Controls/" + name);

        /// <summary>미니맵 표시: Player, Dot, Diamond, Pin.</summary>
        public static Texture2D Marker(string name) => Get("Map/" + name);

        // 9칸 나누기에 쓰는 좌표(매번 배열을 만들지 않으려고 하나를 돌려 쓴다. IMGUI는 메인 스레드에서만 돈다).
        static readonly float[] xs = new float[4], ys = new float[4], us = new float[4], vs = new float[4];

        /// <summary>
        /// 테두리를 원본 픽셀 크기(왼·위·오른·아래)로 받아 9칸으로 그린다. px는 원본 1픽셀을 화면 몇 픽셀로 그릴지.
        /// 상자가 테두리 합보다 작으면 테두리를 줄여서 맞춘다. Repaint에서만 부른다.
        /// </summary>
        public static void Nine(Rect r, Texture2D tex, float left, float top, float right, float bottom, float px, Color color)
        {
            if (tex == null || r.width <= 0 || r.height <= 0) return;
            if (left + right > 0) px = Mathf.Min(px, r.width / (left + right));
            if (top + bottom > 0) px = Mathf.Min(px, r.height / (top + bottom));
            float w = tex.width, h = tex.height;
            xs[0] = r.x; xs[1] = r.x + left * px; xs[2] = r.xMax - right * px; xs[3] = r.xMax;
            ys[0] = r.y; ys[1] = r.y + top * px; ys[2] = r.yMax - bottom * px; ys[3] = r.yMax;
            // 조각이 맞닿는 곳이 픽셀 중간에 걸리면 1px 틈이 벌어져 뒤 배경이 세로줄로 비친다(12-28). 정수 픽셀에서 만나게 한다.
            xs[1] = Mathf.Clamp(Mathf.Round(xs[1]), xs[0], xs[3]); xs[2] = Mathf.Clamp(Mathf.Round(xs[2]), xs[1], xs[3]);
            ys[1] = Mathf.Clamp(Mathf.Round(ys[1]), ys[0], ys[3]); ys[2] = Mathf.Clamp(Mathf.Round(ys[2]), ys[1], ys[3]);
            // 텍스처 v는 아래에서 위라서 화면 위쪽 칸이 v 1 쪽이다.
            us[0] = 0; us[1] = left / w; us[2] = 1 - right / w; us[3] = 1;
            vs[0] = 1; vs[1] = 1 - top / h; vs[2] = bottom / h; vs[3] = 0;

            var old = GUI.color;
            GUI.color = old * color;
            for (int j = 0; j < 3; j++)
            {
                float y0 = ys[j], y1 = ys[j + 1];
                if (y1 - y0 <= .01f) continue;
                for (int i = 0; i < 3; i++)
                {
                    float x0 = xs[i], x1 = xs[i + 1];
                    if (x1 - x0 <= .01f) continue;
                    GUI.DrawTextureWithTexCoords(new Rect(x0, y0, x1 - x0, y1 - y0), tex,
                        new Rect(us[i], vs[j + 1], us[i + 1] - us[i], vs[j] - vs[j + 1]), true);
                }
            }
            GUI.color = old;
        }

        /// <summary>그림을 늘이지 않고 왼쪽 위부터 이어 깐다. px는 원본 1픽셀을 화면 몇 픽셀로 그릴지. Repaint에서만 부른다.</summary>
        public static void Tiled(Rect r, Texture2D tex, float px, Color color)
        {
            if (tex == null || px <= 0 || r.width <= 0 || r.height <= 0) return;
            float w = r.width / (tex.width * px), h = r.height / (tex.height * px);
            var old = GUI.color;
            GUI.color = old * color;
            GUI.DrawTextureWithTexCoords(r, tex, new Rect(0, 1 - h, w, h), true);
            GUI.color = old;
        }

        /// <summary>테두리 없는 그림을 그대로(창 아이콘·조작 기호·미니맵 테두리). color로 물들인다.</summary>
        public static void Draw(Rect r, Texture2D tex, Color color)
        {
            if (tex == null || r.width <= 0 || r.height <= 0) return;
            GUI.DrawTexture(r, tex, ScaleMode.ScaleToFit, true, 0, color, 0, 0);
        }
    }
}
