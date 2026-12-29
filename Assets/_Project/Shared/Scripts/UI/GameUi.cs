using UnityEngine;

namespace ProjectCE.Shared.UI
{
    /// <summary>
    /// 인게임 IMGUI 창들이 같이 쓰는 모양(12-22 뗏목 시안: 어두운 나무판 + 통나무·밧줄 틀 + 주황 판자 버튼).
    /// 기능마다 따로 색과 상자를 그리면 창끼리 모양이 달라져서, 상자·버튼·제목·키 안내·탭을 여기 한 곳에서 그린다.
    /// 크기는 720 높이 기준 값에 <see cref="Scale"/>을 곱해 쓴다.
    /// </summary>
    public static class GameUi
    {
        // ---- 화면을 통째로 가린 것(로딩 화면)

        static readonly System.Collections.Generic.HashSet<Object> covers = new System.Collections.Generic.HashSet<Object>();

        /// <summary>
        /// 로딩 화면이 게임 화면을 덮고 있다. 게임 HUD(OnGUI)는 로딩 화면(Canvas)보다 늘 위에 그려지므로,
        /// 이때는 HUD마다 그리지 않는다(12-22 피드백: 로딩이 끝나기 전에 HUD가 먼저 보였다).
        /// </summary>
        public static bool Covered => covers.Count > 0;

        /// <summary>화면을 덮는 쪽이 켜질 때 on, 사라질 때 off로 부른다.</summary>
        public static void Cover(Object screen, bool on)
        {
            if (on) covers.Add(screen);
            else covers.Remove(screen);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCovers() => covers.Clear();

        // ---- 색 (시안에서 뽑은 값)

        public static readonly Color Paper = new Color(242 / 255f, 238 / 255f, 227 / 255f);
        public static readonly Color Muted = new Color(200 / 255f, 194 / 255f, 178 / 255f);
        public static readonly Color Faint = new Color(200 / 255f, 194 / 255f, 178 / 255f, .7f);
        public static readonly Color Gold = new Color(242 / 255f, 201 / 255f, 76 / 255f);
        public static readonly Color GoldLine = new Color(205 / 255f, 160 / 255f, 102 / 255f, .6f);
        public static readonly Color Ink = new Color(30 / 255f, 22 / 255f, 8 / 255f);
        public static readonly Color Slot = new Color(27 / 255f, 17 / 255f, 10 / 255f, .8f);
        public static readonly Color SlotHover = new Color(.29f, .19f, .115f, .92f);
        public static readonly Color Danger = new Color(.88f, .36f, .3f);
        public static readonly Color Good = new Color(.53f, .77f, .38f);

        /// <summary>화면 높이 720 기준 배율.</summary>
        public static float Scale => Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);

        // 리소스 프레임의 9칸 테두리(원본 픽셀, Ingame-Guide.md 표).
        const float PanelBorder = 52, ButtonBorder = 24, SlotBorder = 17, TrackBorder = 24, FillBorder = 18;
        // 게이지 Track 원본 높이와, 채움을 넣는 안쪽 여백(원본 픽셀).
        const float TrackHeight = 40, TrackInset = 4;
        // 뗏목 틀(12-22): 통나무가 상자 가장자리에 걸치도록 틀을 이만큼 밖으로 넓혀 그린다. 안쪽으로는 6 정도만 덮어 내용과 겹치지 않는다.
        const float FrameOut = 8, PlankScale = .5f, RopeHeight = 4;

        static Texture2D panel, gold, goldHover;
        static GUIStyle label, bold;
        static readonly GUIContent content = new GUIContent();

        /// <summary>상자 바탕(위 밝게 → 아래 어둡게).</summary>
        public static Texture2D PanelTexture => panel ? panel : panel = Vertical(new Color(74 / 255f, 48 / 255f, 31 / 255f, .95f), new Color(56 / 255f, 36 / 255f, 23 / 255f, .95f), new Color(40 / 255f, 25 / 255f, 16 / 255f, .95f));

        static Texture2D GoldTexture => gold ? gold : gold = Vertical(Hex(0xf7e08a), Hex(0xe2b546), Hex(0xa97e1c));
        static Texture2D GoldHoverTexture => goldHover ? goldHover : goldHover = Vertical(Hex(0xfff0a8), Hex(0xf2c94c), Hex(0xb18a1e));

        // ---- 글자

        static Font font, boldFont;
        static bool fontsLoaded;

        /// <summary>
        /// 인게임 글꼴(Pretendard, 아웃게임과 같음). 글꼴을 안 주면 유니티 기본 글꼴 + 윈도우 한글 글꼴로 나와 화면마다 달랐다(12-22).
        /// 굵은 글자는 FontStyle.Bold(번지게 두껍게) 대신 <see cref="BoldFont"/>를 쓴다.
        /// </summary>
        public static Font Font { get { LoadFonts(); return font; } }
        public static Font BoldFont { get { LoadFonts(); return boldFont; } }

        static void LoadFonts()
        {
            if (fontsLoaded) return;
            fontsLoaded = true;
            font = Resources.Load<Font>("Shared/Fonts/Pretendard-Regular");
            boldFont = Resources.Load<Font>("Shared/Fonts/Pretendard-Bold");
            if (font == null || boldFont == null) Debug.LogWarning("[GameUi] Pretendard 글꼴을 찾지 못해 기본 글꼴로 그립니다.");
        }

        /// <summary>그림자 있는 글자. align 기본은 가운데.</summary>
        public static void Text(Rect r, string text, float size, Color color, TextAnchor align = TextAnchor.MiddleCenter, bool isBold = false, bool wrap = false)
        {
            var style = Style(size, align, isBold, wrap);
            if (color.a > .2f)
            {
                style.normal.textColor = new Color(0, 0, 0, .7f * color.a);
                GUI.Label(new Rect(r.x, r.y + Scale, r.width, r.height), text, style);
            }
            style.normal.textColor = color;
            GUI.Label(r, text, style);
        }

        /// <summary>그림자 없는 글자(금색 버튼 위 등).</summary>
        public static void Flat(Rect r, string text, float size, Color color, TextAnchor align = TextAnchor.MiddleCenter, bool isBold = false)
        {
            var style = Style(size, align, isBold, false);
            style.normal.textColor = color;
            GUI.Label(r, text, style);
        }

        public static float TextWidth(string text, float size, bool isBold = false)
        {
            content.text = text;
            return Style(size, TextAnchor.MiddleLeft, isBold, false).CalcSize(content).x;
        }

        public static float TextHeight(string text, float size, float width)
        {
            content.text = text;
            return Style(size, TextAnchor.UpperLeft, false, true).CalcHeight(content, width);
        }

        static GUIStyle Style(float size, TextAnchor align, bool isBold, bool wrap)
        {
            if (label == null)
            {
                label = new GUIStyle(GUI.skin.label) { font = Font, padding = new RectOffset(), margin = new RectOffset(), clipping = TextClipping.Overflow, richText = false };
                bold = new GUIStyle(label) { font = BoldFont };
            }
            var style = isBold ? bold : label;
            style.fontSize = Mathf.Max(8, Mathf.RoundToInt(size * Scale));
            style.alignment = align;
            style.wordWrap = wrap;
            return style;
        }


