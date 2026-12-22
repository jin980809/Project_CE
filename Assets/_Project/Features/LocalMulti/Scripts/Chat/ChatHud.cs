using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 모든 사람의 말풍선을 한 번에 그린다. 서로 겹치지 않는 자리(ChatLayout)를 정하려면 한곳에서 해야 한다.
    /// 내 아바타에만 NetworkSurvivor가 실행 중에 붙인다.
    /// </summary>
    internal sealed class ChatHud : MonoBehaviour
    {
        // 비켜 가는 빠르기(클수록 빠름).
        private const float SlideSharpness = 14f;

        private readonly Dictionary<ChatSpot, ChatBubbles> _owners = new Dictionary<ChatSpot, ChatBubbles>();
        private readonly List<ChatSpot> _spots = new List<ChatSpot>();
        private readonly List<Rect> _hud = new List<Rect>();
        private ChatLayout _layout;

        private void Awake()
        {
            useGUILayout = false;
            _layout = new ChatLayout((line, nearest) => _owners[line].BundleSize(_owners[nearest]));
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            var cam = Camera.main;
            _owners.Clear();
            _spots.Clear();
            if (cam != null)
                foreach (var avatar in NetworkSurvivor.All)
                {
                    var bubbles = avatar != null ? avatar.Bubbles : null;
                    if (bubbles == null || !bubbles.Measure(cam, transform.position)) continue;
                    _owners.Add(bubbles.Spot, bubbles);
                    _spots.Add(bubbles.Spot);
                }
            HudAreas.Collect(_hud);
            _layout.Arrange(_spots, _hud, Screen.width, ChatArt.Scale, 1f - Mathf.Exp(-SlideSharpness * Time.unscaledDeltaTime));
            foreach (var bubbles in _owners.Values) bubbles.LiftShift = 0f;
            if (_layout.Groups.Count == 0) return;
            // 가방·지도 같은 창보다 뒤에 그린다.
            GUI.depth = 1;
            foreach (var group in _layout.Groups)
            {
                float x = ChatLayout.SlidArea(group).center.x;
                // 내가 입력하는 구름도 묶음과 한 덩어리라 같이 가운데로 간다.
                if (group.Anchor.Mine) _owners[group.Anchor].LiftShift = x - group.Anchor.X;
                if (group.Bundled) DrawBundle(group, x);
                else _owners[group.Anchor].DrawAlone(x);
            }
        }

        private void DrawBundle(ChatGroup group, float x)
        {
            var nearest = _owners[group.Nearest];
            float s = group.Nearest.Scale, y = group.Bottom, head = x + group.Center - group.Area.center.x;
            // 맨 아래에 "..."이나 내 입력 구름이 있으면 꼬리는 그쪽에 있다.
            bool tail = !group.Writing && group.Anchor.Lift <= 0f;
            if (group.Writing) y = ChatArt.Writing(x, y, head, s) - ChatArt.LineGap(s);
            else if (tail) y -= ChatArt.BubbleTailSize(s);
            foreach (var line in group.Lines)
            {
                y = _owners[line].DrawBundled(nearest, x, y, head, tail) - ChatArt.LineGap(s);
                tail = false;
            }
        }
    }
}
