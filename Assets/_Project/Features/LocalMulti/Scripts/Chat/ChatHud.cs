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
            _layout = new ChatLayout((line, nearest) => _owners[line].LineSize(_owners[nearest]), (writer, nearest) => _owners[writer].CloudSize(_owners[nearest]));
        }

        private void OnGUI()
        {
            if (ProjectCE.Shared.UI.GameUi.Covered || Event.current.type != EventType.Repaint) return;
            var cam = Camera.main;
            _owners.Clear();
            _spots.Clear();
            if (cam != null)
                foreach (var avatar in NetworkSurvivor.All)
                {
                    var bubbles = avatar != null ? avatar.Bubbles : null;
                    if (bubbles == null) continue;
                    bubbles.Named = false;
                    if (!bubbles.Measure(cam, transform.position)) continue;
                    _owners.Add(bubbles.Spot, bubbles);
                    _spots.Add(bubbles.Spot);
                }
            HudAreas.Collect(_hud);
            _layout.Arrange(_spots, _hud, Screen.width, ChatArt.Scale, 1f - Mathf.Exp(-SlideSharpness * Time.unscaledDeltaTime));
            foreach (var bubbles in _owners.Values)
            {
                bubbles.LiftShift = 0f;
                bubbles.LiftRight = null;
            }
            if (_layout.Groups.Count == 0) return;
            // 가방·지도 같은 창보다 뒤에 그린다.
            GUI.depth = 1;
            foreach (var group in _layout.Groups)
            {
                var area = ChatLayout.SlidArea(group);
                var anchor = _owners[group.Anchor];
                if (group.Bundled)
                {
                    // 내가 입력하는 구름은 묶음 맨 아래 오른쪽 끝에 맞춘다.
                    if (group.Anchor.Mine) anchor.LiftRight = area.xMax;
                    DrawBundle(group, area);
                    continue;
                }
                float x = area.center.x;
                if (group.Anchor.Mine) anchor.LiftShift = x - group.Anchor.X;
                anchor.DrawAlone(x);
            }
        }

        // 최근 말이 맨 아래. 묶음의 꼬리는 누구 말인지 알려 주지 못하므로 그리지 않는다.
        private void DrawBundle(ChatGroup group, Rect area)
        {
            var nearest = _owners[group.Nearest];
            float y = group.Bottom, gap = ChatArt.LineGap(group.Nearest.Scale);
            if (group.Writer != null) y = _owners[group.Writer].DrawCloud(nearest, area.xMin, y) - gap;
            foreach (var line in group.Lines) y = _owners[line].DrawLine(nearest, area.xMin, area.xMax, y) - gap;
        }
    }
}
