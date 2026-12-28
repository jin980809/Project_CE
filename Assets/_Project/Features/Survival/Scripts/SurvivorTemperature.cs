using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Survival
{
    // 생존자 체온(GDD 5-1). 수치는 SurvivalTuning.
    // 목표 체온 방식: 체온은 목표 체온 쪽으로 움직이다가 닿으면 멈춘다. 데워질 때 분당 1.0°C, 식을 때 분당 0.6°C로 늘 같다.
    // - 목표 = 맑은 낮 맨몸 기준 + 옷 + 밤 + (비·폭풍우와 젖음 중 큰 것 하나) + (모닥불·횃불 중 큰 것 하나) + 쉼터. MinTarget~MaxTarget으로 자른다.
    //   환경은 목표 체온만 바꾸고 변하는 속도는 바꾸지 않는다.
    // - 35.5°C 이하면 저체온, 38.0°C 이상이면 고체온. 횃불을 손에 들고 있으면 저체온에 걸리지 않는다.
    //   저체온이 30초 이어지면 초당 0.6 × (35.5 − 목표 체온)만큼 HP가 준다(목표가 낮을수록, 즉 날씨가 험할수록 빨리, 초당 1까지 12-22).
    //   고체온은 60초 뒤부터 고정량.
    public sealed class SurvivorTemperature
    {
        public enum State { Normal, Hypothermia, Hyperthermia }

        // 날씨. 날씨 시스템(S-03)이 생기기 전에는 늘 맑음.
        public enum Weather { Clear, Rain, Storm }

        readonly SurvivalTuning tuning;
        // 횃불을 들었을 때 체온을 붙잡아 두는 높이: 저체온 경계(이하면 저체온)보다 이만큼(°C) 위.
        const float TorchFloorMargin = .05f;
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

        // 물에서 나온 뒤 마르기까지 남은 시간(초). 0이면 마름.
        float wetLeft;

        /// <summary>물속에 있거나 아직 젖어 있는지. 젖어 있으면 목표 체온이 내려간다.</summary>
        public bool Wet => wetLeft > 0;

        /// <summary>지금 물속에 있는지(Tick에 넘긴 값).</summary>
        public bool InWater { get; private set; }

        // torchHeld: 켜진 횃불을 손에 듦. warmTorch: 내 횃불이나 가까운 횃불(동료가 든 것, 세운 것)의 온기를 받음. sheltered: 쉼터 안.
        // inWater: 물속에 서 있거나 헤엄치는 중. 나오면 WetSeconds 동안 젖어 있고 모닥불 곁에서는 빨리 마른다.
        public void Tick(float dt, bool night, bool nearFire, bool torchHeld, bool warmTorch, bool sheltered, Weather weather = Weather.Clear, TravelWear clothing = default, bool inWater = false)
        {
            InWater = inWater;
            if (inWater) wetLeft = tuning.WetSeconds;
            else if (wetLeft > 0) wetLeft = Mathf.Max(0, wetLeft - dt * (nearFire ? tuning.FireDryScale : 1));
            float target = tuning.BaseTarget + clothing.TargetTemperature(night) + (night ? tuning.NightOffset : 0)
                + Mathf.Min(WeatherOffset(weather), Wet ? tuning.WetOffset : 0)
                + Mathf.Max(nearFire ? tuning.FireBonus : 0, torchHeld || warmTorch ? tuning.TorchBonus : 0)
                + (sheltered ? tuning.ShelterBonus : 0);
            Target = Mathf.Clamp(target, tuning.MinTarget, tuning.MaxTarget);
            // 횃불을 들고 있으면 저체온 경계 아래로 내려가지 않는다. 이미 저체온이면 경계 바로 위까지 데워진다.
            if (torchHeld) Target = Mathf.Max(Target, tuning.HypothermiaAt + TorchFloorMargin);
            Current = Mathf.MoveTowards(Current, Target, (Target > Current ? tuning.WarmPerSecond : tuning.CoolPerSecond) * dt);
            abnormalTime = Abnormal ? abnormalTime + dt : 0;
            heatLost = Condition == State.Hyperthermia ? heatLost + HealthDrain * dt : 0;
        }

        float WeatherOffset(Weather weather) => weather == Weather.Storm ? tuning.StormOffset : weather == Weather.Rain ? tuning.RainOffset : 0;

        // 저장본·방장이 보낸 체온으로 맞춘다(섬 세이브). 목표 체온은 다음 Tick에서 다시 정해진다.
        public void Restore(float current)
        {
            Current = current;
            Target = current;
            abnormalTime = 0;
            wetLeft = 0;
        }

        public void Reset()
        {
            Current = tuning.StartTemperature;
            Target = tuning.StartTemperature;
            abnormalTime = 0;
            wetLeft = 0;
            InWater = false;
        }
    }
}
