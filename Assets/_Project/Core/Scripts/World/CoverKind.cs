namespace ProjectCE.Core
{
    /// <summary>비바람을 얼마나 막아 주는 자리인지.</summary>
    public enum CoverKind
    {
        /// <summary>하늘이 트임. 비를 맞는다.</summary>
        Open,
        /// <summary>머리 위만 막힘. 비는 막지만 폭풍우 바람은 들이친다.</summary>
        Roof,
        /// <summary>지붕이 있고 둘레 4면 중 3면 이상이 막힘(GDD 7-1). 폭풍우도 막고 따뜻하다.</summary>
        Shelter,
    }
}
