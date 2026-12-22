using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 화면에 늘 떠 있는 UI가 차지한 자리(GUI 좌표, 왼쪽 위가 0). 말풍선처럼 UI를 비켜 가야 하는 쪽이 읽는다.
    /// 그리는 쪽이 그릴 때마다 <see cref="Mark"/>를 부르고, 부르지 않으면 곧 빈자리가 된다. 기능끼리 직접 참조하지 않으려고 Core에 둔다.
    /// </summary>
    public static class HudAreas
    {
        public enum Part { Vitals, Quickbar, BagKey, Map, Clock, Party }

        private const int Count = 6;
        private static readonly Rect[] Rects = new Rect[Count];
        private static readonly int[] Frames = new int[Count];

        public static void Mark(Part part, Rect rect)
        {
            Rects[(int)part] = rect;
            Frames[(int)part] = Time.frameCount;
        }

        /// <summary>지금 떠 있는 UI 자리를 result에 담는다. 그리는 순서가 서로 달라서 바로 앞 프레임 것까지 친다.</summary>
        public static void Collect(List<Rect> result)
        {
            result.Clear();
            for (int i = 0; i < Count; i++)
                if (Time.frameCount - Frames[i] <= 1) result.Add(Rects[i]);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            for (int i = 0; i < Count; i++) Frames[i] = -10;
        }
    }
}
