using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 생존자 스태미나(기획서 5장 달리기, 수치는 임시).
    // 달리면 초당 10씩 줄고(가득 찬 상태에서 약 10초), 달리기를 멈추고 1초 뒤부터 초당 15씩 찬다.
    // 0이 되면 지쳐서 30까지 다시 찰 때까지 달리지 못한다.
    public sealed class SurvivorStamina
    {
        public const float Max = 100;
        const float RunCost = 10, Regen = 15, RegenDelay = 1, Recover = 30;

        float sinceRun = RegenDelay;

        public float Current { get; private set; } = Max;
        // 다 써서 지친 상태. Recover까지 차야 풀린다.
        public bool Exhausted { get; private set; }
        public bool CanRun => !Exhausted && Current > 0;

        // regenScale: 배탈처럼 회복이 느려질 때 1보다 작게.
        public void Tick(float dt, bool running, float regenScale = 1)
        {
            if (running)
            {
                Current = Mathf.Max(0, Current - RunCost * dt);
                sinceRun = 0;
                if (Current <= 0) Exhausted = true;
                return;
            }
            sinceRun += dt;
            if (sinceRun >= RegenDelay) Current = Mathf.Min(Max, Current + Regen * regenScale * dt);
            if (Exhausted && Current >= Recover) Exhausted = false;
        }

        // 칼 휘두르기·방패로 막기처럼 한 번에 쓰는 양. 남은 만큼만 빠지고, 0이 되면 지친다. 회복은 달리기를 멈춘 것처럼 1초 뒤부터.
        public void Spend(float amount)
        {
            Current = Mathf.Max(0, Current - amount);
            sinceRun = 0;
            if (Current <= 0) Exhausted = true;
        }

        public void Refill()
        {
            Current = Max;
            Exhausted = false;
            sinceRun = RegenDelay;
        }
    }
}
