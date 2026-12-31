using UnityEngine;

namespace ProjectCE.Features.Survival
{
    // 생존자 포만감. 수치는 SurvivalTuning.
    // - 걷기 기준 초당 HungerPerSecond씩 준다. 달리면 더 빨리, 쉬면 덜 준다(활동 배율은 SurvivorVitals가 넘김).
    // - 0이면 체력이 서서히 줄고 자연 회복이 멈춘다.
    public sealed class SurvivorHunger
    {
        // 12-31: 100 이상은 넉넉한 구간(포만감 상태), 100 아래부터 허기·탈수.
        public const float Max = 120;

        readonly SurvivalTuning tuning;

        public SurvivorHunger(SurvivalTuning tuning)
        {
            this.tuning = tuning;
            // 시작 포만감은 기획 시트(SurvivalStat 2001 StartValue)를 따른다.
            Current = Mathf.Clamp(tuning.StartHunger, 0, Max);
        }

        public float Current { get; private set; }
        public bool Starving => Current <= 0;
        public bool Low => Current < tuning.HungerLow;

        // 초당 줄어드는 체력.
        public float HealthDrain => Starving ? tuning.StarveDamage : 0;

        // scale: 활동 배율.
        public void Tick(float dt, float scale)
        {
            Current = Mathf.Clamp(Current - tuning.HungerPerSecond * scale * dt, 0, Max);
        }

        public void Add(float amount)
        {
            Current = Mathf.Clamp(Current + amount, 0, Max);
        }

        // 다시 깨어날 때 포만감은 조금 비어 있다.
        public void Reset(float amount)
        {
            Current = Mathf.Clamp(amount, 0, Max);
        }
    }
}
