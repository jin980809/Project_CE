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

        /// <summary>섬 seed와 생성기 버전. 방장이 알려 주면 상태와 상관없이 있다(참가자가 대기실에서 섬 데이터를 미리 계산하는 데 씀). 모르면 0.</summary>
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
