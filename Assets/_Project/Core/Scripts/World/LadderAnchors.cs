using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 섬 생성(WorldGen)이 정한 사다리 자리를 사다리 놓기(Hunting의 LadderBuilder)에 알리는 곳. 기능끼리 직접 참조하지 않으려고 Core에 둔다.
    /// 자리 표시 오브젝트가 켜질 때 넣고 꺼질 때 뺀다. 씬에 미리 배치된 섬도 같은 방식으로 들어온다.
    /// </summary>
    public static class LadderAnchors
    {
        private static readonly List<Object> _owners = new List<Object>();
        private static readonly List<LadderAnchor> _anchors = new List<LadderAnchor>();

        public static IReadOnlyList<LadderAnchor> All => _anchors;

        public static void Add(Object owner, LadderAnchor anchor)
        {
            Remove(owner);
            _owners.Add(owner);
            _anchors.Add(anchor);
        }

        public static void Remove(Object owner)
        {
            int i = _owners.IndexOf(owner);
            if (i < 0) return;
            _owners.RemoveAt(i);
            _anchors.RemoveAt(i);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            _owners.Clear();
            _anchors.Clear();
        }
    }
}
