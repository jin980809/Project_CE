namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 생존 수치가 1초에 좋아질 수 있는 최대량(B2). 방장이 참가자의 수치 보고를 검사할 때 쓴다.
    /// 값은 방장 PC의 SurvivalTuning에서 가장 빠른 경우(눕기·쉬기)로 채운다(모두 같은 빌드라 같음).
    /// 나빠지는 쪽(맞기·굶기)은 자기 손해라 보지 않는다.
    /// Unity 없이 도는 순수 코드다(서버 테스트 프로젝트에서 자동 테스트).
    /// </summary>
    public struct VitalsLimits
    {
        /// <summary>체력 회복(초당, 쉬기·포만감 상태 배율과 음식 회복 포함 최대).</summary>
        public float HealthRegen;

        /// <summary>스태미나 회복(초당, 쉬기·포만감 상태 배율 포함 최대).</summary>
        public float StaminaRegen;

        /// <summary>체온이 오르거나 내리는 최대 속도(°C/초).</summary>
        public float TemperatureRate;

        /// <summary>상태이상 남은 시간이 줄어드는 최대 배율(쉬면 빨리 나음).</summary>
        public float EffectDecay;

        /// <summary>손으로 떠 마실 때 오르는 수분(초당 최대). 물가에 있을 때만 인정한다.</summary>
        public float HandDrinkPerSecond;

        /// <summary>쓰러졌다 깨어날 때의 체력·포만감·수분(H-05).</summary>
        public float WakeHealth;
        public float WakeHunger;
        public float WakeThirst;

        /// <summary>쓰러져 있는 최소 시간(초). 이보다 빨리 깨어나면 기록한다.</summary>
        public float FaintSeconds;
    }
}
