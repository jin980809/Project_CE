namespace ProjectCE.Features.LocalMulti
{
    /// <summary>한 사람의 말풍선이 화면에서 차지하는 자리(픽셀, 왼쪽 위가 0). 위쪽은 ChatBubbles가 넣는 값, 아래쪽은 ChatLayout이 정하고 기억하는 값.</summary>
    internal sealed class ChatSpot
    {
        /// <summary>머리의 가로 자리. 겹치지 않으면 말풍선 가운데가 여기 온다.</summary>
        internal float X;
        /// <summary>혼자 뜰 때 아래쪽 끝(꼬리 포함). 이름표 위다.</summary>
        internal float Bottom;
        /// <summary>혼자 뜰 때의 크기. 꼬리와 이름표, 입력 구름을 포함한다.</summary>
        internal float Width, Height;
        /// <summary>내가 입력하는 구름이 차지한 높이와 너비. 남의 것은 0.</summary>
        internal float Lift, LiftWidth;
        /// <summary>나와의 거리(m). 내 것은 -1.</summary>
        internal float Distance;
        /// <summary>글자 배율. 묶음은 가장 가까운 사람의 것을 쓴다.</summary>
        internal float Scale;
        /// <summary>내 것. 남에게 밀리지 않는다.</summary>
        internal bool Mine;
        internal bool HasText;
        /// <summary>남이 쓰는 중("..."). 내가 쓰는 중인 것은 Lift로 알린다.</summary>
        internal bool Writing;
        /// <summary>말한 때(초). 묶음에서 최근 말이 아래로 간다.</summary>
        internal float At;

        /// <summary>묶음에 자리가 없어 치운 말. 자리가 나도 다시 띄우지 않는다(12-22).</summary>
        internal bool Dropped;
        /// <summary>지난 프레임에 들어 있던 묶음 번호. 혼자면 0.</summary>
        internal int Bundle;
        /// <summary>지난 프레임에 그 묶음의 기준이었는지.</summary>
        internal bool Anchor;
        /// <summary>지난 프레임에 묶음의 "..." 주인이었는지.</summary>
        internal bool Writer;
        /// <summary>자리가 없어 숨었는지.</summary>
        internal bool Hidden;
        /// <summary>지금 머리에서 옆으로 비켜난 만큼. 새 자리로 미끄러지는 중일 수 있다.</summary>
        internal float Slide;
        internal bool Shown, ShownBundled;
        /// <summary>이번 프레임에 가운데가 갈 수 있는 범위와 정한 자리.</summary>
        internal float Low, High, Place;

        internal float Top => Bottom - Height;
    }
}
