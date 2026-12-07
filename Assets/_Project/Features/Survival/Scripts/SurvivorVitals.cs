namespace ProjectCE.Features.Survival
{
    /// <summary>
    /// 플레이어 한 명의 생존 상태(체력·스태미나·포만감·수분·체온·상태이상)를 한데 묶고, 서로 얽히는 규칙을 맡습니다.
    /// 예: 굶주리면 자연 회복이 멈추고, 식중독이면 최대 포만감이 줄고 목표 체온이 오른다.
    /// 수치는 모두 SurvivalTuning에서 읽습니다. 화면 알림·애니메이션·입력은 부르는 쪽(지금은 IslandField)이 맡습니다.
    /// 나중에 네트워크 동기화를 붙일 때 이 상태를 호스트가 계산하고 값만 내려보내는 단위가 됩니다.
    /// </summary>
    public sealed class SurvivorVitals
    {
        public SurvivorVitals(SurvivalTuning tuning)
        {
            Tuning = tuning;
            Health = new SurvivorHealth(tuning);
            Stamina = new SurvivorStamina(tuning);
            Hunger = new SurvivorHunger(tuning);
            Thirst = new SurvivorThirst(tuning);
            Warmth = new SurvivorTemperature(tuning);
            Effects = new SurvivorStatusEffects(tuning);
        }

        public SurvivalTuning Tuning { get; }
        public SurvivorHealth Health { get; }
        public SurvivorStamina Stamina { get; }
        public SurvivorHunger Hunger { get; }
        public SurvivorThirst Thirst { get; }
        public SurvivorTemperature Warmth { get; }
        public SurvivorStatusEffects Effects { get; }

        /// <summary>상태이상 출혈 중인지.</summary>
        public bool Bleeding => Effects.Bleeding;

        /// <summary>
        /// 맞았다. 맞은 뒤 위급인데 지혈하지 않았으면 출혈이 걸린다(이미 걸렸으면 시간이 처음으로).
        /// 실제로 피해를 받았으면 true(무적 시간이면 false).
        /// </summary>
        public bool TakeDamage(float amount, UnityEngine.Vector3 source)
        {
            if (!Health.TakeDamage(amount, source)) return false;
            if (Health.Level == SurvivorHealth.Injury.Critical && !Health.Treated) Effects.Apply(SurvivorStatusEffects.Effect.Bleeding);
            return true;
        }

        /// <summary>상처를 감싸거나 지졌다. 출혈이 바로 멈추고 회복이 시작된다.</summary>
        public void TreatWound()
        {
            Health.Treat();
            Effects.Clear(SurvivorStatusEffects.Effect.Bleeding);
        }

        /// <summary>배고픔 알림 단계: 0 보통, 1 배고픔, 2 굶주림.</summary>
        public int HungerStage => Hunger.Starving ? 2 : Hunger.Low ? 1 : 0;

        /// <summary>굶주림·탈수·체온·상태이상처럼 몸이 축나서 체력이 줄고 있는지(HUD 표시용).</summary>
        public bool HealthFalling => Health.Alive && Hunger.HealthDrain + Thirst.HealthDrain + Warmth.HealthDrain + Effects.HealthDrain > 0;

        /// <summary>더 먹을 수 없을 만큼 배가 부른지(식중독으로 줄어든 최대치 기준).</summary>
        public bool Full => Hunger.Current >= SurvivorHunger.Max - Effects.HungerCap - 1;

        /// <summary>목이 마르지 않은지.</summary>
        public bool Quenched => Thirst.Current >= SurvivorThirst.Max - 1;

        /// <summary>포만감·수분 소모 배율. 쉬는 자세가 있으면 그것이, 아니면 달리기·걷기·서 있기 순으로 정한다.</summary>
        public float Activity(RestPose pose, bool running, bool walking)
        {
            if (pose == RestPose.Sit) return Tuning.SitActivity;
            if (pose == RestPose.Lie) return Tuning.LieActivity;
            return running ? Tuning.RunActivity : walking ? Tuning.WalkActivity : Tuning.IdleActivity;
        }

        /// <summary>스태미나 회복 배율(쉬면 빨라진다).</summary>
        public float StaminaRegenScale(RestPose pose) => Tuning.RestStaminaRegen(pose);

        /// <summary>
        /// 포만감·수분·상태이상·체온을 한 프레임 진행하고 그 결과로 체력을 깎습니다. 쓰러져 있으면 아무것도 하지 않습니다.
        /// restPlace: 쉬고 있을 때 그 장소의 체온 목표(쉬지 않으면 None).
        /// 식중독으로 토했으면 true(구토 효과는 이미 적용됨, 알림은 부르는 쪽이).
        /// </summary>
        public bool TickNeeds(float dt, RestPose pose, bool running, bool walking, bool night, bool nearFire, bool torchHeld, SurvivorTemperature.Rest restPlace)
        {
            if (Health.Dead) return false;
            float activity = Activity(pose, running, walking);
            Hunger.Tick(dt, activity, Effects.HungerCap);
            Thirst.Tick(dt, activity * (night ? 1 : Tuning.DayThirstScale));
            bool vomited = Effects.Tick(dt, Tuning.RestIllness(pose));
            if (vomited) Vomit();
            Warmth.Tick(dt, night, nearFire, torchHeld, restPlace, Effects.Fever);
            Health.Drain((Hunger.HealthDrain + Thirst.HealthDrain + Warmth.HealthDrain + Effects.HealthDrain) * dt);
            Health.NoRegen = Hunger.Starving || Thirst.Parched;
            Health.RegenScale = Effects.RegenScale * Tuning.RestHealthRegen(pose);
            return vomited;
        }

        /// <summary>구토: 수분과 포만감이 준다.</summary>
        public void Vomit()
        {
            Thirst.Drink(-Tuning.VomitThirst);
            Hunger.Add(-Tuning.VomitHunger, Effects.HungerCap);
        }

        /// <summary>먹고 마신 만큼 포만감·수분을 더합니다(음수면 준다).</summary>
        public void Consume(float full, float wet)
        {
            Hunger.Add(full, Effects.HungerCap);
            Thirst.Drink(wet);
        }

        /// <summary>쓰러진 뒤 다시 깨어날 때. 체력·스태미나는 가득, 포만감·수분은 조금 비어 있다.</summary>
        public void Respawn()
        {
            Hunger.Reset(Tuning.RespawnHunger);
            Thirst.Reset(Tuning.RespawnThirst);
            Warmth.Reset();
            Effects.Reset();
            Health.Revive();
            Stamina.Refill();
        }
    }
}