        // ---- 화면 가운데 안내 줄

        static readonly System.Collections.Generic.List<(string text, bool key)> promptParts = new System.Collections.Generic.List<(string, bool)>();

        /// <summary>
        /// 상호작용 안내 한 줄(예: "[E] 토끼 줍기   [G] 내려놓기"). 시안 23처럼 어두운 알약 위에 [키]는 키 모양으로 그린다.
        /// 기능마다 글자만 넘기면 되도록 "[...]"를 여기서 나눈다. center는 줄의 가운데.
        /// </summary>
        public static void Prompt(Vector2 center, string line, float size = 13, float alpha = 1f)
        {
            if (string.IsNullOrEmpty(line)) return;
            float s = Scale, gap = 5 * s, padX = 12 * s, h = (size + 14) * s;
            // 줄바꿈이 있으면 줄마다 따로 그린다.
            int nl = line.IndexOf('\n');
            if (nl >= 0)
            {
                Prompt(new Vector2(center.x, center.y - h * .55f), line.Substring(0, nl), size, alpha);
                float first = promptWidth;
                Prompt(new Vector2(center.x, center.y + h * .55f), line.Substring(nl + 1), size, alpha);
                promptWidth = Mathf.Max(first, promptWidth);
                return;
            }

            promptParts.Clear();
            int i = 0;
            while (i < line.Length)
            {
                int open = line.IndexOf('[', i), close = open >= 0 ? line.IndexOf(']', open + 1) : -1;
                if (open < 0 || close < 0)
                {
                    promptParts.Add((line.Substring(i).Trim(), false));
                    break;
                }
                if (open > i) promptParts.Add((line.Substring(i, open - i).Trim(), false));
                promptParts.Add((line.Substring(open + 1, close - open - 1), true));
                i = close + 1;
            }

            float total = 0;
            foreach (var (text, key) in promptParts)
            {
                if (text.Length == 0) continue;
                total += (key ? KeyCapWidth(text, size - 2) : TextWidth(text, size, true)) + gap;
            }
            total = Mathf.Max(0, total - gap);
            var pill = new Rect(center.x - total * .5f - padX, center.y - h * .5f, total + padX * 2, h);
            promptWidth = pill.width;
            var old = GUI.color;
            GUI.color = new Color(1, 1, 1, alpha);
            if (Event.current.type == EventType.Repaint)
            {
                Rounded(new Rect(pill.x, pill.y + 2 * s, pill.width, pill.height), new Color(0, 0, 0, .3f), h * .5f);
                Rounded(pill, new Color(28 / 255f, 17 / 255f, 10 / 255f, .84f), h * .5f);
                Rounded(pill, Texture2D.whiteTexture, GoldLine, h * .5f, Mathf.Max(1, s));
            }

            float x = pill.x + padX;
            foreach (var (text, key) in promptParts)
            {
                if (text.Length == 0) continue;
                if (key)
                {
                    x += KeyCap(new Vector2(x, center.y), text, size - 2) + gap;
                }
                else
                {
                    float w = TextWidth(text, size, true);
                    Text(new Rect(x, pill.y, w + 2 * s, pill.height), text, size, Paper, TextAnchor.MiddleLeft, true);
                    x += w + gap;
                }
            }
            GUI.color = old;
        }

        // ---- 화면 아래 안내 줄(12-28): 기능마다 따로 그려도 서로 겹치지 않게 한다

        struct HintRow
        {
            public string Owner;
            public int Frame;
            public float Top, Bottom, Left, Right;
        }

        // QuickbarTop은 퀵슬롯 위에 뜨는 고른 아이템 이름(아래에서 90~106)까지 비운 높이.
        const float HintGap = 4, QuickbarTop = 108;
        // 마지막에 그린 Prompt 알약의 너비.
        static float promptWidth;
        static readonly System.Collections.Generic.List<HintRow> hintRows = new System.Collections.Generic.List<HintRow>();

        /// <summary>
        /// 화면 아래 가운데에 쓰는 안내 한 줄. 원하는 자리(center)에 이번 프레임의 다른 안내가 있으면 그 바로 아래로,
        /// 퀵슬롯에 닿으면 위로 비켜 그린다. owner는 안내를 내는 기능 이름(같은 기능이 다시 그리면 제 자리를 그대로 쓴다).
        /// </summary>
        public static void HintPrompt(string owner, Vector2 center, string line, float size = 13)
        {
            if (string.IsNullOrEmpty(line) || Event.current.type != EventType.Repaint) return;
            float s = Scale, h = (size + 14) * s;
            // 줄바꿈이 있으면 Prompt가 두 알약으로 나눠 그린다.
            if (line.IndexOf('\n') >= 0) h *= 2.1f;
            float y = FreeHintRow(owner, center.y, h, 1);
            if (y + h * .5f > Mathf.Max(center.y + h * .5f, Screen.height - QuickbarTop * s)) y = FreeHintRow(owner, center.y, h, -1);
            Prompt(new Vector2(center.x, y), line, size);
            ClaimHintRow(owner, center.x, promptWidth, y - h * .5f, y + h * .5f);
        }

        // y에서 시작해 way(1 아래, -1 위) 쪽으로 처음 비는 자리의 가운데.
        static float FreeHintRow(string owner, float y, float h, int way)
        {
            float gap = HintGap * Scale;
            // 비킨 자리에서 또 걸릴 수 있어 줄 수만큼 되풀이한다.
            for (int pass = 0; pass <= hintRows.Count; pass++)
            {
                bool moved = false;
                foreach (var row in hintRows)
                {
                    if (row.Frame != Time.frameCount || row.Owner == owner) continue;
                    if (y - h * .5f >= row.Bottom || y + h * .5f <= row.Top) continue;
                    y = way > 0 ? row.Bottom + gap + h * .5f : row.Top - gap - h * .5f;
                    moved = true;
                }
                if (!moved) break;
            }
            return y;
        }

        // 동그란 E가 아래 안내 글자에 걸리면 그 위로 올린다. area는 E와 설명이 차지하는 자리, 돌려주는 값은 옮길 높이(0 이하).
        // E가 안내보다 먼저 그려지기도 해서 지난 프레임의 자리까지 본다.
        static float LiftOffHints(Rect area)
        {
            float gap = HintGap * Scale, y = area.y;
            for (int pass = 0; pass <= hintRows.Count; pass++)
            {
                bool moved = false;
                foreach (var row in hintRows)
                {
                    if (Time.frameCount - row.Frame > 1 || area.xMax <= row.Left || area.x >= row.Right) continue;
                    if (y >= row.Bottom || y + area.height <= row.Top) continue;
                    y = row.Top - gap - area.height;
                    moved = true;
                }
                if (!moved) break;
            }
            return y - area.y;
        }

