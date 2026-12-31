using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Survival
{
    // 생존자 HP(통합기획서 6-3). 수치는 SurvivalTuning.
    // - 동물 공격, 생존 수치(포만감·수분·체온), 출혈로 준다. 중독은 줄이지 않고 끝에서부터 덮는다(Cover, 12-21). 몸이 축나는 감소는 SurvivorVitals가 Drain으로 넣는다.
    // - 맞은 뒤 RegenDelay가 지나면 저절로 회복한다. 허기·탈수·체온 이상·출혈·중독이면 멈추고, 휴식 배율을 받는다.
    // - HP 0이면 기절한다(사망·부활 없음). 기절 화면이 끝나면 부르는 쪽(IslandField)이 거점에서 깨운다(솔로, H-05).
    //   서 있는 동료가 있으면 AllyRescueSeconds 동안 기다리고, 동료가 거점에서 깨운다. 시간이 지나면 재료를 잃고 거점에서 깨어난다(H-03). 전원 기절 롤백(H-04)은 아직 없다.
    public sealed class SurvivorHealth : IDamageable
    {
        public const float Max = 100;
        // 맞았을 때 체력 표시가 붉게 번쩍이는 시간(연출이라 수치표에 두지 않는다).
        const float FlashSeconds = .5f;

        readonly SurvivalTuning tuning;
        float invulnerable, sinceHit, faintTime, flash, mending;

        public SurvivorHealth(SurvivalTuning tuning)
        {
            this.tuning = tuning;
            sinceHit = tuning.RegenDelay;
        }

        /// <summary>무엇으로 HP가 0이 됐는지(쓰러진 원인 로그용).</summary>
        public enum FaintReason { None, Hit, Drain, Poison }

        public FaintReason FaintedBy { get; private set; }

        public float Current { get; private set; } = Max;
        public bool Fainted => Current <= 0;
        public bool Alive => !Fainted;
        // 기절 화면이 끝나 깨어날 차례면 true.
        public bool WakeDue => Fainted && faintTime <= 0;
        public float FaintLeft => Mathf.Max(0, faintTime);
        // 0..1, 맞은 직후 1에서 줄어든다.
        public float Flash => flash / FlashSeconds;

        // 허기·탈수·체온 이상·출혈·중독인 동안은 자연 회복이 멈춘다(SurvivorVitals가 매 프레임 정함).
        public bool NoRegen { get; set; }

        // 자연 회복 배율. 쉬면 는다(SurvivorVitals가 매 프레임 정함).
        public float RegenScale { get; set; } = 1;

        // 맞은 횟수. 바뀌면 쉬던 생존자를 일으킨다.
        public int Hits { get; private set; }

        public bool TakeDamage(float amount, Vector3 source)
        {
            if (Fainted || invulnerable > 0 || amount <= 0) return false;
            Current = Mathf.Max(0, Current - amount);
            sinceHit = 0;
            flash = FlashSeconds;
            Hits++;
            invulnerable = tuning.InvulnerableSeconds;
            if (Fainted) Faint(FaintReason.Hit);
            return true;
        }

        // 중독이 지금 HP 끝에서부터 덮어 막은 양(12-21). 남은 HP가 다 덮이면 기절한다. SurvivorVitals가 매 프레임 넣는다.
        public void Cover(float amount)
        {
            if (Fainted || amount <= 0 || Current > amount) return;
            Current = 0;
            Faint(FaintReason.Poison);
        }

        void Faint(FaintReason reason)
        {
            FaintedBy = reason;
            mending = 0;
            faintTime = tuning.FaintSeconds;
        }

        // 굶주림·상태이상처럼 몸이 서서히 축나는 것. 깜빡이지 않지만, 0이 되면 기절한다.
        public void Drain(float amount)
        {
            if (Fainted || amount <= 0) return;
            Current = Mathf.Max(0, Current - amount);
            if (Fainted) Faint(FaintReason.Drain);
        }

        // 먹은 음식으로 앞으로 찰 HP(12-31). HUD가 연하게 미리 보여 준다.
        public float Mending => Fainted ? 0 : Mathf.Min(mending, Max - Current);

        // 음식을 먹었다. HP는 바로 차지 않고 초당 MendRate씩 찬다. 자연 회복과 달리 굶주림·출혈 중에도 찬다.
        // 이미 가득한 만큼은 쌓아 두지 않는다. 쓰러진 동안은 먹을 수 없으니 무시한다.
        public void Mend(float amount)
        {
            if (Fainted || amount <= 0) return;
            mending = Mathf.Min(Mathf.Min(tuning.MendMax, Max - Current), mending + amount);
        }

        // 남은 기절 시간을 정한다. 동료의 구조를 기다리는 동안은 구조 제한 시간을 넣는다(H-03).
        public void SetFaintLeft(float seconds)
        {
            if (Fainted) faintTime = seconds;
        }

        // 깨어난다. ratio: 깨어날 때 HP 비율(0~1).
        public void Revive(float ratio)
        {
            Current = Mathf.Clamp(Max * ratio, 1, Max);
            sinceHit = tuning.RegenDelay;
            invulnerable = tuning.InvulnerableSeconds;
            faintTime = 0;
            flash = 0;
            mending = 0;
        }

        // 저장본·방장이 보낸 값으로 맞춘다(섬 세이브). 0이면 기절한 채로 기절 시간을 처음부터 센다.
        public void Restore(float value)
        {
            Current = Mathf.Clamp(value, 0, Max);
            sinceHit = tuning.RegenDelay;
            invulnerable = 0;
            flash = 0;
            mending = 0;
            faintTime = Fainted ? tuning.FaintSeconds : 0;
            FaintedBy = FaintReason.None;
        }

        public void Tick(float dt)
        {
            invulnerable -= dt;
            flash = Mathf.Max(0, flash - dt);
            if (Fainted)
            {
                faintTime -= dt;
                return;
            }
            sinceHit += dt;
            if (mending > 0 && sinceHit >= tuning.MendHitPause)
            {
                float step = Mathf.Min(mending, tuning.MendRate * dt);
                mending -= step;
                Current = Mathf.Min(Max, Current + step);
                if (Current >= Max) mending = 0;
            }
            if (NoRegen || sinceHit < tuning.RegenDelay) return;
            Current = Mathf.Min(Max, Current + tuning.Regen * RegenScale * dt);
        }
    }
}
