using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 늑대 무리(2~3마리). 우두머리(살아 있는 첫 마리)가 영역(Home 둘레 Radius) 안을 돌아다니고, 나머지는 우두머리 곁을 따라다닌다.
    // 한 마리가 생존자를 알아채거나 맞으면 무리 전체가 으르렁거리며 덤빈다. 무는 것은 한 번에 한 마리씩(LastBite 뒤 BiteGap초)이라
    // 무리에게 둘러싸여도 맞고 버틸 틈이 있다. 방장(혼자) PC에서만 쓴다.
    public sealed class WolfPack
    {
        // 무리에서 다음 늑대가 물 수 있을 때까지의 간격(초).
        public const float BiteGap = 1.4f;
        // 상주 무리(늑대 서식지)는 생존자가 이보다 멀어지고 화면에 없을 때만 치운다(보통 동물은 120m).
        public const float ResidentKeep = 320f;

        public readonly List<FieldWolf> Members = new List<FieldWolf>();
        public Vector3 Home { get; }
        /// <summary>돌아다니는 범위(m). 밤 범위(NightRadius)를 따로 주면 밤에는 그만큼 넓게 돈다(늑대 서식지 순찰, 12-17).</summary>
        public float Radius => WorldClock.Running && WorldClock.IsNight ? NightRadius : dayRadius;
        public float NightRadius { get; }
        readonly float dayRadius;
        public float LastBite { get; set; } = -100;
        /// <summary>
        /// 0보다 크면 Home 둘레 이 반지름(m) 안으로는 돌아다니며 들어가지 않는다. 늑대 굴 순찰 팀이 굴에서 떨어진 고리
        /// (InnerRadius ~ Radius × .7) 안을 돌게 한다(12-17 사용자). 덤빌 때(추격 등)는 상관없다.
        /// </summary>
        public float InnerRadius { get; set; }
        /// <summary>늑대 서식지에 머무는 무리(멀리 떠나도 바로 치우지 않음).</summary>
        public bool Resident { get; set; }

        public WolfPack(Vector3 home, float radius, float nightRadius = 0)
        {
            Home = home;
            dayRadius = radius;
            NightRadius = nightRadius > 0 ? nightRadius : radius;
        }

        /// <summary>살아 있는 첫 늑대. 없으면 null.</summary>
        public FieldWolf Leader
        {
            get
            {
                foreach (var w in Members)
                    if (!w.Dead) return w;
                return null;
            }
        }

        public bool CanBite => Time.time - LastBite >= BiteGap;

        /// <summary>한 마리가 생존자를 알아챘거나 맞았다: 나머지도 으르렁거리며 덤빈다.</summary>
        public void Alarm(FieldWolf from)
        {
            foreach (var w in Members)
                if (w != from && !w.Dead) w.Alert();
        }

        /// <summary>무리 안에서 이 늑대의 자리(0, 1, 2...). 따라다닐 때 우두머리 둘레의 서로 다른 자리를 잡는다.</summary>
        public int IndexOf(FieldWolf wolf) => Members.IndexOf(wolf);
    }
}
