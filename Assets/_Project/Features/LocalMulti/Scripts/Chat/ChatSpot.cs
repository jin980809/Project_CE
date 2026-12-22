namespace ProjectCE.Features.LocalMulti
{
    /// <summary>한 사람의 말풍선 묶음이 화면에서 차지하는 자리(픽셀, 왼쪽 위가 0). 앞쪽은 넣는 값, 뒤쪽은 ChatLayout이 정하는 값.</summary>
    internal sealed class ChatSpot
    {
        /// <summary>머리의 가로 자리. 겹치지 않으면 묶음 가운데가 여기 온다.</summary>
        internal float X;
        /// <summary>겹치지 않을 때 묶음의 아래쪽 끝.</summary>
        internal float Bottom;
        internal float Width, Height;
        /// <summary>나와의 거리(m). 옆자리가 없으면 먼 사람부터 위로 올린다.</summary>
        internal float Distance;
        /// <summary>내 것. 움직이지 않는다.</summary>
        internal bool Fixed;

        internal float ShiftX, ShiftY;
        /// <summary>옆자리가 없어 위로 올라갔는지.</summary>
        internal bool Raised;

        internal float Top => Bottom - Height;
    }
}
