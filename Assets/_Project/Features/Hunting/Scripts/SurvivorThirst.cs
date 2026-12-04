using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 생존자 수분(docs/SURVIVAL_BALANCE.md 0·1장, 수치는 임시).
    // - 100이 걷기 기준 10분에 0이 된다. 달리면 2배, 쉬면 덜 준다(배율은 IslandField가 넘김).
    // - 0이면 체력이 서서히 준다(초당 .25).
    public sealed class SurvivorThirst
    {
        public const float Max = 100;
        const float EmptySeconds = 600, ParchDamage = .25f;

        public float Current { get; private set; } = Max;
        public bool Parched => Current <= 0;
        // 초당 줄어드는 체력.
        public float HealthDrain => Parched ? ParchDamage : 0;

        public void Tick(float dt, float scale)
        {
            Current = Mathf.Max(0, Current - Max / EmptySeconds * scale * dt);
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
