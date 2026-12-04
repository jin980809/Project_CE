using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 식중독·구토·기절(docs/SURVIVAL_BALANCE.md 3장, 수치는 임시).
    // - 식중독: 180초. 체력 초당 -0.15, 체력 회복 절반, 체온 목표 +1.2°C, 최대 포만감 -20, 40초마다 절반 확률로 구토.
    //   다시 걸리면 시간이 180초로 돌아간다.
    // - 바닷물: 5분 안에 3번째로 마시면 구토, 그 뒤 5분 안에 또 마시면 10초 기절.
    // - 쉬면 남은 시간이 빨리 줄어든다(앉으면 2배, 누우면 3배).
    public sealed class SurvivorIllness
    {
        const float PoisonSeconds = 180, VomitEvery = 40, VomitChance = .5f, PoisonDamage = .15f;
        public const float PoisonFever = 1.2f, PoisonHungerCut = 20, PoisonRegenScale = .5f;
        const float SeaWindow = 300, FaintSeconds = 10;
        const int SeaVomitCount = 3;

        float poisonLeft, vomitClock, faintLeft;
        // 바닷물을 마신 시각(Time.time). 창 밖으로 나간 것은 지운다.
        readonly System.Collections.Generic.List<float> seaDrinks = new System.Collections.Generic.List<float>();
        float lastSeaVomit = float.NegativeInfinity;

        public bool Poisoned => poisonLeft > 0;
        public float PoisonLeft => poisonLeft;
        public bool Fainted => faintLeft > 0;
        public float FaintLeft => faintLeft;
        public float HealthDrain => Poisoned ? PoisonDamage : 0;
        public float RegenScale => Poisoned ? PoisonRegenScale : 1;
        public float Fever => Poisoned ? PoisonFever : 0;
        public float HungerCap => Poisoned ? PoisonHungerCut : 0;

        // 확률로 식중독에 걸린다. 걸렸으면 true.
        public bool TryPoison(float chance)
        {
            if (chance <= 0 || Random.value >= chance) return false;
            if (!Poisoned) vomitClock = 0;
            poisonLeft = PoisonSeconds;
            return true;
        }

        // 바닷물을 한 번 마셨다. 0 = 괜찮음, 1 = 구토, 2 = 기절.
        public int DrinkSeaWater()
        {
            float now = Time.time;
            seaDrinks.RemoveAll(t => now - t > SeaWindow);
            seaDrinks.Add(now);
            if (now - lastSeaVomit <= SeaWindow)
            {
                faintLeft = FaintSeconds;
                return 2;
            }
            if (seaDrinks.Count < SeaVomitCount) return 0;
            lastSeaVomit = now;
            seaDrinks.Clear();
            return 1;
        }

        // 이번 프레임에 식중독으로 토했으면 true. restScale: 쉬는 동안 남은 시간이 줄어드는 배율.
        public bool Tick(float dt, float restScale)
        {
            faintLeft = Mathf.Max(0, faintLeft - dt);
            if (!Poisoned) return false;
            poisonLeft = Mathf.Max(0, poisonLeft - dt * restScale);
            vomitClock += dt;
            if (vomitClock < VomitEvery) return false;
            vomitClock -= VomitEvery;
            return Random.value < VomitChance;
        }

        public void Reset()
        {
            poisonLeft = vomitClock = faintLeft = 0;
            seaDrinks.Clear();
            lastSeaVomit = float.NegativeInfinity;
        }
    }
}
