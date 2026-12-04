using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 생존자 포만감(docs/SURVIVAL_BALANCE.md 0·2장, 수치는 임시).
    // - 100이 걷기 기준 15분에 0이 된다. 달리면 2배, 쉬면 덜 준다(배율은 IslandField가 넘김).
    // - 0이면 체력이 서서히 줄고(초당 .25) 자연 회복이 멈춘다.
    // - 식중독이면 최대 포만감이 줄어든다(cap). 식중독 자체는 SurvivorIllness가 맡는다.
    public sealed class SurvivorHunger
    {
        public const float Max = 100, Low = 30;
        const float EmptySeconds = 900, StarveDamage = .25f;

        public float Current { get; private set; } = Max;
        public bool Starving => Current <= 0;

        // 초당 줄어드는 체력.
        public float HealthDrain => Starving ? StarveDamage : 0;

        // scale: 활동 배율(달리기 2, 쉬기 .5~.7). cap: 지금 최대 포만감에서 빠지는 양.
        public void Tick(float dt, float scale, float cap)
        {
            Current = Mathf.Clamp(Current - Max / EmptySeconds * scale * dt, 0, Max - cap);
        }

        public void Add(float amount, float cap)
        {
            Current = Mathf.Clamp(Current + amount, 0, Max - cap);
        }

        // 다시 깨어날 때 포만감은 조금 비어 있다.
        public void Reset(float amount)
        {
            Current = Mathf.Clamp(amount, 0, Max);
        }
    }
}
