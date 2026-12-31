using UnityEngine;

namespace ProjectCE.Features.Survival
{
    // 생존자 수분. 수치는 SurvivalTuning.
    // - 걷기 기준 초당 ThirstPerSecond씩 준다. 달리면 더 빨리, 쉬면 덜 준다(활동 배율은 SurvivorVitals가 넘김).
    // - 0이면 체력이 서서히 준다.
    public sealed class SurvivorThirst
    {
        // 12-31: 100 이상은 넉넉한 구간(포만감 상태), 100 아래부터 허기·탈수.
        public const float Max = 120;

        readonly SurvivalTuning tuning;

        public SurvivorThirst(SurvivalTuning tuning)
        {
            this.tuning = tuning;
            // 시작 수분은 기획 시트(SurvivalStat 2002 StartValue)를 따른다.
            Current = Mathf.Clamp(tuning.StartThirst, 0, Max);
        }

        public float Current { get; private set; }
        public bool Parched => Current <= 0;
        // 초당 줄어드는 체력.
        public float HealthDrain => Parched ? tuning.ParchDamage : 0;

        public void Tick(float dt, float scale)
        {
            Current = Mathf.Max(0, Current - tuning.ThirstPerSecond * scale * dt);
        }

        // 마신다. 바닷물처럼 음수면 오히려 준다.
        public void Drink(float amount)
        {
            Current = Mathf.Clamp(Current + amount, 0, Max);
        }

        public void Reset(float amount)
        {
            Current = Mathf.Clamp(amount, 0, Max);
        }
    }
}
