using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Survival
{
    // 생존자 체온(통합기획서 6-1, 12-07 확정 R-15·R-16). 수치는 SurvivalTuning.
    // 목표 체온 방식: 체온은 목표 체온 쪽으로 움직이다가 닿으면 멈춘다. 데워질 때와 식을 때 속도가 다르다(분당 1.0 / 0.6°C).
    // - 목표 = 맑은 낮 기준 + 밤 보정(비 보정의 1.5배) + 비·물속·젖음 중 가장 추운 것 하나 + 모닥불·횃불 보정 + 쉼터 보정 + 병의 열. MinTarget~MaxTarget으로 자른다.
    //   폭풍우는 목표를 낮추고, 여행복은 추울 때 체온이 식는 속도를 늦춘다.
    // - 쉴 때: 정상 장소면 36.5(날씨 무관), 낮에 그늘이 없으면 더 덥고, 밤에 따뜻하지 않으면 그때 목표보다 더 춥다.
    // - 35.5°C 이하면 저체온, 38.0°C 이상이면 고체온.
    //   저체온이 30초 이어지면 초당 0.6 × (35.5 − 목표 체온)만큼 HP가 준다(목표가 낮을수록, 즉 날씨가 험할수록 빨리, 초당 1까지 12-22).
    //   고체온은 예전 규칙 그대로(일정 시간 뒤 고정량).
    //   (이동·작업 속도 감소는 SurvivorVitals가 Condition을 읽어 넣는다.)
    public sealed class SurvivorTemperature
    {
        public enum Rest { None, Normal, Sunny, Cold }

        public enum State { Normal, Hypothermia, Hyperthermia }

        readonly SurvivalTuning tuning;
        // 횃불을 들었을 때 체온을 붙잡아 두는 높이: 저체온 경계(이하면 저체온)보다 이만큼(°C) 위.
        const float TorchFloorMargin = .05f;
        // 쉼터 온기로 올라갈 수 있는 높이: 맑은 낮 기준보다 이만큼(°C) 위까지.
        const float ShelterComfort = .5f;
        // 저체온·고체온이 이어진 시간. 정상으로 돌아오면 0.
        float abnormalTime;
        // 이번 고체온으로 잃은 체력. 고체온이 풀리면 0.
        float heatLost;

        public SurvivorTemperature(SurvivalTuning tuning)
        {
            this.tuning = tuning;
            Reset();
        }

        // 시작 체온은 기획 시트(SurvivalStat 2003 StartValue)를 따른다.
        public float Current { get; private set; }

        // 이번 프레임의 목표 체온(HUD·저체온 피해 계산용).
        public float Target { get; private set; }

        public State Condition => Current <= tuning.HypothermiaAt ? State.Hypothermia
            : Current >= tuning.HyperthermiaAt ? State.Hyperthermia : State.Normal;

        public bool Abnormal => Condition != State.Normal;

        // 저체온·고체온이 이어진 시간(초).
        public float AbnormalSeconds => abnormalTime;

        // 저체온·고체온이 오래 이어져 체력이 줄고 있는지.
        public bool Hurting => HealthDrain > 0;

        // 초당 줄어드는 체력.
        public float HealthDrain
        {
            get
            {
                switch (Condition)
                {
                    case State.Hypothermia:
                        if (abnormalTime < tuning.HypothermiaDamageDelay) return 0;
                        // 몸을 녹이는 중이라 목표가 기준보다 높으면 더 줄지 않는다.
                        return Mathf.Min(SurvivalTuning.HypothermiaDamageMax, tuning.HypothermiaDamagePerDegree * Mathf.Max(0, tuning.HypothermiaAt - Target));
                    case State.Hyperthermia:
                        return abnormalTime >= tuning.HyperthermiaDamageDelay && heatLost < tuning.HyperthermiaDamageMax ? tuning.HyperthermiaDamage : 0;
                    default:
                        return 0;
                }
            }
        }

        // 마르기까지 남은 시간(초). 0이면 마름. 물에 젖은 것과 비에 젖은 것은 추운 정도가 달라 따로 센다.
        float wetLeft, rainWetLeft;

        /// <summary>물속에 있거나 비를 맞거나 아직 젖어 있는지. 젖어 있으면 목표 체온이 내려간다.</summary>
        public bool Wet => wetLeft > 0 || rainWetLeft > 0;

        /// <summary>지금 비를 맞고 있는지(비 오는 날 지붕 밖).</summary>
        public bool RainedOn { get; private set; }

        /// <summary>지금 물속에 있는지(Tick에 넘긴 값). 젖음보다 목표 체온이 더 내려간다.</summary>
        public bool InWater { get; private set; }

        // inWater: 물속에 서 있거나 헤엄치는 중(연못에 숨기 페널티, 12-15). 낮에는 목표가 조금만, 밤에는 크게 내려간다. 나오면 WetSeconds 동안 젖어 있고 불 곁에서는 빨리 마른다.
        public void Tick(float dt, bool night, bool nearFire, bool torch, Rest rest, float fever, WeatherKind weather = WeatherKind.Clear, TravelWear clothing = default, bool inWater = false, CoverKind cover = CoverKind.Open)
        {
            InWater = inWater;
            RainedOn = WorldWeather.IsRain(weather) && cover == CoverKind.Open;
            float dry = dt * (nearFire || torch ? tuning.FireDryScale : 1);
            // 비를 맞는 동안에는 물에 젖은 것도 마르지 않는다. 그치거나 지붕 아래로 들어가야 마르기 시작한다.
            if (inWater) wetLeft = tuning.WetSeconds;
            else if (!RainedOn) wetLeft = Mathf.Max(0, wetLeft - dry);
            rainWetLeft = RainedOn ? tuning.WetSeconds : Mathf.Max(0, rainWetLeft - dry);
            float outside = tuning.BaseTarget + (night ? tuning.NightOffset : 0);
            float target;
            switch (rest)
            {
                case Rest.Normal: target = tuning.BaseTarget; break;
                case Rest.Sunny:
                    target = tuning.SunnyRestTarget;
                    if (!night && weather == WeatherKind.Clear)
                        target -= Mathf.Max(0, target - tuning.BaseTarget) * (1f - clothing.DirectSunHeatMultiplier);
                    break;
                case Rest.Cold: target = outside + tuning.ColdRestOffset; break;
                default:
                    target = outside;
                    if (nearFire) target += tuning.FireBonus;
                    else if (torch) target += tuning.TorchBonus;
                    break;
            }
            // 낮에는 물에 들어가도 조금만 내려간다(12-15). 밤 값은 예전 그대로.
            target += WetChill(night, weather);
            // 쉼터 온기는 추위를 막는 것이라 편한 체온까지만 올린다. 그대로 더하면 낮에 쉼터 안 모닥불 곁에서 고체온이 된다.
            if (cover == CoverKind.Shelter) target = Mathf.Max(target, Mathf.Min(target + tuning.ShelterBonus, tuning.BaseTarget + ShelterComfort));
            Target = Mathf.Clamp(target + fever, tuning.MinTarget, tuning.MaxTarget);
            // 12-18 사용자: 횃불을 들고 있으면 비·밤·물속이어도 저체온 경계 아래로 내려가지 않는다. 이미 저체온이면 경계 바로 위까지 데워진다.
            if (torch) Target = Mathf.Max(Target, tuning.HypothermiaAt + TorchFloorMargin);
            float rate = Target > Current ? tuning.WarmPerSecond : tuning.CoolPerSecond;
            // 12-18 사용자: 저체온에서 데워질 때는 더 빨리 회복한다.
            if (Target > Current && Current <= tuning.HypothermiaAt) rate = tuning.HypothermiaWarmPerSecond;
            if (Target < tuning.BaseTarget && Target < Current) rate *= clothing.CoolingMultiplier;
            // 물속에서는 빨리 식는다. 방장이 믿어 주는 체온 변화 빠르기(데워짐·식음 중 빠른 쪽, HostVitalsServer)를 넘지 않게 그 값까지만.
            if (inWater && Target < Current) rate = Mathf.Max(tuning.WarmPerSecond, tuning.CoolPerSecond);
            Current = Mathf.MoveTowards(Current, Target, rate * dt);
            abnormalTime = Abnormal ? abnormalTime + dt : 0;
            heatLost = Condition == State.Hyperthermia ? heatLost + HealthDrain * dt : 0;
        }

        // 비·물속·젖음은 더하지 않고 가장 추운 것 하나만(GDD 5-1).
        // 비에 젖은 것은 비를 맞고 있을 때보다 더 춥지 않다. 밤 젖음 값(WetOffset)은 연못에 숨기 페널티라 훨씬 커서, 그대로 쓰면 지붕 아래가 비 속보다 춥다.
        float WetChill(bool night, WeatherKind weather)
        {
            float chill = InWater ? tuning.InWaterOffset(night) : wetLeft > 0 ? tuning.WetOffset(night) : 0;
            if (RainedOn) return Mathf.Min(chill, weather == WeatherKind.Storm ? tuning.StormOffset : tuning.RainOffset);
            return rainWetLeft > 0 ? Mathf.Min(chill, Mathf.Max(tuning.WetOffset(night), tuning.RainOffset)) : chill;
        }

        // 저장본·방장이 보낸 체온으로 맞춘다(섬 세이브). 목표 체온은 다음 Tick에서 다시 정해진다.
        public void Restore(float current)
        {
            Current = current;
            Target = current;
            abnormalTime = 0;
            wetLeft = rainWetLeft = 0;
        }

        public void Reset()
        {
            Current = tuning.StartTemperature;
            Target = tuning.StartTemperature;
            abnormalTime = 0;
            wetLeft = rainWetLeft = 0;
            InWater = RainedOn = false;
        }
    }
}
