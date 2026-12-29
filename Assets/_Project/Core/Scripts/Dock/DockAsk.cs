namespace ProjectCE.Core
{
    /// <summary>선착장에서 방장에게 부탁하는 일. 들어줄지는 방장(<see cref="DockTeam"/>)이 정한다.</summary>
    public enum DockAsk : byte
    {
        /// <summary>사다리를 만들었다(단체 목표 1).</summary>
        Made,
        /// <summary>절벽 꼭대기에 올랐다(단체 목표 2).</summary>
        Top,
        /// <summary>그 자리에 사다리를 세운다.</summary>
        Place,
        /// <summary>그 번호의 사다리를 챙긴다.</summary>
        Reclaim,
        /// <summary>기념품점에서 그 순서의 물건을 산다.</summary>
        Buy,
    }
}
