using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Survival
{
    // 상태이상(통합기획서 6-4): 출혈·중독·식중독·경직. 수치는 SurvivalTuning.
    // 상태이상마다 남은 시간만 가지고, 체력 감소·회복 배율·체온 상승·최대 포만감 감소는 걸린 것을 모두 합쳐 SurvivorVitals에 넘긴다.
    // 출혈·중독·식중독이 걸려 있는 동안은 HP 자연 회복이 멈춘다(BlocksRegen).
    // - 출혈: 체력이 계속 준다. 맞으면 확률로 걸린다(SurvivorVitals.TakeDamage). 붕대로 즉시 멈춤, 소금물로 씻으면 남은 시간 절반(TryHalve, 한 번).
    // - 중독: 체력 감소, 열. 독 열매·버섯·독사(아직 발생 조건 없음).
    // - 식중독: 체력 감소, 열, 최대 포만감 감소, 일정 간격마다 확률로 구토.
    // - 경직: 잠깐 움직일 수 없음. 바닷물 규칙으로 걸린다. HP 0이 되는 기절과는 다르다.
    // - 골절: 높은 곳에서 떨어져 다치면 걸린다(12-15). 이동이 느려지고 다친 걸음으로 걷는다. 시트에 없어 시간·배율은 SurvivalTuning.
    // 다시 걸리면 남은 시간이 처음으로 돌아간다. 쉬면 출혈·중독·식중독·골절이 빨리 끝난다(경직은 그대로).
    public sealed class SurvivorStatusEffects
    {
        public enum Effect { Bleeding, Venom, FoodPoisoning, Stiff, Fracture }

        static readonly int Count = System.Enum.GetValues(typeof(Effect)).Length;

        readonly SurvivalTuning tuning;
        readonly float[] left = new float[Count];
        readonly bool[] halved = new bool[Count];
        float vomitClock;
        // 바닷물을 마신 시각(Time.time). 창 밖으로 나간 것은 지운다.
        readonly List<float> seaDrinks = new List<float>();
        float lastSeaVomit = float.NegativeInfinity;

        public SurvivorStatusEffects(SurvivalTuning tuning) => this.tuning = tuning;

        public bool Has(Effect effect) => left[(int)effect] > 0;
        public float Left(Effect effect) => left[(int)effect];
        public bool Any
        {
            get
            {
                for (int i = 0; i < Count; i++) if (left[i] > 0) return true;
                return false;
            }
        }

        public bool Bleeding => Has(Effect.Bleeding);
        public bool Venom => Has(Effect.Venom);
        public bool FoodPoisoning => Has(Effect.FoodPoisoning);
        public bool Stiff => Has(Effect.Stiff);
        public bool Fracture => Has(Effect.Fracture);

        // 초당 줄어드는 체력(걸린 것의 합).
        public float HealthDrain => (Bleeding ? tuning.BleedDamage : 0) + (Venom ? tuning.VenomDamage : 0) + (FoodPoisoning ? tuning.FoodPoisonDamage : 0);
        // 출혈·중독·식중독 중 하나라도 걸려 있으면 HP 자연 회복이 멈춘다(12-07 확정 R-13). 경직은 해당 없음.
        public bool BlocksRegen => Bleeding || Venom || FoodPoisoning;
        // 목표 체온에 더하는 값(걸린 것의 합).
        public float Fever => (Venom ? tuning.VenomFever : 0) + (FoodPoisoning ? tuning.FoodPoisonFever : 0);
        // 최대 포만감에서 빼는 값.
        public float HungerCap => FoodPoisoning ? tuning.FoodPoisonHungerCut : 0;

        public float Duration(Effect effect)
        {
            switch (effect)
            {
                case Effect.Bleeding: return tuning.BleedSeconds;
                case Effect.Venom: return tuning.VenomSeconds;
                case Effect.FoodPoisoning: return tuning.FoodPoisonSeconds;
                case Effect.Fracture: return tuning.FractureSeconds;
                default: return tuning.StiffSeconds;
            }
        }

        // 상태이상에 건다(이미 걸렸으면 시간을 처음으로).
        public void Apply(Effect effect)
        {
            if (effect == Effect.FoodPoisoning && !FoodPoisoning) vomitClock = 0;
            left[(int)effect] = Duration(effect);
            halved[(int)effect] = false;
        }

        // 확률로 건다. 걸렸으면 true.
        public bool TryApply(Effect effect, float chance)
        {
            if (chance <= 0 || Random.value >= chance) return false;
            Apply(effect);
            return true;
        }

        public void Clear(Effect effect) => left[(int)effect] = 0;

        // 남은 시간을 줄인다(소금물로 상처 씻기, 비율은 시트 StatusCure 4102 → 지금 절반). 걸릴 때마다 한 번만 된다. 줄였으면 true.
        public bool TryHalve(Effect effect)
        {
            if (!Has(effect) || halved[(int)effect]) return false;
            left[(int)effect] *= tuning.SeaWashRemain;
            halved[(int)effect] = true;
            return true;
        }

        // 이번에 걸린 것을 이미 절반으로 줄였는지.
        public bool Halved(Effect effect) => halved[(int)effect];

        // 바닷물을 한 번 마셨다. 0 = 괜찮음, 1 = 구토, 2 = 경직.
        public int DrinkSeaWater()
        {
            float now = Time.time;
            seaDrinks.RemoveAll(t => now - t > tuning.SeaWindow);
            seaDrinks.Add(now);
            if (now - lastSeaVomit <= tuning.SeaWindow)
            {
                Apply(Effect.Stiff);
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
            bool poisoned = FoodPoisoning;
            for (int i = 0; i < Count; i++)
            {
                float scale = i == (int)Effect.Stiff ? 1 : restScale;
                left[i] = Mathf.Max(0, left[i] - dt * scale);
            }
            if (!poisoned) return false;
            vomitClock += dt;
            if (vomitClock < tuning.VomitEvery) return false;
            vomitClock -= tuning.VomitEvery;
            return Random.value < tuning.VomitChance;
        }

        // 저장본·방장이 보낸 남은 시간으로 맞춘다(섬 세이브). 바닷물·구토 기록은 처음으로.
        public void Restore(Effect effect, float seconds)
        {
            left[(int)effect] = Mathf.Max(0, seconds);
            halved[(int)effect] = false;
        }

        public void Reset()
        {
            for (int i = 0; i < Count; i++)
            {
                left[i] = 0;
                halved[i] = false;
            }
            vomitClock = 0;
            seaDrinks.Clear();
            lastSeaVomit = float.NegativeInfinity;
        }
    }
}
