using UnityEngine;

namespace ProjectCE.Features.Survival
{
    // 생존자 체온(통합기획서 6-1). 수치는 SurvivalTuning.
    // 체온은 목표 온도 쪽으로 천천히 움직인다. 목표는 아래로 정하고 MinTarget~MaxTarget으로 자른다.
    // - 낮·밤·타는 모닥불 곁 목표가 다르고, 횃불을 들면 더해진다(모닥불 곁이면 없음).
    // - 쉴 때: 정상 장소면 36.5, 낮에 그늘이 없으면 더 덥고, 밤에 따뜻하지 않으면 더 춥다.
    // - 식중독 같은 병은 fever만큼 더한다.
    // - 35.5°C 이하면 저체온, 38.0°C 이상이면 고체온. 이 상태가 일정 시간 이어지면 체력이 서서히 준다.
    //   (이동·작업 속도 감소는 이동속도 계산을 만들 때 Condition을 읽어 넣는다.)
    public sealed class SurvivorTemperature
    {
        public enum Rest { None, Normal, Sunny, Cold }

        public enum State { Normal, Hypothermia, Hyperthermia }

        public const float Normal = 36.5f;

        readonly SurvivalTuning tuning;
        // 저체온·고체온이 이어진 시간. 정상으로 돌아오면 0.
        float abnormalTime;

        public SurvivorTemperature(SurvivalTuning tuning) => this.tuning = tuning;

        public float Current { get; private set; } = Normal;

        public State Condition => Current <= tuning.HypothermiaAt ? State.Hypothermia
            : Current >= tuning.HyperthermiaAt ? State.Hyperthermia : State.Normal;

        public bool Abnormal => Condition != State.Normal;

        // 저체온·고체온이 이어진 시간(초).
        public float AbnormalSeconds => abnormalTime;

        // 저체온·고체온이 오래 이어져 체력이 줄고 있는지.
        public bool Hurting => Abnormal && abnormalTime >= tuning.TemperatureDamageDelay;

        // 초당 줄어드는 체력.
        public float HealthDrain => Hurting ? tuning.TemperatureDamage : 0;

        public void Tick(float dt, bool night, bool nearFire, bool torch, Rest rest, float fever)
        {
            float target;
            switch (rest)
            {
                case Rest.Normal: target = Normal; break;
                case Rest.Sunny: target = tuning.SunnyRestTarget; break;
                case Rest.Cold: target = tuning.ColdRestTarget; break;
                default:
                    target = nearFire ? tuning.FireTarget : night ? tuning.NightTarget : tuning.DayTarget;
                    if (torch && !nearFire) target += tuning.TorchBonus;
                    break;
            }
            target = Mathf.Clamp(target + fever, tuning.MinTarget, tuning.MaxTarget);
            Current = Mathf.MoveTowards(Current, target, tuning.TemperatureRate * dt);
            abnormalTime = Abnormal ? abnormalTime + dt : 0;
        }

        public void Reset()
        {
            Current = Normal;
            abnormalTime = 0;
        }
    }
}
