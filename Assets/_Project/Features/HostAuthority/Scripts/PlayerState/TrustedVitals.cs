using System;
using System.Collections.Generic;
using ProjectCE.Core;

namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 방장이 믿는 참가자 한 명의 생존 수치(B2). 생존 수치는 그 사람 PC가 계산해서 보고하므로,
    /// 그대로 믿으면 체력·포만감을 마음대로 채울 수 있다.
    ///
    /// 방장은 보고를 받을 때마다 직전 믿는 값에서 좋아질 수 있는 만큼만 따라간다.
    /// - 체력·스태미나: 자연 회복(체력은 음식으로 천천히 차는 것 포함) 최대 속도까지. 체력은 먹은 음식이 채우는 만큼(<see cref="AddFood"/>)도. 쓰러졌다 깨어나면 깨어날 때 값까지.
    /// - 포만감·수분: 가방에서 음식·물이 빠진 만큼(<see cref="AddFood"/>). 수분은 물가에 있으면 손으로 떠 마신 만큼도.
    /// - 체온: 오르내리는 최대 속도까지.
    /// - 상태이상: 남은 시간이 쉬기 배율로 줄어드는 만큼. 출혈은 붕대·바닷물이 빠졌으면 바로 멎어도 된다.
    ///   침대에서 자고 아침을 맞았으면(<see cref="AddSleep"/>) 출혈·중독이 한 번에 없어져도 된다.
    /// - 피로: 침대에 누우면 빠르게 풀리는데 누운 시간을 재지 않으므로 보고를 그대로 믿는다.
    /// 나빠지는 쪽은 그대로 믿는다(자기 손해). 섬 세이브에는 이 믿는 값을 쓴다.
    ///
    /// Unity 없이 도는 순수 코드다(서버 테스트 프로젝트에서 자동 테스트).
    /// </summary>
    public sealed class TrustedVitals
    {
        /// <summary>수치 최대값(체력·스태미나·피로).</summary>
        public const float Max = 100f;

        /// <summary>포만감·수분 최대값(12-31). 생존 쪽 SurvivorHunger.Max·SurvivorThirst.Max와 같아야 한다.</summary>
        public const float NeedMax = 120f;

        /// <summary>반올림·프레임 차이로 생기는 작은 차이는 넘긴다.</summary>
        public const float Slack = 1f;

        /// <summary>보고 간격이 접속 상태로 늘어나는 것 대비, 지난 시간에 곱하는 여유.</summary>
        public const float TimeGrace = 1.5f;

        /// <summary>한 번에 인정하는 지난 시간 최대(초). 오래 끊겼다 와도 한꺼번에 많이 회복하지 못하게.</summary>
        public const float MaxGap = 10f;

        /// <summary>먹은 음식·치료를 기억하는 시간(초). 수치 보고는 가방 보고보다 늦게 올 수 있다.</summary>
        public const float BudgetSeconds = 10f;

        public bool Known { get; private set; }
        public PlayerVitals Value { get; private set; }

        private float _lastAt;
        private float _faintedAt = float.NegativeInfinity;
        private float _hunger, _thirst, _heal;
        private float _foodUntil = float.NegativeInfinity;
        private float _cureUntil = float.NegativeInfinity;
        private float _sleptUntil = float.NegativeInfinity;
        private float _splintUntil = float.NegativeInfinity;
        private float _releasedUntil = float.NegativeInfinity;

        /// <summary>저장본에서 되살렸거나 처음 보고를 받았다. 이 값을 그대로 믿는다.</summary>
        public void Set(PlayerVitals value, float now)
        {
            Value = Clamp(value);
            Known = true;
            _lastAt = now;
            _faintedAt = Value.Health <= 0 ? now : float.NegativeInfinity;
            _hunger = _thirst = _heal = 0;
        }

        /// <summary>가방에서 음식·물이 빠졌다(먹었을 수 있다). 포만감·수분·체력이 그만큼 올라도 된다.</summary>
        public void AddFood(float hunger, float thirst, float heal, float now)
        {
            if (now > _foodUntil) _hunger = _thirst = _heal = 0;
            if (hunger > 0) _hunger += hunger;
            if (thirst > 0) _thirst += thirst;
            if (heal > 0) _heal += heal;
            _foodUntil = now + BudgetSeconds;
        }

        /// <summary>가방에서 붕대·바닷물이 빠졌다(출혈을 치료했을 수 있다).</summary>
        public void AddCure(float now) => _cureUntil = now + BudgetSeconds;

        /// <summary>가방에서 부목이 빠졌다(골절을 치료했을 수 있다).</summary>
        public void AddSplint(float now) => _splintUntil = now + BudgetSeconds;

        /// <summary>테스트 창으로 수치를 바꿨다. 잠깐 보고를 그대로 믿는다(출시 빌드에서는 부르는 곳이 없다).</summary>
        public void Release(float now) => _releasedUntil = now + BudgetSeconds;

        /// <summary>침대에서 자고 아침을 맞았다(출혈·중독이 없어졌을 수 있다).</summary>
        public void AddSleep(float now) => _sleptUntil = now + BudgetSeconds;

        /// <summary>
        /// 새 보고를 받는다. 처음이면 그대로 믿는다(섬에 들어온 상태). 숫자가 아닌 값이 있으면 버리고 false.
        /// 좋아질 수 있는 것보다 많이 좋아졌으면 믿는 값은 그만큼만 따라가고, unexplained에 (수치 이름, 이전, 보고, 허용) 설명을 담는다.
        /// </summary>
        public bool Accept(PlayerVitals reported, float now, VitalsLimits limits, bool nearWater, List<string> unexplained = null)
        {
            if (!reported.IsFinite) return false;
            reported = Clamp(reported);
            if (!Known || now <= _releasedUntil)
            {
                Set(reported, now);
                return true;
            }

            float dt = Math.Min(MaxGap, Math.Max(0f, now - _lastAt)) * TimeGrace;
            _lastAt = now;
            if (now > _foodUntil) _hunger = _thirst = _heal = 0;
            if (nearWater) _thirst += limits.HandDrinkPerSecond * dt;

            var was = Value;
            var next = reported;

            if (was.Health <= 0 && reported.Health > 0)
            {
                // 깨어남(H-05): 체력은 깨어날 때 값까지, 포만감·수분은 깨어날 때 값과 이전 값 중 큰 쪽까지. 체온·상태이상은 처음으로 돌아간다.
                if (now - _faintedAt < limits.FaintSeconds * .5f)
                    unexplained?.Add($"너무 빨리 깨어남 ({now - _faintedAt:0.#}초)");
                next.Health = Up("체력", 0, reported.Health, limits.WakeHealth, unexplained);
                next.Hunger = Up("포만감", was.Hunger, reported.Hunger, Math.Max(0, limits.WakeHunger - was.Hunger) + _hunger, unexplained, NeedMax);
                next.Thirst = Up("수분", was.Thirst, reported.Thirst, Math.Max(0, limits.WakeThirst - was.Thirst) + _thirst, unexplained, NeedMax);
                next.Stamina = reported.Stamina;
            }
            else
            {
                float regen = limits.HealthRegen * dt;
                next.Health = Up("체력", was.Health, reported.Health, regen + _heal, unexplained);
                // 저절로 찬 만큼은 빼고, 음식으로 찬 만큼만 쓴 것으로 친다.
                _heal = Math.Max(0, _heal - Math.Max(0, next.Health - was.Health - regen));
                next.Stamina = Up("스태미나", was.Stamina, reported.Stamina, limits.StaminaRegen * dt, unexplained);
                next.Hunger = Up("포만감", was.Hunger, reported.Hunger, _hunger, unexplained, NeedMax);
                next.Thirst = Up("수분", was.Thirst, reported.Thirst, _thirst, unexplained, NeedMax);
                next.Temperature = Toward("체온", was.Temperature, reported.Temperature, limits.TemperatureRate * dt, unexplained);
                float decay = limits.EffectDecay * dt;
                bool cured = now <= _cureUntil, slept = now <= _sleptUntil;
                next.Bleeding = Heal("출혈", was.Bleeding, reported.Bleeding, cured || slept ? float.MaxValue : decay, unexplained);
                next.Venom = Heal("중독", was.Venom, reported.Venom, slept ? float.MaxValue : decay, unexplained);
                next.FoodPoisoning = Heal("식중독", was.FoodPoisoning, reported.FoodPoisoning, decay, unexplained);
                // 경직은 쉬어도 빨리 풀리지 않는다.
                next.Stiff = Heal("경직", was.Stiff, reported.Stiff, dt, unexplained);
                next.Fracture = Heal("골절", was.Fracture, reported.Fracture, now <= _splintUntil ? float.MaxValue : decay, unexplained);
                if (reported.Fracture <= 0 && was.Fracture > 0) _splintUntil = float.NegativeInfinity;
                if (cured && reported.Bleeding <= 0 && was.Bleeding > 0) _cureUntil = float.NegativeInfinity;
            }

            _hunger = Math.Max(0, _hunger - Math.Max(0, next.Hunger - was.Hunger));
            _thirst = Math.Max(0, _thirst - Math.Max(0, next.Thirst - was.Thirst));
            if (next.Health <= 0 && was.Health > 0) _faintedAt = now;
            Value = next;
            return true;
        }

        // 좋아진 양이 allow를 넘으면 allow까지만 믿는다.
        private static float Up(string name, float was, float got, float allow, List<string> log, float max = Max)
        {
            if (got <= was + allow + Slack) return got;
            log?.Add($"{name} {was:0.#} → {got:0.#} (허용 +{allow:0.#})");
            return Math.Min(max, was + allow);
        }

        // 체온은 양쪽 모두 최대 속도까지만 따라간다.
        private static float Toward(string name, float was, float got, float allow, List<string> log)
        {
            float gap = got - was;
            if (Math.Abs(gap) <= allow + Slack * .1f) return got;
            log?.Add($"{name} {was:0.#} → {got:0.#} (허용 ±{allow:0.##})");
            return was + Math.Sign(gap) * allow;
        }

        // 상태이상 남은 시간은 allow만큼까지만 줄 수 있다. 늘어나는 것(새로 걸림)은 그대로 믿는다.
        private static float Heal(string name, float was, float got, float allow, List<string> log)
        {
            if (got >= was || was - got <= allow + Slack) return got;
            log?.Add($"{name} 남은 {was:0.#}초 → {got:0.#}초 (허용 -{allow:0.#})");
            return Math.Max(0, was - allow);
        }

        private static PlayerVitals Clamp(PlayerVitals v)
        {
            v.Health = Math.Min(Max, Math.Max(0, v.Health));
            v.Stamina = Math.Min(Max, Math.Max(0, v.Stamina));
            v.Hunger = Math.Min(NeedMax, Math.Max(0, v.Hunger));
            v.Thirst = Math.Min(NeedMax, Math.Max(0, v.Thirst));
            v.Bleeding = Math.Max(0, v.Bleeding);
            v.Venom = Math.Max(0, v.Venom);
            v.FoodPoisoning = Math.Max(0, v.FoodPoisoning);
            v.Stiff = Math.Max(0, v.Stiff);
            v.Fracture = Math.Max(0, v.Fracture);
            v.Fatigue = Math.Min(Max, Math.Max(0, v.Fatigue));
            v.Awake = Math.Max(0, v.Awake);
            return v;
        }
    }
}
