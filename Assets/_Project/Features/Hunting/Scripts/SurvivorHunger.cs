using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 생존자 허기와 배탈(기획서 5-1, 수치는 임시. 12/3 결정: 하루에 한 끼 반, 날고기는 절반 확률로 배탈).
    // - 허기 100이 약 12분에 0이 된다(하루 17분에 한 끼 반). 달리면 2배로 줄어든다.
    // - 0이면 체력이 서서히 줄고(초당 .25, 체력 100이면 약 7분) 자연 회복이 멈춘다.
    // - 배탈: 90초 동안 처음 45초에 걸쳐 점점 심해지고 끝날 무렵 가라앉는다. 심한 만큼 체력이 줄고(최대 초당 .3)
    //   스태미나 회복이 느려진다(최대 60%). 그동안 자연 회복도 멈춘다. 다시 날고기를 먹고 배탈이 나면 시간이 다시 90초가 된다.
    public sealed class SurvivorHunger
    {
        public const float Max = 100, Low = 30;
        const float EmptySeconds = 720, RunScale = 2, StarveDamage = .25f;
        const float SickSeconds = 90, SickRamp = 45, SickFade = 20, SickDamage = .3f, SickStaminaCut = .6f;

        float sickTime, sickLeft;

        public float Current { get; private set; } = Max;
        public bool Starving => Current <= 0;
        public bool Sick => sickLeft > 0;
        // 배탈이 얼마나 심한지 0~1.
        public float Sickness => Sick ? Mathf.Min(Mathf.Clamp01(sickTime / SickRamp), Mathf.Clamp01(sickLeft / SickFade)) : 0;

        // 초당 줄어드는 체력.
        public float HealthDrain => (Starving ? StarveDamage : 0) + Sickness * SickDamage;
        public float StaminaRegenScale => 1 - SickStaminaCut * Sickness;
        public bool BlocksRegen => Starving || Sick;

        public void Tick(float dt, bool running)
        {
            Current = Mathf.Max(0, Current - Max / EmptySeconds * (running ? RunScale : 1) * dt);
            if (!Sick) return;
            sickTime += dt;
            sickLeft = Mathf.Max(0, sickLeft - dt);
        }

        // 먹는다. 날것이면 절반 확률로 배탈이 나고 true를 돌려준다.
        public bool Eat(ResourceType food)
        {
            Current = Mathf.Min(Max, Current + Food.Hunger(food));
            if (!Food.IsRaw(food) || Random.value >= Food.RawSickChance) return false;
            if (!Sick) sickTime = 0;
            sickLeft = SickSeconds;
            return true;
        }

        // 다시 깨어날 때. 배탈은 낫고 허기는 조금 비어 있다.
        public void Reset(float amount)
        {
            Current = Mathf.Clamp(amount, 0, Max);
            sickTime = sickLeft = 0;
        }
    }
}
