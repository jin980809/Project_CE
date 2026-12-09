namespace ProjectCE.Features.Escape
{
    /// <summary>연료통 하나의 상태. 멀티 메시지에 번호로 실리므로 순서를 바꾸지 않는다.</summary>
    public enum FuelCanState : byte
    {
        /// <summary>땅에 놓여 있음(처음 자리 또는 누가 내려놓은 자리).</summary>
        Resting,
        /// <summary>누가 두 손으로 들고 있음.</summary>
        Carried,
        /// <summary>기장에게 부어 없어짐.</summary>
        Used,
    }
}
