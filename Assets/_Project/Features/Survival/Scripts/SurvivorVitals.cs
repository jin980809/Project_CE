using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Survival
{
    /// <summary>
    /// 플레이어 한 명의 생존 상태(체력·스태미나·포만감·수분·체온·상태이상)를 한데 묶고, 서로 얽히는 규칙을 맡습니다.
    /// 예: 허기면 스태미나 최대치를 막고 회복이 느려지며, 중독이면 HP 끝을 덮는다(12-21 상태이상 8종).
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
        /// 맞았다. 기절하지 않았으면 확률(HitBleedChance)로 출혈이 걸린다(이미 걸렸으면 시간이 처음으로).
        /// 실제로 피해를 받았으면 true(무적 시간이면 false).
        /// </summary>
        public bool TakeDamage(float amount, Vector3 source, bool canBleed = true)
        {
            // 기믹 카메라 연출을 보는 동안은 다치지 않는다(멀티는 시간을 멈추지 않으므로, 12-16).
            if (GimmickCutscene.Protecting) return false;
            if (!Health.TakeDamage(amount, source)) return false;
            if (canBleed && Health.Alive) Effects.TryApply(SurvivorStatusEffects.Effect.Bleeding, Tuning.HitBleedChance);
            return true;
        }

        /// <summary>붕대를 감았다. 출혈이 바로 멈춘다.</summary>
        public void Bandage() => Effects.Clear(SurvivorStatusEffects.Effect.Bleeding);

        /// <summary>부목을 댔다. 골절이 바로 낫는다(12-23 사용자).</summary>
        public void Splint() => Effects.Clear(SurvivorStatusEffects.Effect.Fracture);

        /// <summary>소금물로 상처를 씻었다. 출혈 남은 시간이 절반(출혈마다 한 번). 줄었으면 true.</summary>
        public bool WashWound() => Effects.TryHalve(SurvivorStatusEffects.Effect.Bleeding);

        /// <summary>소금물로 씻을 수 있는지(출혈 중이고 아직 안 씻음).</summary>
        public bool CanWashWound => Effects.Bleeding && !Effects.Halved(SurvivorStatusEffects.Effect.Bleeding);

        /// <summary>배고픔 알림 단계: 0 보통, 1 배고픔, 2 굶주림.</summary>
        public int HungerNoticeStage => Hunger.Starving ? 2 : Hunger.Low ? 1 : 0;

        /// <summary>굶주림·탈수·체온·출혈처럼 몸이 축나서 체력이 줄고 있는지(HUD 표시용).</summary>
        public bool HealthFalling => Health.Alive && Hunger.HealthDrain + Thirst.HealthDrain + Warmth.HealthDrain + Effects.HealthDrain > 0;

        /// <summary>더 먹을 수 없을 만큼 배가 부른지.</summary>
        public bool Full => Hunger.Current >= SurvivorHunger.Max - 1;

        /// <summary>목이 마르지 않은지.</summary>
        public bool Quenched => Thirst.Current >= SurvivorThirst.Max - 1;

        /// <summary>포만감·수분 소모 배율. 쉬는 자세가 있으면 그것이, 아니면 달리기·걷기·서 있기 순으로 정한다.</summary>
        public float Activity(RestPose pose, bool running, bool walking)
        {
            if (pose == RestPose.Sit) return Tuning.SitActivity;
            if (pose == RestPose.Lie) return Tuning.LieActivity;
            return running ? Tuning.RunActivity : walking ? Tuning.WalkActivity : Tuning.IdleActivity;
        }

        // ── 12-21 상태이상 8종 중 수치로 정해지는 것(허기·탈수·저체온·고체온·피로) ──

        // 12-31: 100 아래부터 허기·탈수. 막는 스태미나는 수치에 따라 끝까지 늘고(NeedBlock), 회복 감소·소모 증가·HP 자연 회복 멈춤은 3단계(20 아래)만.
        // 값이 오르내리면 단계도 그대로 따라간다(먹거나 마시면 바로 내려가고 100 이상이면 풀림).

        /// <summary>허기 단계: 0(없음), 1(포만감 100 아래), 2(50 아래), 3(20 아래).</summary>
        public int HungerStage => NeedStage(Hunger.Current);

        /// <summary>탈수 단계: 0(없음), 1(수분 100 아래), 2(50 아래), 3(20 아래).</summary>
        public int ThirstStage => NeedStage(Thirst.Current);

        /// <summary>포만감 상태(12-31): 포만감·수분이 모두 100 이상이면 체력·스태미나 자연 회복이 빨라진다.</summary>
        public bool Sated => Health.Alive && !Hungry && !Thirsty;

        /// <summary>허기 1단계 이상(아이콘·막힌 구간이 보임).</summary>
        public bool Hungry => HungerStage > 0;

        /// <summary>탈수 1단계 이상(아이콘·막힌 구간이 보임).</summary>
        public bool Thirsty => ThirstStage > 0;

        /// <summary>허기 3단계: 스태미나 회복이 느려지고 HP 자연 회복이 멈춘다.</summary>
        public bool Starving => HungerStage >= 3;

        /// <summary>탈수 3단계: 스태미나 회복이 느려지고 소모가 늘고 HP 자연 회복이 멈춘다.</summary>
        public bool Dehydrated => ThirstStage >= 3;

        int NeedStage(float value) => value < Tuning.NeedDebuffBelow ? 3 : value < Tuning.NeedStrongBelow ? 2 : value < Tuning.NeedBelow ? 1 : 0;

        public bool Cold => Warmth.Condition == SurvivorTemperature.State.Hypothermia;
        public bool Hot => Warmth.Condition == SurvivorTemperature.State.Hyperthermia;

        /// <summary>피로가 막은 최대 스태미나(0 ~ FatigueMax). FatigueStartSeconds 동안 안 자면 쌓인다.</summary>
        public float Fatigue { get; private set; }

        /// <summary>피로가 가득 차 더 버틸 수 없다. 부르는 쪽(IslandField.Doze)이 그 자리에서 재운다.</summary>
        public bool WornOut => Fatigue >= Tuning.FatigueMax;

        /// <summary>쓰러져 잠들었다 깼다. 피로가 일부 남아 침대에서 자지 않으면 곧 다시 잠든다.</summary>
        public void WakeFromDoze() => Fatigue = Mathf.Min(Fatigue, Tuning.FatigueMax * Tuning.DozeFatigueLeft);

        // 켜진 횃불을 손에 들고 있는지(TickNeeds가 적음).
        bool torchHeld;

        // 마지막으로 잔 뒤 깨어 있던 시간(초)과 지금 침대에 누워 있던 시간(초).
        float awake;

        /// <summary>피로·허기·탈수가 막은 스태미나. 오른쪽 끝부터 피로, 허기, 탈수 순으로 채우고 합은 최대치까지(12-31: 하나만으로도 전부 막을 수 있다).</summary>
        public void StaminaBlocks(out float fatigue, out float hunger, out float thirst)
        {
            float room = SurvivorStamina.Max;
            fatigue = Mathf.Min(Fatigue, room);
            hunger = Mathf.Min(Tuning.NeedBlock(Hunger.Current), room - fatigue);
            thirst = Mathf.Min(Tuning.NeedBlock(Thirst.Current), room - fatigue - hunger);
        }

        /// <summary>HUD 아이콘으로 띄우는 상태(상태이상 8종과 포만감 상태).</summary>
        public SurvivalCondition Conditions
        {
            get
            {
                if (Health.Fainted) return SurvivalCondition.None;
                var c = SurvivalCondition.None;
                if (Effects.Bleeding) c |= SurvivalCondition.Bleed;
                if (Effects.Venom) c |= SurvivalCondition.Poison;
                if (Effects.Fracture) c |= SurvivalCondition.Fracture;
                if (Cold) c |= SurvivalCondition.Cold;
                if (Hot) c |= SurvivalCondition.Heat;
                if (Fatigue > 0) c |= SurvivalCondition.Fatigue;
                if (Hungry) c |= SurvivalCondition.Hunger;
                if (Thirsty) c |= SurvivalCondition.Thirst;
                if (Sated) c |= SurvivalCondition.Sated;
                return c;
            }
        }

        /// <summary>스태미나 회복 배율. 쉬거나 횃불을 들고 있으면 빨라지고, 허기·탈수·저체온이면 곱해서 느려진다(겹치면 0.6 × 0.4처럼).</summary>
        public float StaminaRegenScale(RestPose pose) => Tuning.RestStaminaRegen(pose)
            * (Starving ? Tuning.HungryStaminaRegen : 1) * (Dehydrated ? Tuning.ThirstyStaminaRegen : 1) * (Cold ? Tuning.ColdStaminaRegen : 1)
            * (torchHeld ? Tuning.TorchStaminaRegen : 1) * (Sated ? Tuning.SatedRegen : 1);

        /// <summary>스태미나 소모 배율. 고체온·탈수의 증가분은 더한다(둘 다면 1.8배).</summary>
        public float StaminaCostScale => 1 + (Hot ? Tuning.HeatStaminaCost : 0) + (Dehydrated ? Tuning.ThirstyStaminaCost : 0);

        /// <summary>
        /// 이동속도 배율(통합기획서 6-5). 감소 요인은 곱하고(복리), MinSpeed 아래로는 내려가지 않는다.
        /// 지금 요인: 골절, 연료통, 업은 동료. 체온 이상의 이동 감소는 12-21에 없어졌다.
        /// </summary>
        public float MoveSpeedScale(bool carryingFuelCan = false, bool carryingAlly = false)
        {
            float scale = (Effects.Fracture ? Tuning.FractureSpeed : 1)
                * (carryingFuelCan ? Tuning.FuelCanSpeed : 1) * (carryingAlly ? Tuning.CarryAllySpeed : 1);
            return Mathf.Max(Tuning.MinSpeed, scale);
        }

        /// <summary>
        /// 포만감·수분·상태이상·체온·피로를 한 프레임 진행하고 그 결과로 체력·스태미나에 반영합니다. 기절해 있으면 아무것도 하지 않습니다.
        /// torchHeld: 켜진 횃불을 손에 듦(저체온을 막고 스태미나 회복 2배). warmTorch: 가까운 다른 횃불의 온기를 받음.
        /// weather: 오늘 날씨. 비·폭풍우는 맞고 있으면(지붕이 없으면) 목표 체온을 낮추고 젖게 한다.
        /// cover: 지금 자리. 지붕이면 비를 막고, 쉼터면 따뜻하기까지 하다.
        /// inBed: 침대에 누워 있는 중. BedRecoverSeconds에 걸쳐 피로가 서서히 풀린다.
        /// </summary>
        public void TickNeeds(float dt, RestPose pose, bool running, bool walking, bool night, bool nearFire, bool torchHeld, bool warmTorch, CoverKind cover,
            WeatherKind weather = WeatherKind.Clear, TravelWear clothing = default, bool inWater = false, bool inBed = false)
        {
            // 기믹 카메라 연출을 보는 동안은 허기·출혈·체온이 흐르지 않는다(12-16).
            if (GimmickCutscene.Protecting) return;
            if (Health.Fainted) return;
            this.torchHeld = torchHeld;
            float activity = Activity(pose, running, walking);
            Hunger.Tick(dt, activity);
            Thirst.Tick(dt, activity * (night ? 1 : Tuning.DayThirstScale));
            Effects.Tick(dt, Tuning.RestIllness(pose));
            Effects.FitVenom(Health.Current);
            Warmth.Tick(dt, night, nearFire, torchHeld, warmTorch, cover, weather, clothing, inWater);
            TickFatigue(dt, inBed);
            Health.Drain((Hunger.HealthDrain + Thirst.HealthDrain + Warmth.HealthDrain + Effects.HealthDrain) * dt);
            Health.Cover(Effects.PoisonCover);
            Health.NoRegen = Starving || Dehydrated || Warmth.Abnormal || Effects.BlocksRegen;
            Health.RegenScale = Tuning.RestHealthRegen(pose) * (Sated ? Tuning.SatedRegen : 1);

            StaminaBlocks(out float fatigue, out float hunger, out float thirst);
            Stamina.Blocked = fatigue + hunger + thirst;
            Stamina.Locked = Effects.Fracture;
            Stamina.CostScale = StaminaCostScale;
        }

        // FatigueStartSeconds 동안 침대에서 안 자면 피로가 초당 FatigueRate씩 쌓인다. 침대에 누우면 BedRecoverSeconds에 걸쳐 풀린다.
        // 맨바닥에서는 풀리지 않는다(GDD 5-4).
        void TickFatigue(float dt, bool inBed)
        {
            if (inBed)
            {
                // 깨어 있던 시간도 같은 비율로 줄인다. 그러지 않으면 일어나자마자 피로가 다시 쌓인다.
                float part = dt / Tuning.BedRecoverSeconds;
                Fatigue = Mathf.Max(0, Fatigue - Tuning.FatigueMax * part);
                awake = Mathf.Max(0, Mathf.Min(awake, Tuning.FatigueStartSeconds) - Tuning.FatigueStartSeconds * part);
                return;
            }
            awake += dt;
            if (awake >= Tuning.FatigueStartSeconds) Fatigue = Mathf.Min(Tuning.FatigueMax, Fatigue + Tuning.FatigueRate * dt);
        }

        /// <summary>침대에서 자고 아침에 일어났다: 피로·출혈·중독이 없어진다. 골절과 체력은 그대로(12-23 사용자).</summary>
        public void WakeRested()
        {
            Fatigue = 0;
            awake = 0;
            Effects.Clear(SurvivorStatusEffects.Effect.Bleeding);
            Effects.Clear(SurvivorStatusEffects.Effect.Venom);
        }

#if UNITY_EDITOR
        /// <summary>테스트 창: 피로를 이 값(0~100)으로 맞춘다. 0이면 막 잔 상태.</summary>
        public void DebugFatigue(float value)
        {
            Fatigue = Mathf.Clamp(value, 0, Tuning.FatigueMax);
            awake = value > 0 ? Tuning.FatigueStartSeconds : 0;
        }
#endif

        /// <summary>지금 수치 한 장(방장 보고·섬 세이브). 식중독·경직 칸은 12-21에 없어져 0으로 남는다.</summary>
        public PlayerVitals Capture() => new PlayerVitals
        {
            Health = Health.Current,
            Stamina = Stamina.Current,
            Hunger = Hunger.Current,
            Thirst = Thirst.Current,
            Temperature = Warmth.Current,
            Bleeding = Effects.Left(SurvivorStatusEffects.Effect.Bleeding),
            Venom = Effects.Left(SurvivorStatusEffects.Effect.Venom),
            Fracture = Effects.Left(SurvivorStatusEffects.Effect.Fracture),
            Fatigue = Fatigue,
            Awake = awake,
        };

        /// <summary>저장본·방장이 보낸 수치로 맞춘다. 숫자가 아닌 값이 있으면 아무것도 바꾸지 않고 false.</summary>
        public bool Restore(PlayerVitals vitals)
        {
            if (!vitals.IsFinite) return false;
            Effects.Reset();
            Effects.Restore(SurvivorStatusEffects.Effect.Bleeding, vitals.Bleeding);
            Effects.Restore(SurvivorStatusEffects.Effect.Venom, vitals.Venom);
            Effects.Restore(SurvivorStatusEffects.Effect.Fracture, vitals.Fracture);
            Fatigue = Mathf.Clamp(vitals.Fatigue, 0, Tuning.FatigueMax);
            awake = Mathf.Max(0, vitals.Awake);
            Hunger.Reset(vitals.Hunger);
            Thirst.Reset(vitals.Thirst);
            Warmth.Restore(vitals.Temperature);
            Stamina.Restore(vitals.Stamina);
            Health.Restore(vitals.Health);
            return true;
        }

        /// <summary>먹고 마신 만큼 포만감·수분을 더합니다(음수면 준다).</summary>
        public void Consume(float full, float wet)
        {
            Hunger.Add(full);
            Thirst.Drink(wet);
        }

        /// <summary>솔로 기절 뒤 거점(짓기 전에는 처음 자리)에서 깨어날 때(H-05). HP는 SoloWakeHealth 비율, 스태미나는 가득, 포만감·수분은 조금 비어 있고, 체온·상태이상·피로는 처음으로.</summary>
        public void WakeUp()
        {
            Hunger.Reset(Tuning.RespawnHunger);
            Thirst.Reset(Tuning.RespawnThirst);
            Warmth.Reset();
            Effects.Reset();
            Fatigue = 0;
            awake = 0;
            Health.Revive(Tuning.SoloWakeHealth);
            Stamina.Refill();
        }

        /// <summary>
        /// 동료가 깨웠을 때(H-03). HP는 쉼터 안이면 AllyReviveHealth, 밖이면 AllyFieldReviveHealth 비율(12-17), 체온·상태이상은 처음으로.
        /// 포만감·수분은 깨어날 때 값보다 많으면 그대로 둔다(굶어 쓰러진 사람이 바로 다시 쓰러지지 않을 만큼만 채움).
        /// </summary>
        public void ReviveByAlly(bool atBase = true)
        {
            Hunger.Reset(Mathf.Max(Hunger.Current, Tuning.RespawnHunger));
            Thirst.Reset(Mathf.Max(Thirst.Current, Tuning.RespawnThirst));
            Warmth.Reset();
            Effects.Reset();
            Health.Revive(atBase ? Tuning.AllyReviveHealth : Tuning.AllyFieldReviveHealth);
            Stamina.Refill();
        }
    }
}
