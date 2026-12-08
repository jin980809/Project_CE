namespace ProjectCE.Core
{
    /// <summary>월드를 열 때 쓸 저장본.</summary>
    public enum SaveSource
    {
        /// <summary>저장본 없음. seed로 만든 섬 그대로 시작.</summary>
        NewIsland,

        /// <summary>내 PC의 저장본.</summary>
        Local,

        /// <summary>클라우드에서 받은 저장본.</summary>
        Cloud,
    }
}
