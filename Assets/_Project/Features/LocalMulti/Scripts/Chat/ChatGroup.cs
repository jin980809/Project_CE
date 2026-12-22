using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>화면에 한 덩어리로 뜨는 말풍선. 혼자 뜨는 것 하나이거나, 많이 겹쳐 세로로 쌓은 묶음이다. 자리는 ChatLayout이 정한다.</summary>
    internal sealed class ChatGroup
    {
        internal readonly List<ChatSpot> Members = new List<ChatSpot>();
        /// <summary>묶음에서 보여 줄 말. 최근 것부터(맨 아래부터).</summary>
        internal readonly List<ChatSpot> Lines = new List<ChatSpot>();
        internal bool Bundled;
        /// <summary>자리를 이어서 기억하는 사람. 혼자 뜨면 말한 사람이다.</summary>
        internal ChatSpot Anchor;
        /// <summary>자리의 기준이 되는 가로 자리. 혼자면 머리, 묶음이면 묶인 사람들의 가운데(12-22 사용자).</summary>
        internal float Center;
        /// <summary>글자 크기를 정하는 가장 가까운 사람.</summary>
        internal ChatSpot Nearest;
        /// <summary>묶음 맨 아래에 "..."을 띄울 남. 여럿이 쓰면 가장 가까운 사람 하나만. 없으면 null.</summary>
        internal ChatSpot Writer;
        internal bool Hidden;
        /// <summary>차지하는 자리.</summary>
        internal Rect Area;
        /// <summary>말풍선이 시작하는 아래쪽 끝. 내 입력 구름은 이 아래에 있다.</summary>
        internal float Bottom;
    }
}
