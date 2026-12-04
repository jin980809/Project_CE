using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 생존자 체온(기획서 5-1 추위, 5-4 밤에 추위가 강해짐, 수치는 임시).
    // - 낮에는 36.5°C로, 밤에는 35.2°C 쪽으로 천천히(초당 0.01°C) 움직인다.
    // - 타고 있는 모닥불 곁이면 37.0°C 쪽으로 데워지고, 횃불을 들고 있으면 0.6°C 더 따뜻한 쪽으로 간다.
    // - 36.5에서 1·1.5·2°C 벗어나면 1~3단계, 3°C 이상 벗어나면 체력이 줄어든다.
    // - 비·폭풍우(기획서 5-5)는 날씨 기능이 생기면 목표 온도를 더 낮춘다.
    public sealed class SurvivorTemperature
    {
        public const float Normal = 36.5f;
        const float NightTarget = 35.2f, FireTarget = 37f, TorchBonus = .6f, Rate = .01f, Damage = .25f;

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

        public void Tick(float dt, bool night, bool nearFire, bool torch)
        {
            float target = nearFire ? FireTarget : night ? NightTarget : Normal;
            if (torch && !nearFire) target += TorchBonus;
            Current = Mathf.MoveTowards(Current, target, Rate * dt);
        }

        public void Reset()
        {
            Current = Normal;
        }
    }
}
