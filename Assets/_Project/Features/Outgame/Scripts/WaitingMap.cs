namespace ProjectCE.Features.Outgame
{
    /// <summary>대기실 미니맵에 보여 줄 내 지도. 바뀌면 새로 만든다.</summary>
    public sealed class WaitingMap
    {
        // 네트워크로 보내므로 새 값은 끝에 붙인다.
        public enum Kind : byte
        {
            /// <summary>방장에게 물어보는 중.</summary>
            Loading,
            /// <summary>알 수 없음(참가표를 확인하지 못함 등). 빈 지도만 보여 준다.</summary>
            Unknown,
            /// <summary>처음 가는 섬.</summary>
            New,
            /// <summary>가 본 섬. 밝힌 곳 기록이 없으면 Revealed가 null.</summary>
            Visited,
        }

        public Kind State { get; }

        /// <summary>섬 seed와 생성기 버전. Visited일 때만 있다.</summary>
        public long Seed { get; }
        public int GenVersion { get; }

        /// <summary>밝힌 곳(Core MapReveal 형식).</summary>
        public byte[] Revealed { get; }

        public WaitingMap(Kind state, long seed = 0, int genVersion = 0, byte[] revealed = null)
        {
            State = state;
            Seed = seed;
            GenVersion = genVersion;
            Revealed = revealed;
        }
    }
}
