using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 아바타 하나의 말풍선. 한 사람에 하나라 새로 말하면 앞의 말은 바로 바뀐다(12-22). 남이 쓰는 중이면 아래에 "..." 구름을 띄운다.
    /// 남의 것은 멀수록 작게 그린다(12-21). 자리는 ChatHud가 정하고, 여러 사람 것이 많이 겹쳐 묶이면 색 점과 닉네임을 앞에 붙인다.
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
        // 글 둘레 여백, 묶음에서 색 점 지름과 점·닉네임 뒤의 틈(배율 1 기준 픽셀).
        private const float PadX = 12f, PadY = 7f, DotSize = 10f, DotGap = 5f, NameGap = 6f;
        // 묶음에서 보여 줄 닉네임 글자 수.
        private const int NameLength = 5;

        private NetworkSurvivor _avatar;
        private GUIStyle _style, _bundleStyle, _nameStyle;
        private string _text = "";
        private float _saidAt;
        private float _scale;
        private int _font;

        // 글자 크기나 내용이 바뀔 때만 다시 잰다.
        private int _aloneFont, _bundleFont;
        private Vector2 _aloneSize, _bundleSize, _nameSize;
        private string _bundleText, _shortName, _nameFrom;

        /// <summary>내가 입력하는 동안 구름이 차지한 높이와 너비(픽셀). 말풍선은 그 위로 올라간다.</summary>
        internal float Lift { get; set; }
        internal float LiftWidth { get; set; }
        /// <summary>입력 구름이 머리에서 옆으로 비켜날 만큼(픽셀). ChatHud가 정한다.</summary>
        internal float LiftShift { get; set; }

        internal ChatSpot Spot { get; } = new ChatSpot();

        internal void Init(NetworkSurvivor avatar) => _avatar = avatar;

        internal void Add(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            _text = text;
            _saidAt = Time.unscaledTime;
            _aloneFont = _bundleFont = 0;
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
            float s = _scale, width = lift > 0f ? LiftWidth : 0f, height = lift;
            if (writing)
            {
                width = ChatArt.WritingWidth(s);
                height = ChatArt.WritingHeight(s) + (hasText ? ChatArt.LineGap(s) : 0f);
            }
            if (hasText)
            {
                var size = AloneSize();
                width = Mathf.Max(width, size.x);
                height += size.y;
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
            // 묶음에서는 첫 줄 앞에 닉네임이 들어가므로 왼쪽에 맞춘다.
            _bundleStyle = new GUIStyle(_style) { alignment = TextAnchor.UpperLeft };
            _nameStyle = new GUIStyle(_bundleStyle) { fontStyle = FontStyle.Bold, wordWrap = false };
        }

        // ---- 혼자 뜰 때

        private Vector2 AloneSize()
        {
            _style.fontSize = _font;
            if (_aloneFont != _font)
            {
                _aloneFont = _font;
                _aloneSize = ChatArt.MeasureTwoLines(_style, _text, _scale) + new Vector2(PadX, PadY) * (2f * _scale);
            }
            return _aloneSize;
        }

        internal void DrawAlone(float x)
        {
            float s = _scale, y = Spot.Bottom - Spot.Lift;
            if (Spot.Writing) y = ChatArt.Writing(x, y, Spot.X, s) - ChatArt.LineGap(s);
            if (!Spot.HasText) return;
            bool tail = !Spot.Writing && Spot.Lift <= 0f;
            if (tail) y -= ChatArt.BubbleTailSize(s);
            var size = AloneSize();
            DrawBox(new Rect(x - size.x * .5f, y - size.y, size.x, size.y), Spot.X, tail, s, _text, _style);
        }

        // ---- 묶였을 때: 색 점 + 닉네임 앞 5자 + 말

        /// <summary>묶음 안에서의 크기. 글자 크기는 묶음에서 가장 가까운 사람(nearest)의 것을 쓴다.</summary>
        internal Vector2 BundleSize(ChatBubbles nearest)
        {
            float s = nearest._scale;
            _bundleStyle.fontSize = _nameStyle.fontSize = nearest._font;
            if (_bundleFont == nearest._font && _nameFrom == _avatar.Nickname) return _bundleSize;
            _bundleFont = nearest._font;
            _nameFrom = _avatar.Nickname;
            _shortName = ShortName(_nameFrom);
            _nameSize = _nameStyle.CalcSize(new GUIContent(_shortName));
            // 첫 줄 앞을 빈칸으로 밀어 두고 그 자리에 점과 닉네임을 그린다. 말에 섞인 태그가 먹지 않게 글자 꾸미기(richText)는 쓰지 않는다.
            _bundleStyle.wordWrap = false;
            float space = _bundleStyle.CalcSize(new GUIContent("가 가")).x - _bundleStyle.CalcSize(new GUIContent("가가")).x;
            _bundleStyle.wordWrap = true;
            float front = (DotSize + DotGap + NameGap) * s + _nameSize.x;
            _bundleText = new string(' ', Mathf.CeilToInt(front / Mathf.Max(1f, space))) + _text;
            _bundleSize = ChatArt.MeasureTwoLines(_bundleStyle, _bundleText, s) + new Vector2(PadX, PadY) * (2f * s);
            return _bundleSize;
        }

        /// <summary>묶음의 한 줄을 그리고 위쪽 끝을 돌려준다.</summary>
        internal float DrawBundled(ChatBubbles nearest, float x, float bottom, float head, bool tail)
        {
            var size = BundleSize(nearest);
            float s = nearest._scale, dot = DotSize * .5f * s;
            var rect = new Rect(x - size.x * .5f, bottom - size.y, size.x, size.y);
            float alpha = DrawBox(rect, head, tail, s, _bundleText, _bundleStyle);
            float left = rect.x + PadX * s, top = rect.y + PadY * s, middle = top + _nameSize.y * .5f;
            var old = GUI.color;
            // 흰색과 노랑이 크림색 말풍선에서 묻히지 않게 어두운 테두리를 두른다.
            GUI.color = new Color(ChatArt.Ink.r, ChatArt.Ink.g, ChatArt.Ink.b, alpha);
            ChatArt.Dot(left + dot, middle, dot);
            var color = _avatar.NameColor;
            GUI.color = new Color(color.r, color.g, color.b, alpha);
            ChatArt.Dot(left + dot, middle, dot - 1.5f * s);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Label(new Rect(left + (DotSize + DotGap) * s, top, _nameSize.x + 2f, _nameSize.y), _shortName, _nameStyle);
            GUI.color = old;
            return rect.y;
        }

        private static string ShortName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "생존자";
            if (name.Length <= NameLength) return name;
            // 이모지처럼 두 칸을 쓰는 글자가 반으로 잘리지 않게 한다.
            int length = char.IsHighSurrogate(name[NameLength - 1]) ? NameLength - 1 : NameLength;
            // "이름 (2)"처럼 빈칸에서 잘리면 빈칸은 뺀다.
            return name.Substring(0, length).TrimEnd() + "…";
        }

        // 말풍선과 글을 그리고 지금 진하기를 돌려준다.
        private float DrawBox(Rect rect, float head, bool tail, float s, string text, GUIStyle style)
        {
            float age = Time.unscaledTime - _saidAt;
            float alpha = Mathf.Clamp01(Mathf.Min(age / FadeIn, (ChatRules.ShowSeconds - age) / FadeOut));
            ChatArt.Bubble(rect, head, tail, s, alpha);
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Label(new Rect(rect.x + PadX * s, rect.y + PadY * s, rect.width - PadX * 2f * s, rect.height - PadY * 2f * s), text, style);
            GUI.color = old;
            return alpha;
        }
    }
}
