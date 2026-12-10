namespace ProjectCE.Features.Escape
{
    /// <summary>비행기 수리 단계. 기장에게 넣은 연료통 개수로 정한다(<see cref="EscapeFuel.Stage"/>).</summary>
    public enum PlaneStage
    {
        /// <summary>부서진 채(연료통을 아직 안 넣음).</summary>
        Damaged,
        /// <summary>기장이 부러진 날개를 고치는 중.</summary>
        Repairing,
        /// <summary>다 고침. 방장이 기장에게 떠나기를 고를 수 있다.</summary>
        Repaired,
    }
}
