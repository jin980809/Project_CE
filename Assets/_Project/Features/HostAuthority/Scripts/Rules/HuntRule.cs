namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// B7 동물 공격 판정. 참가자가 "이 동물을 맞혔어"라고 하면 방장이 말이 되는지 본다.
    /// 메시지에는 무기가 없어서 맞힌 힘(blow)의 크기로 구분한다: 창 찌르기는 약 6m/s, 던진 창은 ThrownBlow(20m/s),
    /// 화살은 날아가던 속도(약 33~55m/s).
    /// - 근접(창 찌르기·도끼·곡괭이·삽, 12-10·12-11): 그 사람 바로 앞이어야 한다(거리 MeleeReach). 힘으로 정한 그 무기가 가방에 있어야 한다.
    /// - 던진 창: 창이 닿는 거리 안(ThrownSpearReach). 가방에 창이 있어야 한다(박힐 때까지 가방에 남음).
    /// - 화살: 활이 닿는 거리 안(ArrowReach). 가방에 활이 있어야 한다.
    /// - 맞은 자리(point)는 그 동물 몸 근처여야 한다(머리 맞히기 조작 대비).
    /// - 같은 동물을 너무 빨리 또 맞힐 수 없다(MinHitGap).
    /// 값은 넉넉하다: 정상 플레이에서 거절되면 안 된다. 거절이 보이면 늘린다.
    /// </summary>
    public static class HuntRule
    {
        /// <summary>이보다 약한 힘은 근접 공격으로 본다(창 6.3·도끼 9·곡괭이 11·삽 13m/s, 가장 약한 화살 33m/s).</summary>
        public const float MeleeBlowMax = 15f;

        /// <summary>근접 무기 경계(12-10, 12-11 삽 추가): 이 힘 이하는 창 찌르기, AxeBlowMax 이하는 도끼, PickaxeBlowMax 이하는 곡괭이,
        /// 그 위 MeleeBlowMax까지는 삽.</summary>
        public const float KnifeBlowMax = 5f;
        public const float SpearBlowMax = 7.5f, AxeBlowMax = 10f, PickaxeBlowMax = 12f;

        /// <summary>창으로 맞힐 수 있는 거리(m). 찌르기 부채꼴 + 큰 짐승 몸 + 접속 지연 여유.</summary>
        public const float MeleeReach = 6f;

        /// <summary>화살로 맞힐 수 있는 거리(m). 조준 거리 130m + 여유.</summary>
        public const float ArrowReach = 160f;

        /// <summary>화살 최고 속도 55m/s + 여유. 이보다 세면 조작.</summary>
        public const float ArrowBlowMax = 70f;

        /// <summary>
        /// 맞은 자리와 동물 몸 사이 최대 거리(m). 가장 큰 짐승 크기 + 움직이는 중 여유. 참가자 화면의 동물은 방장보다 조금 늦게 따라가서,
        /// 늑대 굴 우두머리의 돌진(16m/s)·덮치기 중에는 4m를 넘어 참가자 화살이 거절됐다(12-17 플레이테스트). 그만큼 넓힌다.
        /// </summary>
        public const float PointGap = 8f;

        /// <summary>같은 사람이 같은 동물을 다시 맞히기까지 최소 시간(초). 창 휘두르기·활 당기기보다 짧게.</summary>
        public const float MinHitGap = .3f;

        /// <param name="shooterDistance">그 사람 위치와 동물 사이 거리(m). 모르면 0.</param>
        /// <param name="blowSpeed">맞힌 힘의 크기(m/s).</param>
        /// <param name="pointGap">맞은 자리와 동물 몸 사이 거리(m).</param>
        /// <param name="sinceLastHit">그 사람이 이 동물을 마지막으로 맞힌 뒤 지난 시간(초). 처음이면 무한대.</param>
        /// <param name="hasSpear">가방에 창이 있는지. 가방을 모르면 true를 넘긴다.</param>
        /// <param name="hasBow">가방에 활이 있는지. 가방을 모르면 true를 넘긴다.</param>
        /// <param name="hasAxe">가방에 돌도끼가 있는지. 가방을 모르면 true를 넘긴다.</param>
        /// <param name="hasPickaxe">가방에 돌곡괭이가 있는지. 가방을 모르면 true를 넘긴다.</param>
        /// <param name="hasShovel">가방에 삽이 있는지. 가방을 모르면 true를 넘긴다.</param>
        public static Verdict Check(float shooterDistance, float blowSpeed, float pointGap, float sinceLastHit, bool hasSpear, bool hasBow,
            bool hasAxe = true, bool hasPickaxe = true, bool hasShovel = true, bool hasKnife = false)
        {
            if (!Finite(shooterDistance) || !Finite(blowSpeed) || !Finite(pointGap) || float.IsNaN(sinceLastHit)) return Verdict.Deny(RejectReasons.BadValue);
            if (blowSpeed > ArrowBlowMax) return Verdict.Deny(RejectReasons.BadValue);
            if (pointGap > PointGap) return Verdict.Deny(RejectReasons.BadValue);
            if (sinceLastHit < MinHitGap) return Verdict.Deny(RejectReasons.TooFast);
            if (blowSpeed <= MeleeBlowMax)
            {
                if (hasKnife && blowSpeed > 0 && blowSpeed <= KnifeBlowMax)
                    return shooterDistance > MeleeReach ? Verdict.Deny(RejectReasons.TooFar) : Verdict.Allow;
                bool hasWeapon = blowSpeed <= SpearBlowMax ? hasSpear : blowSpeed <= AxeBlowMax ? hasAxe
                    : blowSpeed <= PickaxeBlowMax ? hasPickaxe : hasShovel;
                if (!hasWeapon) return Verdict.Deny(RejectReasons.NoWeapon);
                return shooterDistance > MeleeReach ? Verdict.Deny(RejectReasons.TooFar) : Verdict.Allow;
            }
            // 던진 창의 힘(ThrownBlow)과 멀리 날아가 느려진 화살은 겹칠 수 있어서, 둘 중 하나로라도 말이 되면 받는다.
            bool thrownBlow = blowSpeed <= ThrownBlowMax;
            bool asSpear = thrownBlow && hasSpear && shooterDistance <= ThrownSpearReach;
            bool asArrow = hasBow && shooterDistance <= ArrowReach;
            if (asSpear || asArrow) return Verdict.Allow;
            return !hasBow && !(thrownBlow && hasSpear) ? Verdict.Deny(RejectReasons.NoWeapon) : Verdict.Deny(RejectReasons.TooFar);
        }

        // ---- 던진 창 (12-10)
        // 창은 우클릭으로 겨눠 던진다(IslandField.UpdateSpearThrow). 박힐 때까지 가방에 남아 있어서 맞힐 때 창이 가방에 있어야 한다.

        /// <summary>던진 창이 짐승을 맞힐 때 보내는 힘(m/s). 찌르기(15 이하)와 화살(33 이상) 사이.</summary>
        public const float ThrownBlow = 20f;

        /// <summary>던진 창으로 보는 힘의 위 한계(m/s). 느려진 화살과 겹치는 구간은 활이 있어도 받는다.</summary>
        public const float ThrownBlowMax = 32f;

        /// <summary>던진 창이 닿는 거리(m). 24m/s로 던져 가장 멀리 가는 약 55m + 여유.</summary>
        public const float ThrownSpearReach = 70f;

        /// <summary>던진 창이 나가는 최고 속도(m/s). 24m/s에 위로 겨눌 때 더해지는 몫 + 여유.</summary>
        public const float ThrownSpeedMax = 35f;

        /// <summary>
        /// 창 던지기 판정. 다른 사람 화면에 날아가는 창은 보이기만 하지만, 아무 데서나 아무 세기로 던진 것처럼 보이면 안 된다.
        /// </summary>
        /// <param name="tipDistance">창끝 시작점과 그 사람 위치 사이 거리(m). 모르면 0.</param>
        /// <param name="speed">창 속도(m/s).</param>
        /// <param name="hasSpear">가방에 창이 있는지. 가방을 모르면 true를 넘긴다.</param>
        public static Verdict CheckSpearThrow(float tipDistance, float speed, bool hasSpear)
        {
            if (!Finite(tipDistance) || !Finite(speed) || speed > ThrownSpeedMax) return Verdict.Deny(RejectReasons.BadValue);
            if (!hasSpear) return Verdict.Deny(RejectReasons.NoWeapon);
            if (tipDistance > ShotTipReach) return Verdict.Deny(RejectReasons.TooFar);
            return Verdict.Allow;
        }

        /// <summary>화살 시작점(활 끝)과 쏜 사람 위치 사이 최대 거리(m). 팔 길이 + 접속 지연 여유.</summary>
        public const float ShotTipReach = 4f;

        /// <summary>
        /// 활 쏘기 판정. 다른 사람 화면에 날아가는 화살은 보이기만 하지만, 아무 데서나 아무 세기로 쏜 것처럼 보이면 안 된다.
        /// </summary>
        /// <param name="tipDistance">화살 시작점과 그 사람 위치 사이 거리(m). 모르면 0.</param>
        /// <param name="speed">화살 속도(m/s).</param>
        /// <param name="hasBow">가방에 활이 있는지. 가방을 모르면 true를 넘긴다.</param>
        public static Verdict CheckShot(float tipDistance, float speed, bool hasBow)
        {
            if (!Finite(tipDistance) || !Finite(speed) || speed > ArrowBlowMax) return Verdict.Deny(RejectReasons.BadValue);
            if (!hasBow) return Verdict.Deny(RejectReasons.NoWeapon);
            if (tipDistance > ShotTipReach) return Verdict.Deny(RejectReasons.TooFar);
            return Verdict.Allow;
        }

        /// <summary>잡은 자리와 방장 물속 그 물고기 사이 최대 거리(m). 잡는 반경 2m + 헤엄치는 중 여유.</summary>
        public const float FishGap = 4f;

        /// <summary>낚싯대로 다시 잡기까지 최소 시간(초). 입질은 빨라도 4초 뒤에 온다.</summary>
        public const float RodMinGap = 3f;

        /// <summary>
        /// 물고기 잡기 판정. 창은 방장 물속의 물고기를 맞혀야 하고, 낚싯대는 물고기 무리와 상관없이 입질로도 잡힌다.
        /// </summary>
        /// <param name="rod">낚싯대로 잡았는지(아니면 창).</param>
        /// <param name="fishKnown">방장 물속에 그 물고기가 있는지.</param>
        /// <param name="pointDistance">잡은 자리(찌·겨눈 곳)와 그 사람 위치 사이 거리(m). 모르면 0.</param>
        /// <param name="fishGap">잡은 자리와 그 물고기 사이 거리(m). 물고기를 모르면 0.</param>
        /// <param name="hasTool">가방에 낚싯대(또는 창)가 있는지. 가방을 모르면 true.</param>
        /// <param name="sinceRodCatch">그 사람이 낚싯대로 마지막으로 잡은 뒤 지난 시간(초). 처음이면 무한대.</param>
        public static Verdict CheckFish(bool rod, bool fishKnown, float pointDistance, float fishGap, bool hasTool, float sinceRodCatch)
        {
            if (!Finite(pointDistance) || !Finite(fishGap) || float.IsNaN(sinceRodCatch)) return Verdict.Deny(RejectReasons.BadValue);
            if (!hasTool) return Verdict.Deny(RejectReasons.NoWeapon);
            if (!rod && !fishKnown) return Verdict.Deny(RejectReasons.NotFound);
            // 창은 던져서 잡으므로(12-10) 창이 닿는 거리까지 본다. 물고기가 정말 그 자리에 있었는지는 fishGap이 본다.
            if (pointDistance > (rod ? ReachRule.Fish : ThrownSpearReach)) return Verdict.Deny(RejectReasons.TooFar);
            if (fishKnown && fishGap > FishGap) return Verdict.Deny(RejectReasons.TooFar);
            if (rod && sinceRodCatch < RodMinGap) return Verdict.Deny(RejectReasons.TooFast);
            return Verdict.Allow;
        }

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
