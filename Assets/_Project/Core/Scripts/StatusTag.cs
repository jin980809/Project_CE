namespace ProjectCE.Core
{
    /// <summary>
    /// 생존 HUD 아래쪽에 띄우는 상태 한 줄(예: "수분 2단계 · 시야 흐림").
    /// Level: 1·2 = 가벼움(회색), 3 = 심함(주황), 4 = 체력이 줄고 있음(빨강).
    /// </summary>
    public readonly struct StatusTag
    {
        public readonly string Text;
        public readonly int Level;

        public StatusTag(string text, int level)
        {
            Text = text;
            Level = level;
        }
    }
}
