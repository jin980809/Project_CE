namespace ProjectCE.Core.Api
{
    public sealed class RegisterResult
    {
        public long AccountId { get; set; }

        /// <summary>비밀번호를 잊었을 때 쓰는 복구 코드. 이때 한 번만 받으므로 반드시 사용자에게 보여 준다.</summary>
        public string RecoveryCode { get; set; }
    }
}