using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 아바타 하나의 머리 위 말풍선들. 새 말이 맨 아래, 앞의 말은 위로 밀린다. 남이 쓰는 중이면 맨 아래에 "..." 구름을 띄운다.
    /// 이름표처럼 화면에 그리므로 벽이나 언덕에 가려도 보인다(12-21 결정). NetworkSurvivor가 실행 중에 붙인다.
    /// </summary>
    internal sealed class ChatBubbles : MonoBehaviour
    {
        private struct Line
        {
            public string Text;
            public float At;
        }

        private const float FadeIn = .12f, FadeOut = .4f;
        private const float MaxTextWidth = 260f;
        // 방장이 거리를 잰 때와 그리는 때 사이에 조금 움직여도 바로 사라지지 않게 두는 여유(m).
        private const float RangeSlack = 2f;

        private readonly List<Line> _lines = new List<Line>(ChatRules.MaxStack);
        private NetworkSurvivor _avatar;
        private GUIStyle _style;

        /// <summary>내가 입력하는 동안 구름이 차지한 높이(픽셀). 말풍선은 그 위로 올라간다.</summary>
        internal float Lift { get; set; }

        internal void Init(NetworkSurvivor avatar)
        {
            _avatar = avatar;
            useGUILayout = false;
        }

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

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || _avatar == null) return;
            bool mine = _avatar.isLocalPlayer;
            bool writing = !mine && _avatar.Chatting;
            if (_lines.Count == 0 && !writing) return;
            var cam = Camera.main;
            if (cam == null || !mine && !Near()) return;
            var screen = cam.WorldToScreenPoint(_avatar.ChatPoint);
            if (screen.z <= 0f) return;

            // 가방·지도 같은 창보다 뒤에 그린다.
            GUI.depth = 1;
            float s = ChatArt.Scale;
            if (_style == null) _style = ChatArt.TextStyle(_avatar.ChatFont);
            _style.fontSize = Mathf.RoundToInt(15f * s);

            // 맨 아래에서 위로 쌓는다. 남의 것은 이름표 위에서 시작한다.
            float y = Screen.height - screen.y - (mine ? Lift : 16f * s);
            if (writing) y = DrawWriting(screen.x, y, s);
            // 바로 아래에 구름이 있으면 꼬리는 구름 것 하나면 된다.
            bool tail = !writing && Lift <= 0f;
            for (int i = _lines.Count - 1; i >= 0; i--)
            {
                y = DrawLine(_lines[i], screen.x, y, tail, s);
                tail = false;
            }
        }

        private bool Near()
        {
            var me = NetworkClient.localPlayer;
            const float range = ChatRules.Range + RangeSlack;
            return me != null && (me.transform.position - _avatar.transform.position).sqrMagnitude <= range * range;
        }

        // 말풍선 하나를 그리고 다음 것이 놓일 아래쪽 자리를 돌려준다.
        private float DrawLine(Line line, float x, float bottom, bool tail, float s)
        {
            var size = ChatArt.Measure(_style, line.Text, 0f, MaxTextWidth * s);
            float width = size.x + 24f * s, height = size.y + 14f * s;
            if (tail) bottom -= ChatArt.BubbleTailSize(s);
            var rect = new Rect(x - width * .5f, bottom - height, width, height);
            float age = Time.unscaledTime - line.At;
            float alpha = Mathf.Clamp01(Mathf.Min(age / FadeIn, (ChatRules.ShowSeconds - age) / FadeOut));
            ChatArt.Bubble(rect, x, tail, s, alpha);
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Label(new Rect(rect.x + 12f * s, rect.y + 7f * s, size.x, size.y), line.Text, _style);
            GUI.color = old;
            return rect.y - 5f * s;
        }

        private static float DrawWriting(float x, float bottom, float s)
        {
            float edge = ChatArt.CloudEdgeSize(s);
            float width = 34f * s, height = 8f * s;
            var body = new Rect(x - width * .5f, bottom - ChatArt.CloudTailSize(s) - edge - height, width, height);
            ChatArt.Cloud(body, x, s);
            var old = GUI.color;
            for (int i = 0; i < 3; i++)
            {
                // 점 셋이 차례로 진해져 쓰고 있다는 느낌을 준다.
                float wave = .5f + .5f * Mathf.Sin(Time.unscaledTime * 5f - i * 1.1f);
                GUI.color = new Color(ChatArt.Ink.r, ChatArt.Ink.g, ChatArt.Ink.b, Mathf.Lerp(.25f, .9f, wave));
                ChatArt.Dot(x + (i - 1) * 12f * s, body.center.y, 3.2f * s);
            }
            GUI.color = old;
            return body.y - edge - 4f * s;
        }
    }
}
