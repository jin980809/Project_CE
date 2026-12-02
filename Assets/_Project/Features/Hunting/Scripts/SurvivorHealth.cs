using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 생존자 체력의 최소 구현. 팀 체력·사망 규칙이 정해지기 전까지 쓰는 임시 버전이라
    // 0이 되면 죽지 않고 잠시 쓰러졌다가 그 자리에서 일어난다.
    public sealed class SurvivorHealth : IDamageable
    {
        public const float Max = 100;
        // 맞은 직후 연속으로 맞지 않게 하는 무적 시간. 돌진 한 번이 두 번 들어가는 것도 막는다.
        const float InvulnerableSeconds = 1;
        // 이만큼 안 맞으면 초당 RegenRate씩 회복한다.
        const float RegenDelay = 10, RegenRate = 2;
        // 쓰러져 있는 시간과 일어났을 때의 체력.
        const float DownSeconds = 3, GetUpHealth = 50;
        // 맞았을 때 체력 표시가 붉게 번쩍이는 시간.
        const float FlashSeconds = .5f;

        float invulnerable, sinceHit = RegenDelay, downTime, flash;

        public float Current { get; private set; } = Max;
        public bool Down { get; private set; }
        public bool Alive => !Down;
        // 남은 쓰러짐 시간(초). 화면 안내용.
        public float DownLeft => downTime;
        // 0..1, 맞은 직후 1에서 줄어든다.
        public float Flash => flash / FlashSeconds;

        public bool TakeDamage(float amount, Vector3 source)
        {
            if (Down || invulnerable > 0 || amount <= 0) return false;
            Current = Mathf.Max(0, Current - amount);
            invulnerable = InvulnerableSeconds;
            sinceHit = 0;
            flash = FlashSeconds;
            if (Current <= 0)
            {
                Down = true;
                downTime = DownSeconds;
            }
            return true;
        }

        public void Tick(float dt)
        {
            invulnerable -= dt;
            flash = Mathf.Max(0, flash - dt);
            if (Down)
            {
                downTime -= dt;
                if (downTime > 0) return;
                Down = false;
                Current = GetUpHealth;
                sinceHit = 0;
                invulnerable = InvulnerableSeconds;
                return;
            }
            sinceHit += dt;
            if (sinceHit >= RegenDelay) Current = Mathf.Min(Max, Current + RegenRate * dt);
        }
    }
}
