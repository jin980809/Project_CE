namespace ProjectCE.Core
{
    // 12/16 기획 시트에서 시간 단위가 ms에서 초x100으로, StatusCure Value의 단위 표시가 없음으로 바뀌어
    // 자동 생성 이름이 달라졌다(DurationSeconds → DurationValue 등). 그 이름을 쓰는 코드(SurvivalTuning)를
    // 한꺼번에 고치지 않아도 되게 옛 이름을 같은 뜻으로 이어 준다. 쓰는 곳이 새 이름으로 바뀌면 이 파일을 지운다.

    public sealed partial class StatusEffectRow
    {
        /// <summary>옛 이름. 새 코드는 DurationValue(초). 시트가 비어 있으면(기획 미정) 0.</summary>
        public float DurationSeconds => DurationValue ?? 0;

        /// <summary>옛 이름. 새 코드는 ProcIntervalValue(초).</summary>
        public float ProcIntervalSeconds => ProcIntervalValue;
    }

    public sealed partial class SurvivalStatRow
    {
        /// <summary>옛 이름. 새 코드는 HPLossDelayValue(초).</summary>
        public float? HPLossDelaySeconds => HPLossDelayValue;
    }

    public sealed partial class StatusCureRow
    {
        /// <summary>옛 이름. Value ÷ 100 (5000 → 50).</summary>
        public float ValueValue => Value / 100f;
    }
}
