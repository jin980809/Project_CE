using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 아바타 하나의 말풍선. 한 사람에 하나라 새로 말하면 앞의 말은 바로 바뀐다(12-22). 남이 쓰는 중이면 아래에 "..." 구름을 띄운다.
    /// 남의 것은 멀수록 작게 그린다(12-21). 자리는 ChatHud가 정한다.
    /// 모서리에 플레이어 색 이름표를 붙인다. 내 것은 닉네임 대신 "나"(제안서 12-22 2판). 묶이면 남은 왼쪽, 나는 오른쪽에 붙는다.
    /// 화면에 그리므로 벽이나 언덕에 가려도 보인다(12-21 결정). NetworkSurvivor가 실행 중에 붙인다.
    /// </summary>
    internal sealed class ChatBubbles : MonoBehaviour
    {
        private const float FadeIn = .12f, FadeOut = .4f;
        // 방장이 거리를 잰 때와 그리는 때 사이에 조금 움직여도 바로 사라지지 않게 두는 여유(m).
        private const float RangeSlack = 2f;
        // 이 거리(m)까지는 원래 크기, 들리는 끝(ChatRules.Range)에서 FarScale까지 작아진다. 한글을 읽을 수 있게 MinFont보다 작아지지는 않는다.
        private const float NearRange = 5f, FarScale = .6f;
        private const float BaseFont = 15f;
        private const int MinFont = 11;
        // 글 둘레 여백(배율 1 기준 픽셀).
        private const float PadX = 12f, PadY = 7f;
        // 이름표: 글자 크기 비율, 글 둘레 여백, 말풍선 밖으로 옆·위로 나가는 만큼.
        private const float TagFont = .85f, TagPadX = 8f, TagPadY = 2f, TagSide = 9f, TagUp = 16f;
        private const string MyName = "나";

        // 한 글자 크기에서 잰 말풍선과 이름표. 글자 크기나 내용이 바뀔 때만 다시 잰다.
        private sealed class Sizes
        {
            public int Font;
            public string Name;
            public Vector2 Box, Tag;
        }

        private NetworkSurvivor _avatar;
        private GUIStyle _style, _tagStyle;
        private string _text = "";
        private float _saidAt;
        private float _scale;
        private int _font;

        // 묶음은 가장 가까운 사람의 글자 크기를 쓰므로 혼자일 때와 따로 기억한다.
        private readonly Sizes _alone = new Sizes(), _bundled = new Sizes();

        /// <summary>내가 입력하는 동안 구름이 차지한 높이와 너비(픽셀). 말풍선은 그 위로 올라간다.</summary>
        internal float Lift { get; set; }
        internal float LiftWidth { get; set; }
        /// <summary>입력 구름이 머리에서 옆으로 비켜날 만큼(픽셀). ChatHud가 정한다.</summary>
        internal float LiftShift { get; set; }
        /// <summary>묶였을 때 입력 구름의 오른쪽 끝을 맞출 자리(픽셀). 묶이지 않았으면 null.</summary>
        internal float? LiftRight { get; set; }
        /// <summary>지금 화면에 이름표가 보이는지. 그동안 머리 위 닉네임은 숨긴다.</summary>
        internal bool Named { get; set; }

        internal ChatSpot Spot { get; } = new ChatSpot();

        internal void Init(NetworkSurvivor avatar) => _avatar = avatar;

        internal void Add(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            _text = text;
            _saidAt = Time.unscaledTime;
            _alone.Font = _bundled.Font = 0;
            Spot.Dropped = false;
        }

        private void Update()
        {
            if (_text.Length > 0 && (Spot.Dropped || Time.unscaledTime - _saidAt >= ChatRules.ShowSeconds)) _text = "";
        }

        /// <summary>이번 프레임에 그릴 것이 있으면 자리와 크기를 Spot에 적고 true. OnGUI의 Repaint에서만 부른다.</summary>
        internal bool Measure(Camera cam, Vector3 me)
        {
            if (_avatar == null) return false;
            bool mine = _avatar.isLocalPlayer, writing = !mine && _avatar.Chatting;
            bool hasText = _text.Length > 0 && !Spot.Dropped;
            float lift = mine ? Lift : 0f;
            if (!hasText && !writing && lift <= 0f) return false;
            float distance = mine ? 0f : Vector3.Distance(me, _avatar.transform.position);
            if (distance > ChatRules.Range + RangeSlack) return false;
            var screen = cam.WorldToScreenPoint(_avatar.ChatPoint);
            if (screen.z <= 0f) return false;

            PickSize(distance);
            var sizes = Fit(_alone, _font);
            float s = _scale, width = lift > 0f ? LiftWidth : 0f, height = lift;
            if (writing)
            {
                width = Mathf.Max(ChatArt.WritingWidth(s), sizes.Tag.x);
                height = ChatArt.WritingHeight(s) + (hasText ? ChatArt.LineGap(s) : TagUp * s);
            }
            if (hasText)
            {
                width = Mathf.Max(width, Mathf.Max(sizes.Box.x + TagSide * 2f * s, sizes.Tag.x));
                height += sizes.Box.y + TagUp * s;
                if (!writing && lift <= 0f) height += ChatArt.BubbleTailSize(s);
            }

            Spot.X = screen.x;
            // 남의 것은 이름표 위에서 시작한다.
            Spot.Bottom = Screen.height - screen.y - (mine ? 0f : 16f * ChatArt.Scale);
            Spot.Width = width;
            Spot.Height = height;
            Spot.Lift = lift;
            Spot.LiftWidth = lift > 0f ? LiftWidth : 0f;
            Spot.Distance = mine ? -1f : distance;
            Spot.Scale = s;
            Spot.Mine = mine;
            Spot.HasText = hasText;
            Spot.Writing = writing;
            Spot.At = _saidAt;
            return true;
        }

        // 멀수록 작게. 경계에서 글자 크기가 오락가락하지 않게 조금 넘어섰을 때만 바꾼다.
        private void PickSize(float distance)
        {
            float wanted = Mathf.Max(MinFont, BaseFont * ChatArt.Scale * Mathf.Lerp(1f, FarScale, Mathf.InverseLerp(NearRange, ChatRules.Range, distance)));
            if (Mathf.Abs(wanted - _font) > .7f) _font = Mathf.RoundToInt(wanted);
            _scale = _font / BaseFont;
            if (_style != null) return;
            _style = ChatArt.TextStyle(_avatar.ChatFont);
            _tagStyle = new GUIStyle(_style) { fontStyle = FontStyle.Bold, wordWrap = false, alignment = TextAnchor.MiddleCenter };
        }

        // 이 글자 크기로 맞추고 말풍선과 이름표의 크기를 잰다.
        private Sizes Fit(Sizes sizes, int font)
        {
            _style.fontSize = font;
            _tagStyle.fontSize = Mathf.RoundToInt(font * TagFont);
            string name = _avatar.isLocalPlayer ? MyName : string.IsNullOrEmpty(_avatar.Nickname) ? "생존자" : _avatar.Nickname;
            if (sizes.Font == font && sizes.Name == name) return sizes;
            float s = font / BaseFont;
            sizes.Font = font;
            sizes.Name = name;
            sizes.Tag = _tagStyle.CalcSize(new GUIContent(name)) + new Vector2(TagPadX, TagPadY) * (2f * s);
            sizes.Box = ChatArt.MeasureTwoLines(_style, _text, s) + new Vector2(PadX, PadY) * (2f * s);
            return sizes;
        }

        // ---- 혼자 뜰 때

        internal void DrawAlone(float x)
        {
            var sizes = Fit(_alone, _font);
            float s = _scale, y = Spot.Bottom - Spot.Lift;
            if (Spot.Writing)
            {
                ChatArt.Writing(x, y, Spot.X, true, s);
                y -= ChatArt.WritingHeight(s);
                if (!Spot.HasText)
                {
                    float left = x - Mathf.Max(ChatArt.WritingWidth(s), sizes.Tag.x) * .5f;
                    DrawTag(sizes, left, y - TagUp * s, s, 1f);
                    return;
                }
                y -= ChatArt.LineGap(s);
            }
            if (!Spot.HasText) return;
            bool tail = !Spot.Writing && Spot.Lift <= 0f;
            if (tail) y -= ChatArt.BubbleTailSize(s);
            var rect = new Rect(x - sizes.Box.x * .5f, y - sizes.Box.y, sizes.Box.x, sizes.Box.y);
            // 짧은 말에 긴 닉네임이면 이름표를 가운데에 맞춰, 말풍선이 머리 위에 있고 이름표도 자리를 덜 차지하게 한다.
            float tagX = x - Mathf.Max(sizes.Box.x * .5f + TagSide * s, sizes.Tag.x * .5f);
            DrawBox(sizes, rect, tagX, Spot.X, tail, s);
        }

        // ---- 묶였을 때

        /// <summary>묶음 안에서 이름표를 포함한 말의 크기. 글자 크기는 묶음에서 가장 가까운 사람(nearest)의 것을 쓴다.</summary>
        internal Vector2 LineSize(ChatBubbles nearest)
        {
            var sizes = Fit(_bundled, nearest._font);
            float s = nearest._scale;
            return new Vector2(Mathf.Max(sizes.Box.x + TagSide * s, sizes.Tag.x), sizes.Box.y + TagUp * s);
        }

        /// <summary>묶음 안에서 이름표를 포함한 "..."의 크기. 꼬리는 없다.</summary>
        internal Vector2 CloudSize(ChatBubbles nearest)
        {
            var sizes = Fit(_bundled, nearest._font);
            float s = nearest._scale;
            return new Vector2(Mathf.Max(ChatArt.WritingWidth(s), sizes.Tag.x), ChatArt.WritingHeight(s) - ChatArt.CloudTailSize(s) + TagUp * s);
        }

        /// <summary>묶음의 한 줄을 그리고 위쪽 끝을 돌려준다. 남은 왼쪽 끝(left), 나는 오른쪽 끝(right)에 맞춘다.</summary>
        internal float DrawLine(ChatBubbles nearest, float left, float right, float bottom)
        {
            var sizes = Fit(_bundled, nearest._font);
            float s = nearest._scale, side = TagSide * s;
            bool mine = _avatar.isLocalPlayer;
            var rect = new Rect(mine ? right - side - sizes.Box.x : left + side, bottom - sizes.Box.y, sizes.Box.x, sizes.Box.y);
            DrawBox(sizes, rect, mine ? right - sizes.Tag.x : left, 0f, false, s);
            return rect.y - TagUp * s;
        }

        /// <summary>묶음 맨 아래 왼쪽에 "..."을 그리고 위쪽 끝을 돌려준다.</summary>
        internal float DrawCloud(ChatBubbles nearest, float left, float bottom)
        {
            var sizes = Fit(_bundled, nearest._font);
            float s = nearest._scale, top = bottom - ChatArt.WritingHeight(s) + ChatArt.CloudTailSize(s) - TagUp * s;
            ChatArt.Writing(left + ChatArt.WritingWidth(s) * .5f, bottom, 0f, false, s);
            DrawTag(sizes, left, top, s, 1f);
            return top;
        }

        // 말풍선과 글, 그 위에 걸친 이름표를 그린다.
        private void DrawBox(Sizes sizes, Rect rect, float tagX, float head, bool tail, float s)
        {
            float age = Time.unscaledTime - _saidAt;
            float alpha = Mathf.Clamp01(Mathf.Min(age / FadeIn, (ChatRules.ShowSeconds - age) / FadeOut));
            ChatArt.Bubble(rect, head, tail, s, alpha);
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Label(new Rect(rect.x + PadX * s, rect.y + PadY * s, rect.width - PadX * 2f * s, rect.height - PadY * 2f * s), _text, _style);
            GUI.color = old;
            DrawTag(sizes, tagX, rect.y - TagUp * s, s, alpha);
        }

        private void DrawTag(Sizes sizes, float x, float y, float s, float alpha)
        {
            Named = true;
            ChatArt.Tag(new Rect(x, y, sizes.Tag.x, sizes.Tag.y), sizes.Name, _tagStyle, _avatar.NameColor, s, alpha);
        }
    }
}
