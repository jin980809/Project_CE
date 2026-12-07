using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Survival
{
    // 식중독·구토·경직. 수치는 SurvivalTuning.
    // - 식중독: 체력이 서서히 줄고, 체력 회복이 느려지고, 목표 체온이 오르고, 최대 포만감이 준다. 일정 간격마다 확률로 구토.
    //   다시 걸리면 시간이 처음으로 돌아간다.
    // - 바닷물: 창 안에서 여러 번 마시면 구토, 그 뒤 창 안에서 또 마시면 잠깐 경직(쓰러져 움직일 수 없음).
    // - 쉬면 남은 시간이 빨리 줄어든다(배율은 SurvivorVitals가 넘김).
    // 경직은 통합기획서 6-4의 상태이상으로, HP 0이 되는 기절과는 다르다. 기획서에는 발생 조건이 아직 없어 바닷물 규칙을 그대로 쓴다.
    public sealed class SurvivorIllness
    {
        readonly SurvivalTuning tuning;
        float poisonLeft, vomitClock, stiffLeft;
        // 바닷물을 마신 시각(Time.time). 창 밖으로 나간 것은 지운다.
        readonly List<float> seaDrinks = new List<float>();
        float lastSeaVomit = float.NegativeInfinity;

        public SurvivorIllness(SurvivalTuning tuning) => this.tuning = tuning;

        public bool Poisoned => poisonLeft > 0;
        public float PoisonLeft => poisonLeft;
        public bool Stiff => stiffLeft > 0;
        public float StiffLeft => stiffLeft;
        public float HealthDrain => Poisoned ? tuning.PoisonDamage : 0;
        public float RegenScale => Poisoned ? tuning.PoisonRegenScale : 1;
        public float Fever => Poisoned ? tuning.PoisonFever : 0;
        public float HungerCap => Poisoned ? tuning.PoisonHungerCut : 0;

        // 확률로 식중독에 걸린다. 걸렸으면 true.
        public bool TryPoison(float chance)
        {
            if (chance <= 0 || Random.value >= chance) return false;
            if (!Poisoned) vomitClock = 0;
            poisonLeft = tuning.PoisonSeconds;
            return true;
        }

        // 바닷물을 한 번 마셨다. 0 = 괜찮음, 1 = 구토, 2 = 경직.
        public int DrinkSeaWater()
        {
            float now = Time.time;
            seaDrinks.RemoveAll(t => now - t > tuning.SeaWindow);
            seaDrinks.Add(now);
            if (now - lastSeaVomit <= tuning.SeaWindow)
            {
                stiffLeft = tuning.StiffSeconds;
                return 2;
            }
            if (seaDrinks.Count < tuning.SeaVomitCount) return 0;
            lastSeaVomit = now;
            seaDrinks.Clear();
            return 1;
        }

        // 이번 프레임에 식중독으로 토했으면 true. restScale: 쉬는 동안 남은 시간이 줄어드는 배율.
        public bool Tick(float dt, float restScale)
        {
            stiffLeft = Mathf.Max(0, stiffLeft - dt);
            if (!Poisoned) return false;
            poisonLeft = Mathf.Max(0, poisonLeft - dt * restScale);
            vomitClock += dt;
            if (vomitClock < tuning.VomitEvery) return false;
            vomitClock -= tuning.VomitEvery;
            return Random.value < tuning.VomitChance;
        }

        public void Reset()
        {
            poisonLeft = vomitClock = stiffLeft = 0;
            seaDrinks.Clear();
            lastSeaVomit = float.NegativeInfinity;
        }
    }
}