        static void ClaimHintRow(string owner, float x, float width, float top, float bottom)
        {
            var row = new HintRow { Owner = owner, Frame = Time.frameCount, Top = top, Bottom = bottom, Left = x - width * .5f, Right = x + width * .5f };
            int at = hintRows.FindIndex(r => r.Owner == owner);
            if (at < 0) hintRows.Add(row);
            else hintRows[at] = row;
        }

        // ---- 진행 표시(12-23: 먹기·채집·제작·설치·회수가 모두 같은 모양)

        const float WorkBarWidth = 220, WorkBarHeight = 18, WorkBarGap = 5;
        static int workFrame = -10;

        /// <summary>진행 표시가 떠 있다. 바로 아래 줄에 쓰는 안내(허리에 매단 것 등)는 이때 자리를 비켜 준다.</summary>
        public static bool WorkShown => Time.frameCount - workFrame <= 1;

        /// <summary>
        /// 하는 일을 알약(<see cref="Prompt"/>)으로, 그 밑에 진행 막대를 그린다. 퍼센트는 막대 가운데에 나오므로 line에 적지 않는다.
        /// center는 알약의 가운데.
        /// </summary>
        public static void WorkProgress(Vector2 center, string line, float progress01, float size = 13)
        {
            if (Event.current.type != EventType.Repaint) return;
            workFrame = Time.frameCount;
            float s = Scale, w = WorkBarWidth * s;
            float half = (size + 14) * s * .5f;
            Prompt(center, line, size);
            ClaimHintRow("work", center.x, Mathf.Max(promptWidth, w), center.y - half, center.y + half + (WorkBarGap + WorkBarHeight) * s);
            ProgressBar(new Rect(center.x - w * .5f, center.y + (size + 14) * s * .5f + WorkBarGap * s, w, WorkBarHeight * s), progress01, Color.white);
        }

        /// <summary>진행 막대 하나. 퍼센트를 막대 한가운데에 쓴다. Repaint에서만 그린다.</summary>
        public static void ProgressBar(Rect r, float progress01, Color tint)
        {
            if (Event.current.type != EventType.Repaint) return;
            progress01 = Mathf.Clamp01(progress01);
            Gauge(r, GameSkin.Gauge.Progress, progress01, tint);
            Text(r, Percent(progress01), Mathf.Min(12, r.height / Scale * .66f), Paper, TextAnchor.MiddleCenter, true);
        }

        // 매 프레임 글자를 새로 만들지 않게 0~100%를 한 번씩만 만든다.
        static readonly string[] percents = new string[101];

        static string Percent(float value01)
        {
            int i = Mathf.RoundToInt(value01 * 100);
            return percents[i] ??= i + "%";
        }

        // ---- 상자

        /// <summary>화면 전체를 어둡게.</summary>
        public static void Backdrop(float alpha = .45f)
        {
            if (Event.current.type == EventType.Repaint) Solid(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, alpha));
        }

        /// <summary>그림자 + 나무판 바탕 + 통나무 틀. goldEdge를 끄면 틀 없는 나무색 상자.</summary>
        public static void Panel(Rect r, bool goldEdge = true)
        {
            if (Event.current.type != EventType.Repaint) return;
            float s = Scale, radius = 13 * s;
            Rounded(new Rect(r.x - s, r.y + 3 * s, r.width + 2 * s, r.height + 3 * s), new Color(0, 0, 0, .35f), radius + s);
            // 판자는 늘이지 않고 이어 깔아서 상자 크기가 달라도 나뭇결 굵기가 같다. 틀을 빼 달라는 곳(보조 상자)은 아래 칠하기를 쓴다.
            var frame = goldEdge ? GameSkin.Panel : null;
            if (frame != null)
            {
                var planks = GameSkin.Planks;
                if (planks != null) GameSkin.Tiled(r, planks, PlankScale * s, Color.white);
                else Rounded(r, PanelTexture, Color.white, 0, 0);
                float o = FrameOut * s;
                GameSkin.Nine(new Rect(r.x - o, r.y - o, r.width + o * 2, r.height + o * 2), frame, PanelBorder, PanelBorder, PanelBorder, PanelBorder, .42f * s, Color.white);
                return;
            }
            Rounded(r, PanelTexture, Color.white, radius, 0);
            if (goldEdge) Rounded(r, Texture2D.whiteTexture, GoldLine, radius, Mathf.Max(1, s));
            Solid(new Rect(r.x + radius, r.y + 1.5f * s, r.width - radius * 2, Mathf.Max(1, s)), new Color(1, 1, 1, .14f));
        }


        /// <summary>
        /// 기능 창(가방·제작·보관함 등)이 쓰던 네모 칠하기를 시안 모양으로 바꿔 그린다.
        /// 머리줄(header)은 옅은 바탕에 밧줄 밑줄, 칸(slot)은 둥근 칸에 옅은 테두리, 나머지는 둥근 모서리만.
        /// 기능마다 칠하던 색은 그대로 두고 모양만 맞추려고 둔다.
        /// </summary>
        public static void WindowFill(Rect r, Color color, bool header, bool slot)
        {
            if (Event.current.type != EventType.Repaint || r.width <= 0 || r.height <= 0) return;
            float s = Scale;
            if (header)
            {
                Rounded(r, new Color(1, 1, 1, .035f), 6 * s);
                RopeLine(r.x + 4 * s, r.yMax - RopeHeight * .5f * s, r.width - 8 * s);
                return;
            }

            // 칸은 리소스 칸 프레임으로. 기능마다 칠하던 색이 밝으면(마우스가 올라간 칸) 밝은 칸 그림을 쓴다.
            if (slot && GameSkin.Slot != null && r.height > 8 * s)
            {
                Well(r, color.grayscale > .14f);
                return;
            }
            float radius = Mathf.Min(6 * s, r.height * .5f, r.width * .5f);
            Rounded(r, color, radius);
            if (slot && r.height > 8 * s) Rounded(r, Texture2D.whiteTexture, new Color(1, 1, 1, .07f), radius, Mathf.Max(1, s));
        }
        /// <summary>머리줄 밑 밧줄 한 줄(그림이 없으면 가는 선). y는 줄의 가운데.</summary>
        public static void RopeLine(float x, float y, float width)
        {
            float s = Scale;
            var rope = GameSkin.Rope;
            if (rope != null) GameSkin.Tiled(new Rect(x, y - RopeHeight * .5f * s, width, RopeHeight * s), rope, RopeHeight * s / rope.height, Color.white);
            else Solid(new Rect(x, y, width, Mathf.Max(1, s)), GoldLine);
        }

        /// <summary>상자 안의 움푹한 칸(슬롯·목록 바탕).</summary>
        public static void Well(Rect r, bool hover = false, bool selected = false)
        {
            if (Event.current.type != EventType.Repaint) return;
            float s = Scale, radius = 6 * s;
            var frame = selected ? GameSkin.SlotSelected : hover ? GameSkin.SlotHover : GameSkin.Slot;
            if (frame != null)
            {
                GameSkin.Nine(r, frame, SlotBorder, SlotBorder, SlotBorder, SlotBorder, .4f * s, Color.white);
                return;
            }
            Rounded(r, hover ? SlotHover : Slot, radius);
            Rounded(r, Texture2D.whiteTexture, selected ? Gold : new Color(1, 1, 1, .08f), radius, Mathf.Max(1, s));
        }

