namespace ProjectCE.Core
{
    /// <summary>방장과 이어져 있지 않을 때(씬만 따로 켰거나, 이미 출발한 방에 늦게 와서 혼자일 때) 이 PC가 스스로 정하는 공동 상태.</summary>
    public sealed class DockSoloTeam
    {
        private readonly DockTeam _team = new DockTeam();

        public DockTeamView View { get; private set; }

        public DockSoloTeam() => View = _team.For(0);

        public void Ask(DockAsk what, int number, LadderAnchor at)
        {
            if (_team.Ask(0, what, number, at)) View = _team.For(0);
        }
    }
}
