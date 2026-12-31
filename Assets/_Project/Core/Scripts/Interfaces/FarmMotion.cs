namespace ProjectCE.Core
{
    /// <summary>농사·목축에서 손으로 하는 한 번 동작(12-31). 밭 갈기는 누르고 있는 동안 되풀이하므로 IGatherWorker.BeginTill로 따로 튼다.</summary>
    public enum FarmMotion : byte
    {
        Plant,
        Water,
        Harvest,
        Feed,
        /// <summary>올가미 던지기.</summary>
        Catch,
        /// <summary>안고 있던 동물 내려놓기.</summary>
        Release,
    }
}