        /// <summary>가운데 제목과 양옆 금색 줄("— 메뉴 —").</summary>
        public static void Title(Rect r, string text, float size = 15)
        {
            Text(r, text, size, Paper, TextAnchor.MiddleCenter, true);
            if (Event.current.type != EventType.Repaint) return;
            float s = Scale, w = TextWidth(text, size, true), line = 22 * s;
            Solid(new Rect(r.center.x - w * .5f - 8 * s - line, r.center.y, line, Mathf.Max(1, s)), GoldLine);
            Solid(new Rect(r.center.x + w * .5f + 8 * s, r.center.y, line, Mathf.Max(1, s)), GoldLine);
        }

        /// <summary>왼쪽 정렬 머리글(창 머리줄용) + 아래 가는 줄.</summary>
        public static void Header(Rect r, string text, float size = 14)
        {
            Text(r, text, size, Paper, TextAnchor.MiddleLeft, true);
            if (Event.current.type == EventType.Repaint) RopeLine(r.x, r.yMax, r.width);
        }

        // ---- 버튼

        public enum ButtonKind { Primary, Secondary }

        /// <summary>
        /// 금색 채움(Primary) · 어두운 바탕 금색 테두리(Secondary) · 붉은 테두리(Danger). focus는 방향키로 고른 상태.
        /// 눌렸으면 true.
        /// </summary>
        public static bool Button(Rect r, string text, ButtonKind kind = ButtonKind.Secondary, bool enabled = true, bool focus = false, float size = 12)
        {
            var e = Event.current;
            bool hover = enabled && r.Contains(e.mousePosition);
            bool lit = enabled && (hover || focus);
            if (e.type == EventType.Repaint)
            {
                float s = Scale, radius = 7 * s;
                float a = enabled ? 1 : .45f;
                Rounded(new Rect(r.x, r.y + 2 * s, r.width, r.height), new Color(0, 0, 0, .35f * a), radius);
                var frame = kind == ButtonKind.Primary ? GameSkin.ButtonActive : GameSkin.Button;
                if (frame != null)
                {
                    // 리소스 버튼: 주 버튼은 주황 칠 판자, 나머지는 나무 판자. 마우스가 올라가면 밝힌다.
                    var tint = Color.white;
                    if (lit) tint = new Color(tint.r * 1.18f, tint.g * 1.18f, tint.b * 1.18f);
                    tint.a = a;
                    GameSkin.Nine(r, frame, ButtonBorder, ButtonBorder, ButtonBorder, ButtonBorder, .3f * s, tint);
                }
                else if (kind == ButtonKind.Primary)
                {
                    Rounded(r, lit ? GoldHoverTexture : GoldTexture, new Color(1, 1, 1, a), radius, 0);
                    Rounded(r, Texture2D.whiteTexture, new Color(1, 1, 1, (lit ? .55f : .3f) * a), radius, Mathf.Max(1, s));
                }
                else
                {
                    var edge = lit ? Gold : GoldLine;
                    Rounded(r, lit ? SlotHover : Slot, radius);
                    Rounded(r, Texture2D.whiteTexture, new Color(edge.r, edge.g, edge.b, edge.a * a), radius, Mathf.Max(1, s));
                }
            }
            // 리소스 주 버튼은 짙은 주황이라 밝은 글자, 예전 금색 버튼은 검은 글자.
            if (kind == ButtonKind.Primary && GameSkin.ButtonActive != null) Text(r, text, size, enabled ? Paper : Faint, TextAnchor.MiddleCenter, true);
            else if (kind == ButtonKind.Primary) Flat(r, text, size, enabled ? Ink : new Color(Ink.r, Ink.g, Ink.b, .6f), TextAnchor.MiddleCenter, true);
            else Text(r, text, size, enabled ? Paper : Faint, TextAnchor.MiddleCenter, true);
            return enabled && Hit(r);
        }

        // 그림 위의 투명 버튼. 모든 인게임 버튼이 여기를 거쳐 같은 소리를 낸다.
        static bool Hit(Rect r)
        {
            if (!GUI.Button(r, GUIContent.none, GUIStyle.none)) return false;
            UiSound.Click();
            return true;
        }

        /// <summary>누르기는 부르는 쪽이 따로 처리하는 주 버튼 모양(제작 창의 만들기).</summary>
        public static void PrimaryFace(Rect r, string text, bool lit, float size)
        {
            if (Event.current.type != EventType.Repaint) return;
            var tint = lit ? new Color(1.18f, 1.18f, 1.18f) : Color.white;
            if (GameSkin.ButtonActive != null) GameSkin.Nine(r, GameSkin.ButtonActive, ButtonBorder, ButtonBorder, ButtonBorder, ButtonBorder, .3f * Scale, tint);
            Text(r, text, size, Paper, TextAnchor.MiddleCenter, true);
        }

        static Texture2D vignette;

