using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 아바타 하나의 머리 위 말풍선들. 새 말이 맨 아래, 앞의 말은 위로 밀린다. 남이 쓰는 중이면 맨 아래에 "..." 구름을 띄운다.
    /// 남의 묶음은 맨 위에 이름을 적고 멀수록 작게 그린다(12-21). 다른 사람 것과 겹치지 않는 자리는 ChatHud가 정한다.
    /// 화면에 그리므로 벽이나 언덕에 가려도 보인다(12-21 결정). NetworkSurvivor가 실행 중에 붙인다.
    /// </summary>
    internal sealed class ChatBubbles : MonoBehaviour
    {
        private sealed class Line
        {
            public string Text;
            public float At;
            // 글자 크기가 바뀔 때만 다시 잰다.
            public int MeasuredFont;
            public Vector2 Size;
        }

        private const float FadeIn = .12f, FadeOut = .4f;
        private const float MaxTextWidth = 260f;
        // 방장이 거리를 잰 때와 그리는 때 사이에 조금 움직여도 바로 사라지지 않게 두는 여유(m).
        private const float RangeSlack = 2f;
        // 이 거리(m)까지는 원래 크기, 들리는 끝(ChatRules.Range)에서 FarScale까지 작아진다. 한글을 읽을 수 있게 MinFont보다 작아지지는 않는다.
        private const float NearRange = 5f, FarScale = .6f;
        private const float BaseFont = 15f, NameFont = 12f;
        private const int MinFont = 11;
        // 비켜 가는 빠르기(클수록 빠름).
        private const float ShiftSharpness = 14f;

        // 크림색 말풍선 위에서 읽히는 진한 색들. 들어온 순서(Slot)로 고르므로 모든 사람 화면에서 같다.
        private static readonly Color[] NameColors =
        {
            new Color(.72f, .2f, .16f), new Color(.1f, .4f, .68f), new Color(.16f, .47f, .2f), new Color(.52f, .26f, .64f),
            new Color(.7f, .38f, .04f), new Color(.05f, .46f, .48f), new Color(.72f, .2f, .46f), new Color(.38f, .34f, .16f),
        };

        private readonly List<Line> _lines = new List<Line>(ChatRules.MaxStack);
        private NetworkSurvivor _avatar;
        private GUIStyle _style, _nameStyle;
        private float _scale;
        private int _font;
        private bool _writing;
        private string _name, _measuredName;
        private int _measuredNameFont;
        private Vector2 _nameSize;
        private Vector2 _shift;
        private int _shownFrame = -10, _namedFrame = -10;

        /// <summary>내가 입력하는 동안 구름이 차지한 높이와 너비(픽셀). 말풍선은 그 위로 올라가고, 남의 말풍선은 비켜 간다.</summary>
        internal float Lift { get; set; }
        internal float LiftWidth { get; set; }

        internal ChatSpot Spot { get; } = new ChatSpot();

        /// <summary>말풍선 안에 이름이 떠 있는지. 그동안 머리 위 이름표는 숨긴다.</summary>
        internal bool ShowsName => Time.frameCount - _namedFrame <= 1;

        internal void Init(NetworkSurvivor avatar) => _avatar = avatar;

        internal void Add(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (_lines.Count >= ChatRules.MaxStack) _lines.RemoveAt(0);
            _lines.Add(new Line { Text = text, At = Time.unscaledTime });
        }

        private void Update()
        {
            while (_lines.Count > 0 && Time.unscaledTime - _lines[0].At >= ChatRules.ShowSeconds) _lines.RemoveAt(0);
        }

        /// <summary>이번 프레임에 그릴 것이 있으면 자리와 크기를 Spot에 적고 true. OnGUI의 Repaint에서만 부른다.</summary>
        internal bool Measure(Camera cam, Vector3 me)
        {
            if (_avatar == null) return false;
            bool mine = _avatar.isLocalPlayer;
            _writing = !mine && _avatar.Chatting;
            if (_lines.Count == 0 && !_writing && !(mine && Lift > 0f)) return false;
            float distance = mine ? 0f : Vector3.Distance(me, _avatar.transform.position);
            if (distance > ChatRules.Range + RangeSlack) return false;
            var screen = cam.WorldToScreenPoint(_avatar.ChatPoint);
            if (screen.z <= 0f) return false;

            PickSize(distance);
            _name = mine || _lines.Count == 0 || string.IsNullOrEmpty(_avatar.Nickname) ? null : _avatar.ShownName;
            if (_name != null) _namedFrame = Time.frameCount;

            float s = _scale, width = 0f, height = 0f;
            if (_writing)
            {
                width = 34f * s + ChatArt.CloudEdgeSize(s) * 2f;
                height = WritingHeight(s);
            }
            for (int i = 0; i < _lines.Count; i++)
            {
                var size = BoxSize(i);
                width = Mathf.Max(width, size.x);
                height += size.y + LineGap(s);
            }
            if (_lines.Count > 0 && !_writing && Lift <= 0f) height += ChatArt.BubbleTailSize(s);

            Spot.X = screen.x;
            // 이름표가 보이는 동안(쓰는 중 표시만 있을 때)에는 그 위에서 시작한다.
            Spot.Bottom = Screen.height - screen.y - (mine || _name != null ? 0f : 16f * ChatArt.Scale);
            Spot.Width = Mathf.Max(width, LiftWidth);
            Spot.Height = height + Lift;
            Spot.Distance = mine ? -1f : distance;
            Spot.Fixed = mine;
            return true;
        }

        /// <summary>ChatHud가 정한 자리로 부드럽게 옮겨 가며 그린다.</summary>
        internal void Draw()
        {
            var target = new Vector2(Spot.ShiftX, Spot.ShiftY);
            // 방금 뜬 말풍선은 처음부터 비켜난 자리에 뜬다.
            _shift = Time.frameCount - _shownFrame > 1 ? target : Vector2.Lerp(_shift, target, 1f - Mathf.Exp(-ShiftSharpness * Time.unscaledDeltaTime));
            _shownFrame = Time.frameCount;

            float s = _scale, x = Spot.X + _shift.x, y = Spot.Bottom + _shift.y - Lift;
            // 위로 올라간 묶음은 바로 아래가 다른 사람 말풍선이라 꼬리가 그 사람을 가리키게 된다. 이름으로만 알아본다.
            bool tail = !_writing && Lift <= 0f && !Spot.Raised;
            if (_writing) y = DrawWriting(x, y, s);
            else if (Lift <= 0f) y -= ChatArt.BubbleTailSize(s);
            for (int i = _lines.Count - 1; i >= 0; i--)
            {
                y = DrawLine(i, x, y, tail, s);
                tail = false;
            }
        }

        // 멀수록 작게. 경계에서 글자 크기가 오락가락하지 않게 조금 넘어섰을 때만 바꾼다.
        private void PickSize(float distance)
        {
            float wanted = Mathf.Max(MinFont, BaseFont * ChatArt.Scale * Mathf.Lerp(1f, FarScale, Mathf.InverseLerp(NearRange, ChatRules.Range, distance)));
            if (Mathf.Abs(wanted - _font) > .7f) _font = Mathf.RoundToInt(wanted);
            _scale = _font / BaseFont;
            if (_style == null)
            {
                _style = ChatArt.TextStyle(_avatar.ChatFont);
                _nameStyle = new GUIStyle(_style) { alignment = TextAnchor.UpperLeft, wordWrap = false, clipping = TextClipping.Clip, fontStyle = FontStyle.Bold };
                _nameStyle.normal.textColor = NameColors[Mathf.Abs(_avatar.Slot % NameColors.Length)];
            }
            _style.fontSize = _font;
            _nameStyle.fontSize = Mathf.Max(MinFont - 1, Mathf.RoundToInt(NameFont * _scale));
        }

        private static float LineGap(float s) => 5f * s;

        private static float WritingHeight(float s) => ChatArt.CloudTailSize(s) + ChatArt.CloudEdgeSize(s) * 2f + 12f * s;

        // 이름은 묶음의 맨 위(가장 먼저 한 말)에만 적는다.
        private bool HasName(int i) => i == 0 && _name != null;

        private Vector2 BoxSize(int i)
        {
            float s = _scale;
            var line = _lines[i];
            if (line.MeasuredFont != _font)
            {
                line.MeasuredFont = _font;
                line.Size = ChatArt.Measure(_style, line.Text, 0f, MaxTextWidth * s);
            }
            var size = line.Size;
            if (HasName(i))
            {
                if (_measuredName != _name || _measuredNameFont != _nameStyle.fontSize)
                {
                    _measuredName = _name;
                    _measuredNameFont = _nameStyle.fontSize;
                    _nameSize = ChatArt.Measure(_nameStyle, _name, 0f, MaxTextWidth * s);
                }
                size = new Vector2(Mathf.Max(size.x, _nameSize.x), size.y + _nameSize.y);
            }
            return size + new Vector2(24f, 14f) * s;
        }

        // 말풍선 하나를 그리고 다음 것이 놓일 아래쪽 자리를 돌려준다.
        private float DrawLine(int i, float x, float bottom, bool tail, float s)
        {
            var line = _lines[i];
            var size = BoxSize(i);
            var rect = new Rect(x - size.x * .5f, bottom - size.y, size.x, size.y);
            float age = Time.unscaledTime - line.At;
            float alpha = Mathf.Clamp01(Mathf.Min(age / FadeIn, (ChatRules.ShowSeconds - age) / FadeOut));
            ChatArt.Bubble(rect, Spot.X, tail, s, alpha);
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            var text = new Rect(rect.x + 12f * s, rect.y + 7f * s, rect.width - 24f * s, rect.height - 14f * s);
            if (HasName(i))
            {
                GUI.Label(new Rect(text.x, text.y, text.width, _nameSize.y), _name, _nameStyle);
                text.yMin += _nameSize.y;
            }
            GUI.Label(text, line.Text, _style);
            GUI.color = old;
            return rect.y - LineGap(s);
        }

        private float DrawWriting(float x, float bottom, float s)
        {
            float edge = ChatArt.CloudEdgeSize(s);
            float width = 34f * s, height = 8f * s;
            var body = new Rect(x - width * .5f, bottom - ChatArt.CloudTailSize(s) - edge - height, width, height);
            ChatArt.Cloud(body, Spot.X, s);
            var old = GUI.color;
            for (int i = 0; i < 3; i++)
            {
                // 점 셋이 차례로 진해져 쓰고 있다는 느낌을 준다.
                float wave = .5f + .5f * Mathf.Sin(Time.unscaledTime * 5f - i * 1.1f);
                GUI.color = new Color(ChatArt.Ink.r, ChatArt.Ink.g, ChatArt.Ink.b, Mathf.Lerp(.25f, .9f, wave));
                ChatArt.Dot(x + (i - 1) * 12f * s, body.center.y, 3.2f * s);
            }
            GUI.color = old;
            return bottom - WritingHeight(s);
        }
    }
}
