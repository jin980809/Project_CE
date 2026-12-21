using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 채팅 말풍선 그림(IMGUI). 보낸 말은 꼬리 달린 둥근 말풍선(기장 말풍선과 같은 색), 쓰는 중은 구름.
    /// 흰 그림에 색을 입혀 그리므로 그림 파일이 필요 없다. 자리와 크기는 모두 화면 픽셀(왼쪽 위가 0).
    /// </summary>
    internal static class ChatArt
    {
        internal static readonly Color Paper = new Color(.98f, .96f, .9f, 1f);
        internal static readonly Color Ink = new Color(.16f, .13f, .1f, 1f);
        private static readonly Color CloudEdge = new Color(.42f, .38f, .33f, 1f);

        private const int DotSize = 64, TailWidth = 16, TailHeight = 12;
        private const float Corner = 11f;

        private static Texture2D _dot, _tail;

        /// <summary>화면 높이에 맞춘 배율. 이름표와 같은 식이라 함께 커지고 작아진다.</summary>
        internal static float Scale => Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);

        /// <summary>구름 몸통(body) 밖으로 나가는 몽실몽실한 테두리의 두께.</summary>
        internal static float CloudEdgeSize(float s) => 15f * s;

        /// <summary>구름 아래에서 머리까지 내려오는 작은 동그라미들의 높이.</summary>
        internal static float CloudTailSize(float s) => 20f * s;

        internal static float BubbleTailSize(float s) => 10f * s;

        internal static GUIStyle TextStyle(Font font)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.UpperCenter,
                wordWrap = true,
                // 남이 보낸 <size=999> 같은 태그가 먹지 않게 끈다.
                richText = false,
                padding = new RectOffset(),
                margin = new RectOffset(),
            };
            if (font != null) style.font = font;
            // 글 칸으로도 쓰므로 마우스를 올리거나 입력 중일 때도 같은 색이어야 한다.
            style.normal.textColor = style.hover.textColor = style.active.textColor = style.focused.textColor = Ink;
            return style;
        }

        /// <summary>글에 맞는 크기. 한 줄이 maxWidth를 넘으면 줄을 바꾼다.</summary>
        internal static Vector2 Measure(GUIStyle style, string text, float minWidth, float maxWidth)
        {
            var content = new GUIContent(text);
            float width = Mathf.Clamp(Mathf.Ceil(style.CalcSize(content).x) + 4f, minWidth, maxWidth);
            return new Vector2(width, style.CalcHeight(content, width));
        }

        internal static void Bubble(Rect rect, float tailX, bool tail, float s, float alpha)
        {
            Prepare();
            var old = GUI.color;
            Rounded(new Rect(rect.x + 2f * s, rect.y + 3f * s, rect.width, rect.height), Corner * s, new Color(0f, 0f, 0f, .25f * alpha));
            var paper = new Color(Paper.r, Paper.g, Paper.b, alpha);
            Rounded(rect, Corner * s, paper);
            if (tail)
            {
                float half = BubbleTailSize(s) * .6f;
                // 화면 가장자리에서 말풍선이 밀려도 꼬리는 말풍선에 붙어 있게 한다.
                float x = Mathf.Clamp(tailX, rect.x + Corner * s + half, rect.xMax - Corner * s - half);
                GUI.color = paper;
                GUI.DrawTexture(new Rect(x - half, rect.yMax, half * 2f, BubbleTailSize(s)), _tail);
            }
            GUI.color = old;
        }

        /// <summary>body 둘레에 동그라미를 이어 붙인 구름. tailX는 머리의 가로 자리.</summary>
        internal static void Cloud(Rect body, float tailX, float s)
        {
            Prepare();
            var old = GUI.color;
            // 테두리를 먼저 다 그린 뒤 속을 채워야 동그라미끼리 겹친 자리에 선이 남지 않는다.
            CloudPass(body, tailX, s, 1.6f * s, CloudEdge);
            CloudPass(body, tailX, s, 0f, Paper);
            GUI.color = Paper;
            GUI.DrawTexture(body, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private static void CloudPass(Rect body, float tailX, float s, float grow, Color color)
        {
            GUI.color = color;
            float step = 17f * s;
            int across = Mathf.Max(2, Mathf.RoundToInt(body.width / step));
            int down = Mathf.Max(1, Mathf.RoundToInt(body.height / step));
            for (int i = 0; i <= across; i++)
            {
                float x = Mathf.Lerp(body.x, body.xMax, i / (float)across);
                Dot(x, body.y, Puff(i, s) + grow);
                Dot(x, body.yMax, Puff(i + 1, s) + grow);
            }
            for (int i = 1; i < down; i++)
            {
                float y = Mathf.Lerp(body.y, body.yMax, i / (float)down);
                Dot(body.x, y, Puff(i, s) + grow);
                Dot(body.xMax, y, Puff(i + 1, s) + grow);
            }
            float bottom = body.yMax + CloudEdgeSize(s);
            float tail = Mathf.Clamp(tailX, body.x, body.xMax);
            Dot(tail + 3f * s, bottom + 5f * s, 5f * s + grow);
            Dot(tail, bottom + 15f * s, 3f * s + grow);
        }

        // 크기가 번갈아 달라야 구름처럼 보인다. 가장 큰 것도 CloudEdgeSize를 넘지 않는다.
        private static float Puff(int i, float s) => (i % 2 == 0 ? 11.5f : 14.5f) * s;

        internal static void Dot(float x, float y, float radius) =>
            GUI.DrawTexture(new Rect(x - radius, y - radius, radius * 2f, radius * 2f), _dot);

        // 반투명으로 사라지므로 겹치는 곳 없이 나눠 그린다: 네 귀퉁이는 동그라미의 1/4씩, 나머지는 사각형 셋.
        private static void Rounded(Rect r, float corner, Color color)
        {
            GUI.color = color;
            corner = Mathf.Min(corner, r.width * .5f, r.height * .5f);
            GUI.DrawTextureWithTexCoords(new Rect(r.x, r.y, corner, corner), _dot, new Rect(0f, .5f, .5f, .5f));
            GUI.DrawTextureWithTexCoords(new Rect(r.xMax - corner, r.y, corner, corner), _dot, new Rect(.5f, .5f, .5f, .5f));
            GUI.DrawTextureWithTexCoords(new Rect(r.x, r.yMax - corner, corner, corner), _dot, new Rect(0f, 0f, .5f, .5f));
            GUI.DrawTextureWithTexCoords(new Rect(r.xMax - corner, r.yMax - corner, corner, corner), _dot, new Rect(.5f, 0f, .5f, .5f));
            GUI.DrawTexture(new Rect(r.x + corner, r.y, r.width - corner * 2f, corner), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.y + corner, r.width, r.height - corner * 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x + corner, r.yMax - corner, r.width - corner * 2f, corner), Texture2D.whiteTexture);
        }

        private static void Prepare()
        {
            if (_dot == null)
            {
                _dot = NewTexture(DotSize, DotSize);
                float half = DotSize * .5f;
                Fill(_dot, (x, y) => half - Vector2.Distance(new Vector2(x, y), new Vector2(half, half)));
            }
            if (_tail == null)
            {
                _tail = NewTexture(TailWidth, TailHeight);
                // 텍스처는 y=0이 아래(뾰족한 끝).
                Fill(_tail, (x, y) => TailWidth * .5f * y / TailHeight - Mathf.Abs(x - TailWidth * .5f) + .5f);
            }
        }

        private static Texture2D NewTexture(int width, int height) =>
            new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };

        private static void Fill(Texture2D texture, System.Func<float, float, float> alpha)
        {
            for (int y = 0; y < texture.height; y++)
                for (int x = 0; x < texture.width; x++)
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(alpha(x + .5f, y + .5f))));
            texture.Apply();
        }
    }
}
