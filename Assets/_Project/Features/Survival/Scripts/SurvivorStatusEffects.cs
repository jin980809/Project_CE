using UnityEngine;

namespace ProjectCE.Features.Survival
{
    // 시간이 정해진 상태이상: 출혈·중독·골절. 수치는 SurvivalTuning(시트 StatusEffect).
    // 12-21 결정(상태이상 8종)으로 식중독은 중독으로 합쳐지고, 구토·경직은 없어졌다.
    // 저체온·고체온·허기·탈수·피로는 수치에서 바로 정해지므로 SurvivorVitals가 맡는다.
    // - 출혈: HP가 초당 BleedDamage씩 준다. 맞으면 확률로 걸린다(SurvivorVitals.TakeDamage). 붕대로 즉시 멈춤, 소금물로 씻으면 남은 시간 절반(TryHalve, 한 번).
    // - 중독: 지금 HP 끝에서부터 초당 VenomCoverRate씩 최대 PoisonCoverMax까지 덮어 막는다. 풀리면 덮인 만큼 돌아온다(PoisonCover).
    // - 골절: 높은 곳에서 떨어져 다치면 걸린다. 스태미나가 잠기고 이동이 느려진다.
    // 출혈·중독이 걸려 있는 동안은 HP 자연 회복이 멈춘다(BlocksRegen). 다시 걸리면 남은 시간이 처음으로. 쉬면 빨리 끝난다.
    public sealed class SurvivorStatusEffects
    {
        public enum Effect { Bleeding, Venom, Fracture }

        static readonly int Count = System.Enum.GetValues(typeof(Effect)).Length;

        readonly SurvivalTuning tuning;
        readonly float[] left = new float[Count];
        readonly bool[] halved = new bool[Count];

        public SurvivorStatusEffects(SurvivalTuning tuning) => this.tuning = tuning;

        public bool Has(Effect effect) => left[(int)effect] > 0;
        public float Left(Effect effect) => left[(int)effect];

        public bool Bleeding => Has(Effect.Bleeding);
        public bool Venom => Has(Effect.Venom);
        public bool Fracture => Has(Effect.Fracture);

        // 중독이 지금 HP 끝에서부터 덮고 있는 양(HP 단위). 중독이 풀리면 0.
        public float PoisonCover { get; private set; }

        // 초당 줄어드는 체력. 중독은 줄이지 않고 덮기만 한다(12-21).
        public float HealthDrain => Bleeding ? tuning.BleedDamage : 0;
        public bool BlocksRegen => Bleeding || Venom;

        public float Duration(Effect effect)
        {
            switch (effect)
            {
                case Effect.Bleeding: return tuning.BleedSeconds;
                case Effect.Venom: return tuning.VenomSeconds;
                default: return tuning.FractureSeconds;
            }
        }

        // 상태이상에 건다(이미 걸렸으면 시간을 처음으로).
        public void Apply(Effect effect)
        {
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

        public void Clear(Effect effect)
        {
            left[(int)effect] = 0;
            if (effect == Effect.Venom) PoisonCover = 0;
        }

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

        // restScale: 쉬는 동안 남은 시간이 줄어드는 배율.
        public void Tick(float dt, float restScale)
        {
            for (int i = 0; i < Count; i++) left[i] = Mathf.Max(0, left[i] - dt * restScale);
            PoisonCover = Venom ? Mathf.Min(tuning.PoisonCoverMax, PoisonCover + tuning.VenomCoverRate * dt) : 0;
        }

        // 저장본·방장이 보낸 남은 시간으로 맞춘다(섬 세이브). 중독이 덮은 양은 다시 0부터 쌓인다.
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
            PoisonCover = 0;
        }
    }
}
