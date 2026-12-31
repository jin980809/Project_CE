using UnityEngine;

namespace ProjectCE.Features.Survival
{
    // 생존자 스태미나. 수치는 SurvivalTuning.
    // 달리면 초당 RunCost씩 줄고, 쓰기를 멈추고 StaminaRegenDelay 뒤부터 초당 StaminaRegen씩 찬다.
    // 0이 되면 지쳐서 ExhaustRecover까지 다시 찰 때까지 달리지 못한다.
    // 12-21 상태이상(SurvivorVitals가 매 프레임 정함):
    // - Blocked: 피로·허기·탈수가 막은 양. 최대치 오른쪽 끝을 막아 그 위로는 차지 않는다.
    // - Locked: 골절. 스태미나를 쓰는 동작(달리기·점프·수영 가속·잠수·공격)을 못 한다.
    // - RegenScale·CostScale: 회복 배율은 곱하고, 소모 증가는 더해서 넘겨받는다.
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

        // 피로·허기·탈수로 막힌 양(0 ~ Max). 지금 채울 수 있는 최대치는 Max - Blocked.
        public float Blocked { get; set; }
        // 골절로 잠김.
        public bool Locked { get; set; }
        // 소모 배율(고체온·탈수면 커짐).
        public float CostScale { get; set; } = 1;

        public float Room => Max - Blocked;
        // 스태미나를 쓰는 동작을 할 수 있는지(지치지 않았고 골절이 아님).
        public bool Usable => !Exhausted && !Locked;
        public bool CanRun => Usable && Current > 0;

        // regenScale: 쉬면 크게, 허기·탈수·저체온이면 작게.
        // working: 나무·바위를 캐는 중. 치는 사이(약 3초)에 다 차 버리지 않게 회복을 멈춘다(12-31 사용자).
        public void Tick(float dt, bool running, float regenScale = 1, bool working = false)
        {
            if (Current > Room) Current = Room;
            if (running && !tuning.StaminaDrainOff)
            {
                Current = Mathf.Max(0, Current - tuning.RunCost * CostScale * dt);
                sinceRun = 0;
                if (Current <= 0) Exhausted = true;
                return;
            }
            if (working && !tuning.StaminaDrainOff)
            {
                sinceRun = 0;
                return;
            }
            sinceRun += dt;
            if (sinceRun >= tuning.StaminaRegenDelay) Current = Mathf.Min(Room, Current + tuning.StaminaRegen * regenScale * dt);
            // 막힌 칸 때문에 남은 자리가 없으면 달리지 않아도 지친 상태다.
            if (Current <= 0) Exhausted = true;
            else if (Exhausted && Current >= RecoverAt) Exhausted = false;
        }

        // 지친 뒤 다시 움직일 수 있는 양. 많이 막혀 ExhaustRecover까지 찰 수 없으면 남은 자리의 절반으로 낮춘다(영영 풀리지 않게).
        float RecoverAt => Mathf.Max(1, Mathf.Min(tuning.ExhaustRecover, Room * .5f));

        // 작업(벌목·건설·손질 등)하는 동안 매 프레임 부른다. 회복이 빨라 멈추지 않으면 쓴 만큼 바로 다시 찬다(12-31).
        public void HoldRegen() => sinceRun = 0;

        // 칼 휘두르기·점프처럼 한 번에 쓰는 양(초당 소모는 dt를 곱해 넘긴다). 남은 만큼만 빠지고, 0이 되면 지친다. 회복은 잠시 뒤부터.
        public void Spend(float amount)
        {
            // 소모를 꺼 두었으면(SurvivalTuning) 아무것도 빼지 않는다. 회복도 멈추지 않는다.
            if (tuning.StaminaDrainOff) return;
            Current = Mathf.Max(0, Current - amount * CostScale);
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
            Current = Room;
            Exhausted = false;
            sinceRun = tuning.StaminaRegenDelay;
        }
    }
}
