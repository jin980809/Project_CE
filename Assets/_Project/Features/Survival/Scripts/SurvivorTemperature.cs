using UnityEngine;

namespace ProjectCE.Features.Survival
{
    // 생존자 체온. 수치는 SurvivalTuning.
    // 체온은 목표 온도 쪽으로 천천히 움직인다. 목표는 아래로 정하고 MinTarget~MaxTarget으로 자른다.
    // - 낮·밤·타는 모닥불 곁 목표가 다르고, 횃불을 들면 더해진다(모닥불 곁이면 없음).
    // - 쉴 때: 정상 장소면 36.5, 낮에 그늘이 없으면 더 덥고, 밤에 따뜻하지 않으면 더 춥다.
    // - 식중독 같은 병은 fever만큼 더한다.
    // - 정상에서 벗어난 정도에 따라 단계가 오르고, 마지막 단계면 체력이 줄어든다.
    public sealed class SurvivorTemperature
    {
        public enum Rest { None, Normal, Sunny, Cold }

        public const float Normal = 36.5f;

        readonly SurvivalTuning tuning;

        public SurvivorTemperature(SurvivalTuning tuning) => this.tuning = tuning;

        public float Current { get; private set; } = Normal;
        public float Deviation => Mathf.Abs(Current - Normal);
        public bool Cold => Current < Normal;

        // 0 = 정상, 1~3단계, 4 = 체력이 준다(단계 경계는 수치표).
        public int Stage => tuning.TemperatureStage(Deviation);

        // 초당 줄어드는 체력.
        public float HealthDrain => Stage > 0 && Stage >= tuning.TemperatureStageCount ? tuning.TemperatureDamage : 0;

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
        }

        public void Reset()
        {
            Current = Normal;
        }
    }
}
