namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 방장 판정 결과. 허락이면 Ok, 거절이면 이유 코드(<see cref="RejectReasons"/>)를 담는다.
    /// 판정 함수는 상태를 바꾸지 않고 이것만 돌려준다. 바꾸는 건 허락된 뒤 따로 한다(판정과 적용을 나눠 테스트하기 쉽게).
    /// </summary>
    public readonly struct Verdict
    {
        public bool Ok { get; }
        public string Reason { get; }

        private Verdict(bool ok, string reason)
        {
            Ok = ok;
            Reason = reason;
        }

        public static Verdict Allow => new Verdict(true, null);
        public static Verdict Deny(string reason) => new Verdict(false, reason);

        public override string ToString() => Ok ? "허락" : "거절: " + Reason;
    }
}
