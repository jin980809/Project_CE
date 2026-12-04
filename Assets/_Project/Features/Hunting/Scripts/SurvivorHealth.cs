using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 생존자 체력과 부상 단계.
    // 경상(75% 이상): 지장 없음, 안 맞으면 저절로 회복.
    // 중상(50% 이상): 절뚝임. 상처를 치료하기 전에는 회복하지 않는다.
    // 위급(50% 미만): 기어 다님. 지혈하기 전에는 피가 계속 흘러 체력이 준다. 지혈하면 천천히 회복해 50%를 넘어야 다시 일어선다.
    // 사망(0): IslandField가 가진 것을 모두 잃고 처음 자리에서 다시 시작하게 한다.
    public sealed class SurvivorHealth : IDamageable
    {
        public enum Injury { Light, Serious, Critical, Dead }

        public const float Max = 100;
        // 단계 경계(체력 비율). 이 값 이상이면 그 단계보다 가볍다.
        public const float LightAbove = .75f * Max, SeriousAbove = .5f * Max;
        // 맞은 직후 연속으로 맞지 않게 하는 무적 시간. 돌진 한 번이 두 번 들어가는 것도 막는다.
        const float InvulnerableSeconds = 1;
        // 경상이거나 치료한 상처는, 이만큼 안 맞으면 초당 회복량만큼 낫는다(docs/SURVIVAL_BALANCE.md 0장: 초당 0.5).
        const float RegenDelay = 10, LightRegen = .5f, TreatedRegen = .5f;
        // 위급: 지혈 전 초당 출혈량(49에서 약 1분 40초 뒤 사망), 지혈 뒤 초당 회복량(20에서 50까지 약 2분).
        const float BleedRate = .5f, CriticalRegen = .25f;
        // 사망 화면을 보여 주는 시간. 그 뒤 처음 자리에서 다시 시작한다.
        const float DeathSeconds = 4;
        // 맞았을 때 체력 표시가 붉게 번쩍이는 시간.
        const float FlashSeconds = .5f;

        float invulnerable, sinceHit = RegenDelay, deathTime, flash;

        public float Current { get; private set; } = Max;
        // 지금 상처를 치료(지혈)했는지. 75% 아래로 떨어지는 피해를 받으면 다시 벌어진다.
        public bool Treated { get; private set; } = true;
        public Injury Level => Current <= 0 ? Injury.Dead : Current < SeriousAbove ? Injury.Critical : Current < LightAbove ? Injury.Serious : Injury.Light;
        public bool Dead => Level == Injury.Dead;
        public bool Bleeding => Level == Injury.Critical && !Treated;
        // 치료할 상처가 있으면 true(경상은 치료가 필요 없다).
        public bool NeedsTreatment => !Treated && (Level == Injury.Serious || Level == Injury.Critical);
        public bool Alive => !Dead;
        // 사망 화면이 끝나 다시 시작할 차례면 true.
        public bool RespawnDue => Dead && deathTime <= 0;
        public float DeathLeft => Mathf.Max(0, deathTime);
        // 0..1, 맞은 직후 1에서 줄어든다.
        public float Flash => flash / FlashSeconds;

        public bool TakeDamage(float amount, Vector3 source)
        {
            if (Dead || invulnerable > 0 || amount <= 0) return false;
            Hurt(amount);
            invulnerable = InvulnerableSeconds;
            return true;
        }

        // 불로 지혈할 때처럼 스스로 체력을 쓴다. 무적 시간과 상관없고, 이것으로는 죽지 않는다(최소 1).
        public void Spend(float amount)
        {
            if (Dead || amount <= 0) return;
            Current = Mathf.Max(1, Current - amount);
            sinceHit = 0;
            flash = FlashSeconds;
        }

        // 굶주림·배탈처럼 몸이 서서히 축나는 것. 상처를 열지 않고 깜빡이지도 않지만, 0이 되면 죽는다.
        public void Drain(float amount)
        {
            if (Dead || amount <= 0) return;
            Current = Mathf.Max(0, Current - amount);
            if (Current <= 0) deathTime = DeathSeconds;
        }

        // 굶주리거나 목이 바짝 마른 동안은 자연 회복이 멈춘다(IslandField가 매 프레임 정함).
        public bool NoRegen { get; set; }

        // 자연 회복 배율. 식중독이면 줄고 쉬면 는다(IslandField가 매 프레임 정함).
        public float RegenScale { get; set; } = 1;

        // 맞은 횟수. 바뀌면 쉬던 생존자를 일으킨다.
        public int Hits { get; private set; }

        // 상처를 감싸거나 지졌다. 출혈이 멈추고 회복이 시작된다.
        public void Treat()
        {
            if (Dead) return;
            Treated = true;
        }

        public void Revive()
        {
            Current = Max;
            Treated = true;
            sinceHit = RegenDelay;
            invulnerable = InvulnerableSeconds;
            deathTime = 0;
            flash = 0;
        }

        void Hurt(float amount)
        {
            Current = Mathf.Max(0, Current - amount);
            sinceHit = 0;
            flash = FlashSeconds;
            Hits++;
            // 중상 이상이 되는 피해는 상처를 (다시) 연다.
            if (Current < LightAbove) Treated = false;
            if (Current <= 0) deathTime = DeathSeconds;
        }

        public void Tick(float dt)
        {
            invulnerable -= dt;
            flash = Mathf.Max(0, flash - dt);
            if (Dead)
            {
                deathTime -= dt;
                return;
            }
            sinceHit += dt;
            if (NoRegen && (Level != Injury.Critical || Treated)) return;
            switch (Level)
            {
                case Injury.Critical:
                    // 출혈은 맞은 직후부터 계속된다. 지혈한 뒤에는 쉬지 않아도 아주 천천히 낫는다.
                    if (!Treated)
                    {
                        Current = Mathf.Max(0, Current - BleedRate * dt);
                        if (Current <= 0) deathTime = DeathSeconds;
                    }
                    else Current = Mathf.Min(Max, Current + CriticalRegen * RegenScale * dt);
                    break;
                case Injury.Serious:
                    if (Treated && sinceHit >= RegenDelay) Current = Mathf.Min(Max, Current + TreatedRegen * RegenScale * dt);
                    break;
                default:
                    if (sinceHit >= RegenDelay) Current = Mathf.Min(Max, Current + LightRegen * RegenScale * dt);
                    break;
            }
        }
    }
}
