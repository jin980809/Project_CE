using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 모든 사람의 말풍선을 한 번에 그린다. 서로 비켜 줄 자리를 정하고 먼 사람부터 그려 가까운 사람 것이 앞에 오게 하려면 한곳에서 해야 한다.
    /// 내 아바타에만 NetworkSurvivor가 실행 중에 붙인다.
    /// </summary>
    internal sealed class ChatHud : MonoBehaviour
    {
        private static readonly Comparison<ChatBubbles> FarFirst = (a, b) => b.Spot.Distance.CompareTo(a.Spot.Distance);

        private readonly ChatLayout _layout = new ChatLayout();
        private readonly List<ChatBubbles> _shown = new List<ChatBubbles>();
        private readonly List<ChatSpot> _spots = new List<ChatSpot>();

        private void Awake() => useGUILayout = false;

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            var cam = Camera.main;
            _shown.Clear();
            _spots.Clear();
            if (cam != null)
                foreach (var avatar in NetworkSurvivor.All)
                {
                    var bubbles = avatar != null ? avatar.Bubbles : null;
                    if (bubbles == null || !bubbles.Measure(cam, transform.position)) continue;
                    _shown.Add(bubbles);
                    _spots.Add(bubbles.Spot);
                }
            _layout.Arrange(_spots, Screen.width, ChatArt.Scale);
            if (_shown.Count == 0) return;
            // 가방·지도 같은 창보다 뒤에 그린다.
            GUI.depth = 1;
            _shown.Sort(FarFirst);
            foreach (var bubbles in _shown) bubbles.Draw();
        }
    }
}
