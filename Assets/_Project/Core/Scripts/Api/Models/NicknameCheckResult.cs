namespace ProjectCE.Core.Api
{
    public sealed class NicknameCheckResult
    {
        public string Nickname { get; set; }
        public bool Available { get; set; }

        /// <summary>쓸 수 없는 이유. NICKNAME_INVALID, NICKNAME_TAKEN, NICKNAME_PROFANITY 중 하나. 쓸 수 있으면 null.</summary>
        public string Reason { get; set; }
    }
}