        /// <summary>모델 미리보기 위에 덮는 가장자리 그늘. 단색 바탕이 창에 뚫린 구멍처럼 보이지 않게 가운데만 은은하게 밝힌다.</summary>
        public static void Vignette(Rect r)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (vignette == null)
            {
                const int size = 64;
                vignette = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float d = new Vector2((x + .5f) / size * 2 - 1, (y + .5f) / size * 2 - 1).magnitude;
                        vignette.SetPixel(x, y, new Color(.12f, .06f, .025f, Mathf.SmoothStep(0, .7f, Mathf.InverseLerp(.35f, 1.3f, d))));
                    }
                vignette.Apply(false, true);
            }
            GUI.DrawTexture(r, vignette, ScaleMode.StretchToFill, true);
        }

        /// <summary>마우스가 위에 있는지(게임 화면에는 MouseMove가 오지 않아 그릴 때 본다).</summary>
        public static bool Hover(Rect r) => r.Contains(Event.current.mousePosition);

        /// <summary>오른쪽 위 닫기(X) 단추. 눌렸으면 true.</summary>
        public static bool Close(Rect r)
        {
            bool hover = Hover(r);
            var frame = GameSkin.Button;
            var cross = GameSkin.Control("Close");
            if (frame != null && cross != null)
            {
                if (Event.current.type == EventType.Repaint)
                {
                    var lit = hover ? new Color(1.18f, 1.18f, 1.18f) : Color.white;
                    GameSkin.Nine(r, frame, ButtonBorder, ButtonBorder, ButtonBorder, ButtonBorder, .3f * Scale, lit);
                    float icon = Mathf.Min(r.width, r.height) * .62f;
                    GameSkin.Draw(new Rect(r.center.x - icon * .5f, r.center.y - icon * .5f, icon, icon), cross, hover ? Gold : Paper);
                }
                return Hit(r);
            }
            if (Event.current.type == EventType.Repaint)
            {
                Rounded(r, hover ? SlotHover : Slot, 5 * Scale);
                Rounded(r, Texture2D.whiteTexture, hover ? Gold : GoldLine, 5 * Scale, Mathf.Max(1, Scale));
            }
            Text(r, "X", 11, hover ? Gold : Paper);
            return Hit(r);
        }

        /// <summary>위쪽 탭 한 칸. 고른 탭은 주황 판자. 눌렸으면 true.</summary>
        public static bool Tab(Rect r, string text, bool selected)
        {
            bool hover = Hover(r);
            var frame = selected ? GameSkin.ButtonActive : GameSkin.Button;
            if (frame != null)
            {
                TabFace(r, text, selected, 12);
                return !selected && Hit(r);
            }
            if (Event.current.type == EventType.Repaint)
            {
                float radius = 7 * Scale;
                if (selected) Rounded(r, GoldTexture, Color.white, radius, 0);
                else Rounded(r, hover ? SlotHover : Slot, radius);
                Rounded(r, Texture2D.whiteTexture, selected ? new Color(1, 1, 1, .4f) : GoldLine, radius, Mathf.Max(1, Scale));
            }
            if (selected) Flat(r, text, 12, Ink, TextAnchor.MiddleCenter, true);
            else Text(r, text, 12, hover ? Paper : Muted, TextAnchor.MiddleCenter, true);
            return !selected && Hit(r);
        }

        /// <summary>탭 모양만(누르기는 부르는 쪽이 처리).</summary>
        public static void TabFace(Rect r, string text, bool selected, float size)
        {
            if (Event.current.type != EventType.Repaint) return;
            bool hover = Hover(r);
            var frame = selected ? GameSkin.ButtonActive : GameSkin.Button;
            var tint = hover && !selected ? new Color(1.18f, 1.18f, 1.18f) : Color.white;
            if (frame != null) GameSkin.Nine(r, frame, ButtonBorder, ButtonBorder, ButtonBorder, ButtonBorder, .3f * Scale, tint);
            else Rounded(r, selected ? GoldLine : Slot, 7 * Scale);
            Text(r, text, size, selected || hover ? Paper : Muted, TextAnchor.MiddleCenter, true);
        }

        /// <summary>[ESC] 같은 키 모양. 키 상자 너비를 돌려준다.</summary>
        public static float KeyCap(Vector2 leftCenter, string key, float size = 10) => KeyCapExact(leftCenter, Named(key), size);

        /// <summary>기본 키 이름을 지금 키 이름으로 바꾸는 함수. Shared는 설정을 몰라서 Core(GameKeys)가 넣어 준다.</summary>
        public static System.Func<string, string> KeyName;

        static string Named(string key) => KeyName != null ? KeyName(key) : key;

        /// <summary>KeyCap이 차지할 너비(바뀐 키 이름 기준).</summary>
        public static float KeyCapWidth(string key, float size = 10) => Mathf.Max(18 * Scale, TextWidth(Named(key), size, true) + 10 * Scale);

        /// <summary>적은 글자 그대로의 키 모양.</summary>
        static float KeyCapExact(Vector2 leftCenter, string key, float size)
        {
            float s = Scale, w = Mathf.Max(18 * s, TextWidth(key, size, true) + 10 * s), h = Mathf.Max(16, size + 6) * s;
            var r = new Rect(leftCenter.x, leftCenter.y - h * .5f, w, h);
            if (Event.current.type == EventType.Repaint)
            {
                Rounded(r, Slot, 4 * s);
                Rounded(r, Texture2D.whiteTexture, new Color(Muted.r, Muted.g, Muted.b, .6f), 4 * s, Mathf.Max(1, s));
            }
            Flat(r, key, size, Paper, TextAnchor.MiddleCenter, true);
            return w;
        }

        // ---- 물체 옆 상호작용 키(12-21 피드백: 화면 아래 글자 대신 물체 옆에 동그란 E만)

        static readonly System.Collections.Generic.Dictionary<Transform, Renderer[]> keyRenderers = new System.Collections.Generic.Dictionary<Transform, Renderer[]>();

        /// <summary>
        /// target 물체 옆(카메라에서 본 오른쪽 위)에 동그란 키 표시를 그린다. hold면 "길게 누르기"라 바깥 고리를 하나 더 두른다.
        /// label이 있으면 동그라미 옆에 무엇을 하는지 짧게 적는다(12-22 피드백). 안내 줄에서 뽑을 때는 <see cref="KeyLabel"/>.
        /// 화면 밖이거나 카메라 뒤면 그리지 않고 false. OnGUI 안에서 부른다.
        /// </summary>
        public static bool WorldKey(Transform target, string key = "E", bool hold = false, string label = null)
        {
            if (target == null) return false;
            var cam = Camera.main;
            if (cam == null) return false;
            var bounds = BoundsOf(target);
            // 물체의 위 1/4 높이, 카메라 기준 오른쪽 끝 바로 바깥.
            float side = new Vector2(bounds.extents.x, bounds.extents.z).magnitude;
            var world = bounds.center + Vector3.up * bounds.extents.y * .5f + cam.transform.right * (side + .15f);
            return WorldKey(cam, world, key, hold, label);
        }

        /// <summary>안내 줄의 첫 동작만 짧게 뽑는다. "[E] 장작 넣기 (+2분)   [G] 내려놓기" → "장작 넣기".</summary>
        public static string KeyLabel(string line)
        {
            if (string.IsNullOrEmpty(line)) return null;
            int start = line[0] == '[' ? line.IndexOf(']') + 1 : 0;
            string text = line.Substring(start).Trim();
            foreach (var stop in LabelStops)
            {
                int cut = text.IndexOf(stop, System.StringComparison.Ordinal);
                if (cut > 0) text = text.Substring(0, cut);
            }
            return text.Trim();
        }

        static readonly string[] LabelStops = { "   ", "  ·", " (" };

        // 동그란 표시 옆의 짧은 설명. 오른쪽 자리가 모자라면 왼쪽에 둔다.
        static void WorldLabel(Vector2 center, float radius, string label)
        {
            if (string.IsNullOrEmpty(label)) return;
            var r = WorldLabelRect(center, radius, label);
            float h = r.height;
            Rounded(r, new Color(Ink.r, Ink.g, Ink.b, .78f), h * .5f);
            Text(r, label, 12, Paper, TextAnchor.MiddleCenter, true);
        }

        static Rect WorldLabelRect(Vector2 center, float radius, string label)
        {
            float s = Scale, h = 22 * s, w = TextWidth(label, 12, true) + 16 * s, gap = 5 * s;
            float x = center.x + radius + gap;
            if (x + w > Screen.width - 6 * s) x = center.x - radius - gap - w;
            return new Rect(x, center.y - h * .5f, w, h);
        }

        /// <summary>world 자리에 동그란 키 표시. 물체가 따로 없을 때(물가, 화살 등) 쓴다.</summary>
        public static bool WorldKey(Vector3 world, string key = "E", bool hold = false, string label = null) =>
            Camera.main != null && WorldKey(Camera.main, world, key, hold, label);

        // 동그란 키를 화면 아래로 끌어올 때 멈추는 높이(720 기준 px). 생존 HUD·퀵슬롯을 가리지 않게.
        const float WorldKeyBottom = 134;

        static bool WorldKey(Camera cam, Vector3 world, string key, bool hold, string label)
        {
            var p = cam.WorldToScreenPoint(world);
            if (p.z <= 0) return false;
            var center = new Vector2(p.x, Screen.height - p.y);
            float s = Scale, d = 30 * s;
            // 바뀐 키 이름이 길면(Space 등) 동그라미를 옆으로 늘인 알약 모양으로.
            key = Named(key);
            float wide = Mathf.Max(d, TextWidth(key, 14, true) + 16 * s);
            // 카메라가 낮거나 가까우면(발 앞 물, 덤불 한가운데) 자리가 화면 밖으로 나간다. 예전에는 글자 안내로 돌아갔는데,
            // E 안내는 동그란 E로만 보이게(12-21 피드백) 화면 가장자리 안쪽으로 끌어온다. 아래는 생존 HUD·퀵슬롯 위까지만.
            center.x = Mathf.Clamp(center.x, d, Screen.width - d);
            center.y = Mathf.Clamp(center.y, d, Screen.height - WorldKeyBottom * s);
            if (Event.current.type != EventType.Repaint) return true;
            float ring = hold ? 5 * s : 0, reach = wide * .5f + ring, tall = d * .5f + ring;
            var area = new Rect(center.x - reach, center.y - tall, reach * 2, tall * 2);
            if (!string.IsNullOrEmpty(label))
            {
                var side = WorldLabelRect(center, reach, label);
                area.xMin = Mathf.Min(area.xMin, side.xMin);
                area.xMax = Mathf.Max(area.xMax, side.xMax);
            }
            center.y = Mathf.Max(d, center.y + LiftOffHints(area));
            var r = new Rect(center.x - wide * .5f, center.y - d * .5f, wide, d);
            Rounded(new Rect(r.x, r.y + 2 * s, wide, d), new Color(0, 0, 0, .35f), d * .5f);
            if (hold)
            {
                float o = 5 * s;
                var outer = new Rect(r.x - o, r.y - o, wide + o * 2, d + o * 2);
                Rounded(outer, Texture2D.whiteTexture, new Color(GoldLine.r, GoldLine.g, GoldLine.b, .75f), outer.height * .5f, Mathf.Max(1, 1.5f * s));
            }
            Rounded(r, new Color(Ink.r, Ink.g, Ink.b, .88f), d * .5f);
            Rounded(r, Texture2D.whiteTexture, Gold, d * .5f, Mathf.Max(1, 2 * s));
            Flat(r, key, 14, Paper, TextAnchor.MiddleCenter, true);
            WorldLabel(center, wide * .5f + (hold ? 5 * s : 0), label);
            return true;
        }

        // world가 화면 안이면 GUI 좌표를 돌려준다(카메라 뒤·화면 밖이면 false).
        static bool ScreenOf(Vector3 world, float margin, out Vector2 center)
        {
            center = default;
            var cam = Camera.main;
            if (cam == null) return false;
            var p = cam.WorldToScreenPoint(world);
            if (p.z <= 0) return false;
            center = new Vector2(p.x, Screen.height - p.y);
            return center.x >= -margin && center.y >= -margin && center.x <= Screen.width + margin && center.y <= Screen.height + margin;
        }

        /// <summary>
        /// world 자리에 마우스 그림(누를 단추만 금색)을 동그란 판 위에 그린다. 동그란 E와 같은 크기·모양(12-21 피드백: 나무 베기 같은 클릭 안내).
        /// hold면 "길게 누르기"라 바깥 고리를 하나 더 두른다. 화면 밖이면 false.
        /// </summary>
        public static bool WorldMouse(Vector3 world, bool left = true, bool hold = false, string label = null)
        {
            float s = Scale, d = 30 * s;
            if (!ScreenOf(world, d, out var center)) return false;
            if (Event.current.type != EventType.Repaint) return true;
            var r = new Rect(center.x - d * .5f, center.y - d * .5f, d, d);
            Rounded(new Rect(r.x, r.y + 2 * s, d, d), new Color(0, 0, 0, .35f), d * .5f);
            if (hold)
            {
                float o = 5 * s;
                var outer = new Rect(r.x - o, r.y - o, d + o * 2, d + o * 2);
                Rounded(outer, Texture2D.whiteTexture, new Color(GoldLine.r, GoldLine.g, GoldLine.b, .75f), outer.width * .5f, Mathf.Max(1, 1.5f * s));
            }
            Rounded(r, new Color(Ink.r, Ink.g, Ink.b, .88f), d * .5f);
            Rounded(r, Texture2D.whiteTexture, Gold, d * .5f, Mathf.Max(1, 2 * s));
            MouseGlyph(center, d * .62f, left);
            WorldLabel(center, d * .5f + (hold ? 5 * s : 0), label);
            return true;
        }

        /// <summary>
        /// world 자리에 둥근 진행 고리(0~1)를 그린다. segments가 2 이상이면 한 번 찍을 때마다 차는 칸으로 나눈다.
        /// 가운데에는 누르고 있는 단추를 보여 주는 마우스 그림(12-21 피드백: 나무 손질도를 자르는 자리에). key를 주면 그 키 이름.
        /// </summary>
        public static bool WorldProgressRing(Vector3 world, float progress01, int segments, bool left = true, string key = null)
        {
            float s = Scale, radius = 22 * s;
            if (!ScreenOf(world, radius * 2, out var center)) return false;
            if (Event.current.type != EventType.Repaint) return true;
            progress01 = Mathf.Clamp01(progress01);
            var plate = new Rect(center.x - radius - 7 * s, center.y - radius - 7 * s, (radius + 7 * s) * 2, (radius + 7 * s) * 2);
            Rounded(new Rect(plate.x, plate.y + 2 * s, plate.width, plate.height), new Color(0, 0, 0, .3f), plate.width * .5f);
            Rounded(plate, new Color(Ink.r, Ink.g, Ink.b, .8f), plate.width * .5f);
            Rounded(plate, Texture2D.whiteTexture, GoldLine, plate.width * .5f, Mathf.Max(1, s));
            // 12-21 2차 피드백: 점을 둘러 찍으면 고리가 울퉁불퉁해서, 가장자리를 부드럽게 칠한 고리 그림을 만들어 한 장으로 그린다.
            float half = radius + RingHalfWidth * s;
            GUI.DrawTexture(new Rect(center.x - half, center.y - half, half * 2, half * 2), RingTexture(progress01, segments));
            if (key != null) Flat(plate, Named(key), 16, Paper, TextAnchor.MiddleCenter, true);
            else MouseGlyph(center, radius * 1.05f, left);
            return true;
        }

        const int RingSize = 128;
        const float RingHalfWidth = 3f; // 고리 굵기의 절반(기준 화면 픽셀)
        const float RingRadius = 22f;
        static Texture2D ring;
        static Color32[] ringPixels;
        static int ringStep = -1, ringSegments = -1;

        // 진행 고리 그림(12시에서 시계 방향으로 금색이 찬다). 칸 사이는 틈을 둔다.
        // 진행이 1/256 넘게 바뀌거나 칸 수가 바뀔 때만 다시 칠한다(한 번에 하나만 보이므로 한 장을 돌려 쓴다).
        static Texture2D RingTexture(float progress01, int segments)
        {
            int step = Mathf.RoundToInt(progress01 * 256);
            if (segments < 2 || segments > 40) segments = 0;
            if (ring != null && step == ringStep && segments == ringSegments) return ring;
            if (ring == null)
            {
                ring = new Texture2D(RingSize, RingSize, TextureFormat.RGBA32, false)
                    { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
                ringPixels = new Color32[RingSize * RingSize];
            }
            ringStep = step;
            ringSegments = segments;
            float progress = step / 256f;
            // 그림 좌표는 -1~1. 고리 가운데 반지름과 굵기는 그리는 크기와 같은 비율.
            float outer = RingRadius + RingHalfWidth;
            float mid = RingRadius / outer, halfWidth = (RingHalfWidth - .4f) / outer, px = 2f / RingSize;
            float around = Mathf.PI * 2 * mid, gap = .07f;
            Color track = new Color(1, 1, 1, .18f), fill = Gold;
            for (int y = 0; y < RingSize; y++)
            for (int x = 0; x < RingSize; x++)
            {
                float ux = (x + .5f) / RingSize * 2 - 1, uy = (y + .5f) / RingSize * 2 - 1; // uy는 위쪽이 +
                float d = Mathf.Sqrt(ux * ux + uy * uy);
                float cover = Mathf.Clamp01((halfWidth - Mathf.Abs(d - mid)) / px + .5f);
                float t = Mathf.Atan2(ux, uy) / (Mathf.PI * 2);
                if (t < 0) t += 1;
                if (segments > 0 && cover > 0)
                {
                    float inSeg = t * segments - Mathf.Floor(t * segments);
                    float toEdge = Mathf.Min(inSeg, 1 - inSeg) * around / segments;
                    cover *= Mathf.Clamp01((toEdge - gap * .5f) / px + .5f);
                }
                float filled = Mathf.Clamp01((progress - t) * around / px + .5f);
                if (progress <= 0) filled = 0;
                var c = Color.Lerp(track, fill, filled);
                c.a *= cover;
                ringPixels[y * RingSize + x] = c;
            }
            ring.SetPixels32(ringPixels);
            ring.Apply(false);
            return ring;
        }

        // 마우스 그림: 둥근 몸통, 가운데 세로 금, 누를 단추(왼쪽·오른쪽 위)만 금색.
        static void MouseGlyph(Vector2 center, float height, bool left)
        {
            float s = Scale, w = height * .66f, line = Mathf.Max(1, 1.4f * s);
            var body = new Rect(center.x - w * .5f, center.y - height * .5f, w, height);
            Rounded(body, new Color(Paper.r, Paper.g, Paper.b, .95f), w * .5f);
            // 누를 단추: 몸통 위쪽 절반의 한쪽을 금색으로 덮는다(바깥 모서리는 몸통처럼 둥글게 보이도록 몸통 안쪽만).
            float half = w * .5f, top = height * .45f;
            var button = new Rect(left ? body.x : body.center.x, body.y, half, top);
            GUI.BeginGroup(button);
            Rounded(new Rect(body.x - button.x, body.y - button.y, w, height), Gold, w * .5f);
            GUI.EndGroup();
            // 단추 사이 세로 금과 단추 아래 가로 금.
            Rounded(new Rect(body.center.x - line * .5f, body.y + line, line, top - line), Ink, line * .5f);
            Rounded(new Rect(body.x + line, body.y + top - line * .5f, w - line * 2, line), Ink, line * .5f);
        }

        // 물체(자식 포함) 렌더러를 합친 테두리 상자. 렌더러 목록은 물체마다 한 번만 찾는다.
        static Bounds BoundsOf(Transform target)
        {
            if (!keyRenderers.TryGetValue(target, out var renderers))
            {
                if (keyRenderers.Count > 64) keyRenderers.Clear();
                renderers = target.GetComponentsInChildren<Renderer>();
                keyRenderers[target] = renderers;
            }
            bool any = false;
            var bounds = new Bounds(target.position + Vector3.up * .5f, Vector3.one);
            foreach (var renderer in renderers)
            {
                if (renderer == null || !renderer.enabled || renderer is ParticleSystemRenderer) continue;
                if (!any) bounds = renderer.bounds;
                else bounds.Encapsulate(renderer.bounds);
                any = true;
            }
            return bounds;
        }

        /// <summary>가운데 정렬 "[키] 설명" 한 줄.</summary>
        public static void KeyHint(Rect r, string key, string text)
        {
            float s = Scale, keyW = KeyCapWidth(key), textW = TextWidth(text, 10);
            float x = r.center.x - (keyW + 6 * s + textW) * .5f;
            KeyCap(new Vector2(x, r.center.y), key);
            Text(new Rect(x + keyW + 6 * s, r.y, textW + 4 * s, r.height), text, 10, Muted, TextAnchor.MiddleLeft);
        }

        /// <summary>가로 막대(0~1). 소리 크기·감도 같은 값.</summary>
        public static float Slider(Rect r, float value, float min, float max)
        {
            float s = Scale;
            var track = new Rect(r.x, r.center.y - 3 * s, r.width, 6 * s);
            float t = Mathf.InverseLerp(min, max, value);
            if (Event.current.type == EventType.Repaint)
            {
                if (GameSkin.Track != null)
                {
                    var groove = new Rect(r.x, r.center.y - 5 * s, r.width, 10 * s);
                    GaugeTrack(groove);
                    GaugeFill(GaugeInner(groove), GameSkin.Gauge.Stamina, 0, t, Color.white);
                }
                else
                {
                    Rounded(track, Slot, 3 * s);
                    Rounded(new Rect(track.x, track.y, track.width * t, track.height), GoldTexture, Color.white, 3 * s, 0);
                }
                var knob = new Rect(track.x + track.width * t - 7 * s, r.center.y - 7 * s, 14 * s, 14 * s);
                Rounded(knob, Paper, 7 * s);
                Rounded(knob, Texture2D.whiteTexture, GoldLine, 7 * s, Mathf.Max(1, s));
            }
            // 손잡이를 끌거나 막대를 누르면 값이 바뀐다.
            int id = GUIUtility.GetControlID(FocusType.Passive);
            var e = Event.current;
            var hit = new Rect(r.x - 7 * s, r.y, r.width + 14 * s, r.height);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when hit.Contains(e.mousePosition):
                    GUIUtility.hotControl = id;
                    value = Mathf.Lerp(min, max, Mathf.InverseLerp(track.x, track.xMax, e.mousePosition.x));
                    e.Use();
                    GUI.changed = true;
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    value = Mathf.Lerp(min, max, Mathf.InverseLerp(track.x, track.xMax, e.mousePosition.x));
                    e.Use();
                    GUI.changed = true;
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    e.Use();
                    break;
            }
            return value;
        }

        // ---- 게이지(리소스 Track + 색 채움)

        /// <summary>홈 하나에 채움 하나(0~1). Repaint에서만 그린다.</summary>
        public static void Gauge(Rect r, GameSkin.Gauge kind, float value01) => Gauge(r, kind, value01, Color.white);

        public static void Gauge(Rect r, GameSkin.Gauge kind, float value01, Color tint)
        {
            if (Event.current.type != EventType.Repaint) return;
            GaugeTrack(r);
            GaugeFill(GaugeInner(r), kind, 0, value01, tint);
        }

        /// <summary>빈 홈만.</summary>
        public static void GaugeTrack(Rect r)
        {
            var track = GameSkin.Track;
            if (track != null) GameSkin.Nine(r, track, TrackBorder, 0, TrackBorder, 0, r.height / TrackHeight, Color.white);
            else Rounded(r, Slot, r.height * .5f);
        }

        /// <summary>홈 안에서 채움이 들어가는 곳(리소스 기준 사방 4px 안쪽).</summary>
        public static Rect GaugeInner(Rect r)
        {
            float inset = r.height / TrackHeight * TrackInset;
            return new Rect(r.x + inset, r.y + inset, r.width - inset * 2, r.height - inset * 2);
        }

        /// <summary>
        /// 안쪽 칸의 from01~to01 구간만 채운다. 막대 오른쪽 끝을 디버프가 차지하는 칸(피크식)도 이것으로 그린다.
        /// 양 끝은 둥글게 남는다. 폭이 0이면 그리지 않는다.
        /// </summary>
        public static void GaugeFill(Rect inner, GameSkin.Gauge kind, float from01, float to01, Color tint) =>
            GaugeFill(inner, kind, from01, to01, tint, false);

        /// <summary>
        /// cut이 true면 칸 하나를 따로 둥글게 그리지 않고, 막대 전체 길이로 그린 채움에서 그 구간만 잘라 낸다.
        /// 그래서 막대의 진짜 끝(0·1)만 둥글고 칸끼리 맞닿는 곳은 반듯하다. 피크식 디버프 칸이 이것을 쓴다
        /// (따로 그리면 좁은 칸마다 양 끝 둥근 마개가 생겨 "( | )"처럼 보였다, 12-21).
        /// </summary>
        public static void GaugeFill(Rect inner, GameSkin.Gauge kind, float from01, float to01, Color tint, bool cut)
        {
            from01 = Mathf.Clamp01(from01);
            to01 = Mathf.Clamp01(to01);
            float w = inner.width * (to01 - from01);
            if (w <= .5f) return;
            var r = new Rect(inner.x + inner.width * from01, inner.y, w, inner.height);
            var fill = GameSkin.Fill(kind);
            if (!cut)
            {
                if (fill != null) GameSkin.Nine(r, fill, FillBorder, 0, FillBorder, 0, inner.height / fill.height, tint);
                else Rounded(r, Texture2D.whiteTexture, tint * GaugeColor(kind), Mathf.Min(r.height, w) * .5f, 0);
                return;
            }
            // GUI 묶음 밖은 잘려서 r 구간만 남는다. 묶음 안 좌표는 r 기준이다.
            GUI.BeginGroup(r);
            var whole = new Rect(inner.x - r.x, inner.y - r.y, inner.width, inner.height);
            if (fill != null) GameSkin.Nine(whole, fill, FillBorder, 0, FillBorder, 0, inner.height / fill.height, tint);
            else Rounded(whole, Texture2D.whiteTexture, tint * GaugeColor(kind), inner.height * .5f, 0);
            GUI.EndGroup();
        }

        // 리소스가 없을 때 쓰는 게이지 색.
        static Color GaugeColor(GameSkin.Gauge kind) => kind switch
        {
            GameSkin.Gauge.Health => new Color(.88f, .28f, .23f),
            GameSkin.Gauge.Stamina => new Color(.95f, .7f, .2f),
            GameSkin.Gauge.Water => new Color(.2f, .75f, .8f),
            GameSkin.Gauge.Food => new Color(.8f, .5f, .25f),
            GameSkin.Gauge.Progress => new Color(.45f, .78f, .3f),
            _ => new Color(.65f, .4f, .85f),
        };

        /// <summary>
        /// 창 머리줄 왼쪽에 머리 아이콘만 그리고, 제목 글자를 오른쪽으로 밀어야 할 폭을 돌려준다(아이콘이 없으면 0).
        /// 기능 창이 자기 글자 모양으로 제목을 그리는 곳에서 쓴다.
        /// </summary>
        public static float HeaderIcon(Rect head, string icon)
        {
            var tex = GameSkin.Header(icon);
            if (tex == null) return 0;
            float s = Scale, d = Mathf.Min(head.height * .86f, 22 * s);
            if (Event.current.type == EventType.Repaint) GameSkin.Draw(new Rect(head.x + 6 * s, head.center.y - d * .5f, d, d), tex, Color.white);
            return d + 4 * s;
        }

        /// <summary>양옆 화살표로 값 고르기. 바뀐 칸 번호를 돌려준다.</summary>
        public static int Stepper(Rect r, string text, int index, int count)
        {
            float s = Scale, b = r.height;
            Well(r);
            Text(new Rect(r.x + b, r.y, r.width - b * 2, r.height), text, 11, Paper);
            bool canLeft = index > 0, canRight = index < count - 1;
            var left = new Rect(r.x, r.y, b, b);
            var right = new Rect(r.xMax - b, r.y, b, b);
            Text(left, "<", 12, canLeft ? (Hover(left) ? Gold : Paper) : Faint);
            Text(right, ">", 12, canRight ? (Hover(right) ? Gold : Paper) : Faint);
            if (canLeft && Hit(left)) index--;
            if (canRight && Hit(right)) index++;
            return index;
        }

        // ---- 기본 그리기

        public static void Solid(Rect r, Color color)
        {
            if (r.width <= 0 || r.height <= 0) return;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, 0);
        }

        public static void Rounded(Rect r, Color color, float radius) => Rounded(r, Texture2D.whiteTexture, color, radius, 0);

        public static void Rounded(Rect r, Texture tex, Color color, float radius, float border)
        {
            if (r.width <= 0 || r.height <= 0 || tex == null) return;
            GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, true, 0, color, border, radius);
        }

        /// <summary>세로 3색 그라데이션(위 → 가운데 → 아래).</summary>
        public static Texture2D Vertical(Color top, Color mid, Color low)
        {
            const int h = 32;
            var tex = new Texture2D(1, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < h; y++)
            {
                // 텍스처 y는 아래에서 위.
                float t = 1f - y / (h - 1f);
                tex.SetPixel(0, y, t < .5f ? Color.Lerp(top, mid, t * 2) : Color.Lerp(mid, low, (t - .5f) * 2));
            }
            tex.Apply(false, true);
            return tex;
        }

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
    }
}
