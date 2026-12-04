using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 생존자 수분(기획서 5-1 목마름, 수치는 임시).
    // - 수분 100이 약 15분에 0이 된다(허기보다 조금 느림). 달리면 1.5배로 줄어든다.
    // - 아직 물을 마실 방법(수원·수통, 기획서 5-2)이 없어서, 0이 돼도 체력은 줄이지 않는다. 마시기가 생기면 HurtsWhenEmpty를 켠다.
    public sealed class SurvivorThirst
    {
        public const float Max = 100;
        const float EmptySeconds = 900, RunScale = 1.5f, ParchDamage = .25f;
        static readonly bool HurtsWhenEmpty = false;

        public float Current { get; private set; } = Max;
        public bool Parched => Current <= 0;
        public bool Hurts => HurtsWhenEmpty;

        // 초당 줄어드는 체력.
        public float HealthDrain => HurtsWhenEmpty && Parched ? ParchDamage : 0;

        public void Tick(float dt, bool running)
        {
            Current = Mathf.Max(0, Current - Max / EmptySeconds * (running ? RunScale : 1) * dt);
        }

        public void Drink(float amount)
        {
            Current = Mathf.Min(Max, Current + Mathf.Max(0, amount));
        }

        // 다시 깨어날 때.
        public void Reset(float amount)
        {
            Current = Mathf.Clamp(amount, 0, Max);
        }
    }
}
