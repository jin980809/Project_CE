using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 생존자 체온(docs/SURVIVAL_BALANCE.md 4장, 수치는 임시).
    // 체온은 목표 온도 쪽으로 천천히(초당 0.01°C) 움직인다. 목표는 아래로 정하고 33~40°C로 자른다.
    // - 낮 36.8, 밤 35.2, 타는 모닥불 4m 안 37.0. 횃불을 들면 +0.6(모닥불 곁이면 없음).
    // - 쉴 때: 정상 장소면 36.5, 낮에 그늘이 없으면 37.8, 밤에 따뜻하지 않으면 34.8.
    // - 식중독 같은 병은 fever만큼 더한다.
    // - 36.5에서 1·1.5·2°C 벗어나면 1~3단계, 3°C 이상 벗어나면 체력이 줄어든다.
    public sealed class SurvivorTemperature
    {
        public enum Rest { None, Normal, Sunny, Cold }

        public const float Normal = 36.5f;
        const float DayTarget = 36.8f, NightTarget = 35.2f, FireTarget = 37f, TorchBonus = .6f;
        const float SunnyRest = 37.8f, ColdRest = 34.8f, Rate = .01f, Damage = .25f;

        public float Current { get; private set; } = Normal;
        public float Deviation => Mathf.Abs(Current - Normal);
        public bool Cold => Current < Normal;

        // 0 = 정상, 1~3단계, 4 = 체력이 준다.
        public int Stage
        {
            get
            {
                float d = Deviation;
                return d >= 3 ? 4 : d >= 2 ? 3 : d >= 1.5f ? 2 : d >= 1 ? 1 : 0;
            }
        }

        // 초당 줄어드는 체력.
        public float HealthDrain => Stage == 4 ? Damage : 0;

        public void Tick(float dt, bool night, bool nearFire, bool torch, Rest rest, float fever)
        {
            float target;
            switch (rest)
            {
                case Rest.Normal: target = Normal; break;
                case Rest.Sunny: target = SunnyRest; break;
                case Rest.Cold: target = ColdRest; break;
                default:
                    target = nearFire ? FireTarget : night ? NightTarget : DayTarget;
                    if (torch && !nearFire) target += TorchBonus;
                    break;
            }
            target = Mathf.Clamp(target + fever, 33, 40);
            Current = Mathf.MoveTowards(Current, target, Rate * dt);
        }

        public void Reset()
        {
            Current = Normal;
        }
    }
}
