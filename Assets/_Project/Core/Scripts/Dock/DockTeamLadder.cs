namespace ProjectCE.Core
{
    /// <summary>선착장에 함께 세운 사다리 하나. 번호는 방장이 매긴다.</summary>
    public readonly struct DockTeamLadder
    {
        public readonly int Id;
        public readonly LadderAnchor At;

        public DockTeamLadder(int id, LadderAnchor at)
        {
            Id = id;
            At = at;
        }
    }
}
