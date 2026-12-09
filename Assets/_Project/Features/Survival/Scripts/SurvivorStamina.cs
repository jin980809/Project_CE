using UnityEngine;

namespace ProjectCE.Features.Survival
{
    // 생존자 스태미나. 수치는 SurvivalTuning.
    // 달리면 초당 RunCost씩 줄고, 달리기를 멈추고 StaminaRegenDelay 뒤부터 초당 StaminaRegen씩 찬다.
    // 0이 되면 지쳐서 ExhaustRecover까지 다시 찰 때까지 달리지 못한다.
    public sealed class SurvivorStamina
    {
        public const float Max = 100;

        readonly SurvivalTuning tuning;
        float sinceRun;

        public SurvivorStamina(SurvivalTuning tuning)
        {
            this.tuning = tuning;
            sinceRun = tuning.StaminaRegenDelay;
        }

        public float Current { get; private set; } = Max;
        // 다 써서 지친 상태. ExhaustRecover까지 차야 풀린다.
        public bool Exhausted { get; private set; }
        public bool CanRun => !Exhausted && Current > 0;

        // regenScale: 쉬면 크게, 배탈처럼 회복이 느려질 때 작게.
        public void Tick(float dt, bool running, float regenScale = 1)
        {
            if (running && !tuning.StaminaDrainOff)
            {
                Current = Mathf.Max(0, Current - tuning.RunCost * dt);
                sinceRun = 0;
                if (Current <= 0) Exhausted = true;
                return;
            }
            sinceRun += dt;
            if (sinceRun >= tuning.StaminaRegenDelay) Current = Mathf.Min(Max, Current + tuning.StaminaRegen * regenScale * dt);
            if (Exhausted && Current >= tuning.ExhaustRecover) Exhausted = false;
        }

        // 칼 휘두르기·방패로 막기처럼 한 번에 쓰는 양. 남은 만큼만 빠지고, 0이 되면 지친다. 회복은 달리기를 멈춘 것처럼 잠시 뒤부터.
        public void Spend(float amount)
        {
            // 소모를 꺼 두었으면(SurvivalTuning, 당분간) 아무것도 빼지 않는다. 회복도 멈추지 않는다.
            if (tuning.StaminaDrainOff) return;
            Current = Mathf.Max(0, Current - amount);
            sinceRun = 0;
            if (Current <= 0) Exhausted = true;
        }

        // 저장본·방장이 보낸 값으로 맞춘다(섬 세이브).
        public void Restore(float value)
        {
            Current = Mathf.Clamp(value, 0, Max);
            Exhausted = Current <= 0;
            sinceRun = tuning.StaminaRegenDelay;
        }

        public void Refill()
        {
            Current = Max;
            Exhausted = false;
            sinceRun = tuning.StaminaRegenDelay;
        }
    }
}
