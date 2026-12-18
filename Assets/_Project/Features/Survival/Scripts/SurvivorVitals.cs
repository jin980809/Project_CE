using ProjectCE.Core;
using UnityEngine;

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

        /// <summary>소금물로 상처를 씻었다. 출혈 남은 시간이 절반(출혈마다 한 번). 줄었으면 true.</summary>
        public bool WashWound() => Effects.TryHalve(SurvivorStatusEffects.Effect.Bleeding);

        /// <summary>소금물로 씻을 수 있는지(출혈 중이고 아직 안 씻음).</summary>
        public bool CanWashWound => Effects.Bleeding && !Effects.Halved(SurvivorStatusEffects.Effect.Bleeding);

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

        /// <summary>배고픔 디버프: 포만감이 경계 아래면 스태미나 회복이 느려진다(통합기획서 6-1).</summary>
        public bool Hungry => Hunger.Current < Tuning.HungerDebuffBelow;

        /// <summary>스태미나 회복 배율(쉬면 빨라지고, 배고프면 느려진다).</summary>
        public float StaminaRegenScale(RestPose pose) => Tuning.RestStaminaRegen(pose) * (Hungry ? Tuning.HungryStaminaRegen : 1);

        /// <summary>수분 부족 시야 흐림 세기(0~1). 경계에서 0, 수분 0이면 ThirstBlurMax(통합기획서 6-1, V-04).</summary>
        public float ThirstBlur
        {
            get
            {
                float below = Tuning.ThirstDebuffBelow;
                if (below <= 0 || Thirst.Current >= below) return 0;
                return Tuning.ThirstBlurMax * (1 - Thirst.Current / below);
            }
        }

        /// <summary>
        /// 이동속도 배율(통합기획서 6-5). 감소 요인은 곱하고(복리), MinSpeed 아래로는 내려가지 않는다.
        /// 지금 요인: 저체온·고체온, 골절, 연료통, 업은 동료.
        /// </summary>
        public float MoveSpeedScale(bool carryingFuelCan = false, bool carryingAlly = false)
        {
            float scale = (Warmth.Abnormal ? Tuning.TemperatureSpeed : 1) * (Effects.Fracture ? Tuning.FractureSpeed : 1)
                * (carryingFuelCan ? Tuning.FuelCanSpeed : 1) * (carryingAlly ? Tuning.CarryAllySpeed : 1);
            return Mathf.Max(Tuning.MinSpeed, scale);
        }

        /// <summary>작업 속도 배율(손질·치료처럼 시간이 걸리는 일). 저체온·고체온이면 느려진다.</summary>
        public float WorkSpeedScale => Warmth.Abnormal ? Mathf.Max(Tuning.MinSpeed, Tuning.TemperatureSpeed) : 1;

        /// <summary>
        /// 포만감·수분·상태이상·체온을 한 프레임 진행하고 그 결과로 체력을 깎습니다. 기절해 있으면 아무것도 하지 않습니다.
        /// restPlace: 쉬고 있을 때 그 장소의 체온 목표(쉬지 않으면 None).
        /// weather: 날씨(비·폭풍우는 목표 체온을 낮춘다). 날씨 시스템이 생기기 전에는 맑음.
        /// 식중독으로 토했으면 true(구토 효과는 이미 적용됨, 알림은 부르는 쪽이).
        /// </summary>
        public bool TickNeeds(float dt, RestPose pose, bool running, bool walking, bool night, bool nearFire, bool torchHeld, SurvivorTemperature.Rest restPlace,
            SurvivorTemperature.Weather weather = SurvivorTemperature.Weather.Clear, TravelWear clothing = default, bool inWater = false)
        {
            // 기믹 카메라 연출을 보는 동안은 허기·출혈·체온이 흐르지 않는다(12-16).
            if (GimmickCutscene.Protecting) return false;
            if (Health.Fainted) return false;
            float activity = Activity(pose, running, walking);
            Hunger.Tick(dt, activity, Effects.HungerCap);
            Thirst.Tick(dt, activity * (night ? 1 : Tuning.DayThirstScale));
            bool vomited = Effects.Tick(dt, Tuning.RestIllness(pose));
            if (vomited) Vomit();
            Warmth.Tick(dt, night, nearFire, torchHeld, restPlace, Effects.Fever, weather, clothing, inWater);
            Health.Drain((Hunger.HealthDrain + Thirst.HealthDrain + Warmth.HealthDrain + Effects.HealthDrain) * dt);
            Health.NoRegen = Hunger.Starving || Thirst.Parched || Effects.BlocksRegen;
            Health.RegenScale = Tuning.RestHealthRegen(pose);
            return vomited;
        }

        /// <summary>지금 수치 한 장(방장 보고·섬 세이브).</summary>
        public PlayerVitals Capture() => new PlayerVitals
        {
            Health = Health.Current,
            Stamina = Stamina.Current,
            Hunger = Hunger.Current,
            Thirst = Thirst.Current,
            Temperature = Warmth.Current,
            Bleeding = Effects.Left(SurvivorStatusEffects.Effect.Bleeding),
            Venom = Effects.Left(SurvivorStatusEffects.Effect.Venom),
            FoodPoisoning = Effects.Left(SurvivorStatusEffects.Effect.FoodPoisoning),
            Stiff = Effects.Left(SurvivorStatusEffects.Effect.Stiff),
        };

        /// <summary>저장본·방장이 보낸 수치로 맞춘다. 숫자가 아닌 값이 있으면 아무것도 바꾸지 않고 false.</summary>
        public bool Restore(PlayerVitals vitals)
        {
            if (!vitals.IsFinite) return false;
            Effects.Reset();
            Effects.Restore(SurvivorStatusEffects.Effect.Bleeding, vitals.Bleeding);
            Effects.Restore(SurvivorStatusEffects.Effect.Venom, vitals.Venom);
            Effects.Restore(SurvivorStatusEffects.Effect.FoodPoisoning, vitals.FoodPoisoning);
            Effects.Restore(SurvivorStatusEffects.Effect.Stiff, vitals.Stiff);
            Hunger.Reset(Mathf.Min(vitals.Hunger, SurvivorHunger.Max - Effects.HungerCap));
            Thirst.Reset(vitals.Thirst);
            Warmth.Restore(vitals.Temperature);
            Stamina.Restore(vitals.Stamina);
            Health.Restore(vitals.Health);
            return true;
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

        /// <summary>솔로 기절 뒤 거점(짓기 전에는 처음 자리)에서 깨어날 때(H-05). HP는 SoloWakeHealth 비율, 스태미나는 가득, 포만감·수분은 조금 비어 있고, 체온·상태이상은 처음으로.</summary>
        public void WakeUp()
        {
            Hunger.Reset(Tuning.RespawnHunger);
            Thirst.Reset(Tuning.RespawnThirst);
            Warmth.Reset();
            Effects.Reset();
            Health.Revive(Tuning.SoloWakeHealth);
            Stamina.Refill();
        }

        /// <summary>
        /// 동료가 깨웠을 때(H-03). HP는 거점이면 AllyReviveHealth, 쓰러진 자리면 AllyFieldReviveHealth 비율(12-17), 체온·상태이상은 처음으로.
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
