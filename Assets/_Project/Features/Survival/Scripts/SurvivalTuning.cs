using UnityEngine;
using ProjectCE.Core;
using UnityEngine.Serialization;

namespace ProjectCE.Features.Survival
{
    /// <summary>
    /// 생존 수치 입구(기능개발 목록 B-01). HP·스태미나·포만감·수분·체온·상태이상에 쓰는 숫자를 기능 코드가 여기서 읽습니다.
    /// 기획 시트에 있는 수치(SurvivalStat·SurvivalDebuff·StatusEffect·StatusCure·DayPhase·Weather·GlobalConfig·Item)는 Tables에서 읽고,
    /// 시트에 없는 수치만 이 에셋(SO)에 둡니다(수치표 사용 가이드). 시트 칸이 비어 있으면(기획 미정) 이 에셋 값을 대신 씁니다.
    /// 에셋이 없으면 CreateDefault()가 아래 기본값으로 만든 것을 씁니다.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectCE/Survival/Survival Tuning", fileName = "SurvivalTuning")]
    public sealed class SurvivalTuning : ScriptableObject
    {
        [Header("HP · 기절 (통합기획서 6-3)")]
        [Tooltip("맞은 뒤 연속으로 맞지 않는 시간(초).")]
        [SerializeField, Min(0f)] private float _invulnerableSeconds = 1;
        [Tooltip("이만큼 안 맞아야 자연 회복이 시작된다(초).")]
        [SerializeField, Min(0f)] private float _regenDelay = 10;
        [Tooltip("초당 자연 회복량.")]
        [FormerlySerializedAs("_lightRegen")]
        [SerializeField, Min(0f)] private float _regen = .5f;
        [Tooltip("맞았을 때 출혈이 걸릴 확률. 기획서에 아직 없는 임시 규칙(맨발 I-03이 생기기 전 출혈 테스트용).")]
        [SerializeField, Range(0f, 1f)] private float _hitBleedChance = .25f;
        [Tooltip("기절 화면을 보여 주는 시간(초). 솔로면 그 뒤 거점에서 깨어난다.")]
        [FormerlySerializedAs("_deathSeconds")]
        [SerializeField, Min(0f)] private float _faintSeconds = 4;
        [Tooltip("솔로 기절 뒤 거점에서 깨어날 때 HP 비율.")]
        [SerializeField, Range(0f, 1f)] private float _soloWakeHealth = .5f;

        [Header("동료 구조 (H-03). 시트에 아직 없는 임시값")]
        [Tooltip("서 있는 동료가 있을 때, 이 시간(초) 안에 구조되지 않으면 재료를 잃고 거점에서 깨어난다. 업혀 있거나 깨우는 중에는 멈춘다.")]
        [SerializeField, Min(1f)] private float _allyRescueSeconds = 60;
        [Tooltip("기절한 동료를 업었을 때 이동속도 배율.")]
        [SerializeField, Range(0f, 1f)] private float _carryAllySpeed = .7f;
        [Tooltip("쓰러진 동료 앞에서 E를 이만큼(초) 누르고 있으면 동료가 깨어난다.")]
        [SerializeField, Min(.1f)] private float _allyReviveSeconds = 4;
        [Tooltip("동료가 거점에서 깨웠을 때 HP 비율.")]
        [SerializeField, Range(0f, 1f)] private float _allyReviveHealth = .5f;
        [Tooltip("동료가 거점 밖(쓰러진 자리)에서 깨웠을 때 HP 비율. 12-17 플레이테스트로 추가, 12-18 기획으로 거점과 같은 50%.")]
        [SerializeField, Range(0f, 1f)] private float _allyFieldReviveHealth = .5f;

        [Header("스태미나")]
        [Tooltip("달릴 때 초당 소모량.")]
        [SerializeField, Min(0f)] private float _runCost = 10;
        [Tooltip("초당 회복량.")]
        [SerializeField, Min(0f)] private float _staminaRegen = 15;
        [Tooltip("달리기를 멈추고 회복이 시작되기까지(초).")]
        [SerializeField, Min(0f)] private float _staminaRegenDelay = 1;
        [Tooltip("지친 뒤 이만큼 차야 다시 달릴 수 있다.")]
        [SerializeField, Min(0f)] private float _exhaustRecover = 30;
        // 12-09 결정: 조작 정리·테스트 동안은 스태미나가 줄지 않게 둔다. 밸런스를 다시 볼 때 끈다.
        [Tooltip("켜면 달리기·공격·수영·잠수·낚시대 던지기 등 모든 스태미나 소모를 막는다(당분간 켜 둠).")]
        [SerializeField] private bool _staminaDrainOff = true;

        [Header("낙하 데미지")]
        // 12-15: 조금만 높아도 크게 다쳐서 안전 높이를 올리고(3.5 → 5m) 1m당 피해를 줄였다(12 → 8). 10m에서 떨어지면 78 → 40.
        [Tooltip("이 높이(m)까지는 떨어져도 다치지 않는다. 제자리 점프는 1m.")]
        [SerializeField, Min(0f)] private float _safeFallHeight = 5f;
        [Tooltip("안전 높이를 넘은 1m마다 잃는 HP.")]
        [SerializeField, Min(0f)] private float _fallDamagePerMeter = 8;

        [Header("골절 (높은 곳에서 떨어지면 걸림, 12-15). 시트에 없어 임시값")]
        [Tooltip("이 높이(m) 이상에서 떨어지면 골절. 안전 높이~이 높이 사이는 HP만 준다.")]
        [SerializeField, Min(0f)] private float _fractureFallHeight = 7f;
        [Tooltip("골절이 이어지는 시간(초). 쉬면 휴식 배율만큼 빨리 낫는다.")]
        [SerializeField, Min(0f)] private float _fractureSeconds = 60;
        [Tooltip("골절일 때 이동속도 배율. 다른 감소 요인과 곱한다.")]
        [SerializeField, Range(0f, 1f)] private float _fractureSpeed = .6f;

        [Header("수영 · 잠수 · 익사")]
        [Tooltip("수면에서 헤엄쳐 움직일 때 초당 스태미나 소모. 기본 수영은 거의 지치지 않게 아주 작게(100이 0이 되기까지 약 3분 20초). 수면에 가만히 떠 있으면 소모 없이 회복한다.")]
        [SerializeField, Min(0f)] private float _swimCost = .5f;
        [Tooltip("물속(머리가 잠긴 상태)에 있는 동안 초당 스태미나 소모. 숨 참기 대신 쓴다.")]
        [SerializeField, Min(0f)] private float _diveCost = 8;
        [Tooltip("물속에서 스태미나가 0이면 초당 잃는 HP. HP 0이면 기절(익사)해 거점에서 깨어난다.")]
        [SerializeField, Min(0f)] private float _drownDamage = 12;

        [Header("수분 (나머지는 시트 SurvivalStat 2002)")]
        [Tooltip("낮에는 수분이 이 배율만큼 더 빨리 준다.")]
        [SerializeField, Min(0f)] private float _dayThirstScale = 1.2f;

        [Header("활동 배율 (포만감·수분 소모)")]
        [SerializeField, Min(0f)] private float _idleActivity = .7f;
        [SerializeField, Min(0f)] private float _walkActivity = 1;
        [SerializeField, Min(0f)] private float _runActivity = 2;
        [SerializeField, Min(0f)] private float _sitActivity = .7f;
        [SerializeField, Min(0f)] private float _lieActivity = .5f;

        [Header("체온 (°C) · 목표 체온 방식 (나머지는 시트 SurvivalStat 2003·GlobalConfig·DayPhase·Weather)")]
        [Tooltip("낮에 그늘 없이 쉴 때 목표 체온.")]
        [SerializeField] private float _sunnyRestTarget = 37.8f;
        [Tooltip("밤에 따뜻하지 않은 곳에서 쉬면 그때 목표 체온에 더한다.")]
        [SerializeField] private float _coldRestOffset = -.4f;
        [SerializeField] private float _minTarget = 30, _maxTarget = 40;
        [Tooltip("고체온이 이만큼 이어지면 체력이 줄기 시작한다(초). 시트 HPLossDelay는 저체온에 쓰고, 고체온은 기획서가 '일정 시간'이라 임시값.")]
        [FormerlySerializedAs("_temperatureDamageDelay")]
        [SerializeField, Min(0f)] private float _hyperthermiaDamageDelay = 60;

        [Header("젖음 (물에 들어가면 체온 목표가 내려감, 12-15 연못 숨기 페널티). 시트에 없어 임시값")]
        [Tooltip("밤에 물속에 서 있거나 헤엄치는 동안 목표 체온에 더한다(°C).")]
        [SerializeField] private float _inWaterOffset = -6f;
        [Tooltip("밤에 물에서 나온 뒤 젖어 있는 동안 목표 체온에 더한다(°C).")]
        [SerializeField] private float _wetOffset = -3f;
        // 12-15: 낮에 물에 잠깐 들어갔다 나와 걷기만 해도 저체온이 와서 낮 값을 따로 둔다.
        // 맑은 낮 목표 36.5에 더해도 저체온 경계(35.5)보다 높게 둬서, 비·폭풍우가 겹치지 않으면 낮 물놀이로는 저체온이 오지 않는다.
        [Tooltip("낮에 물속에 있는 동안 목표 체온에 더한다(°C).")]
        [SerializeField] private float _dayInWaterOffset = -.8f;
        [Tooltip("낮에 물에서 나온 뒤 젖어 있는 동안 목표 체온에 더한다(°C).")]
        [SerializeField] private float _dayWetOffset = -.3f;
        [Tooltip("물에서 나온 뒤 마르는 데 걸리는 시간(초).")]
        [SerializeField, Min(0f)] private float _wetSeconds = 90f;
        [Tooltip("모닥불·횃불 곁에서는 이 배율로 빨리 마른다.")]
        [SerializeField, Min(1f)] private float _fireDryScale = 3f;

        // 상태이상(출혈·중독·식중독·구토·경직) 수치는 전부 시트 StatusEffect에서 읽는다.

        [Header("바닷물")]
        [Tooltip("이 시간(초) 안에 여러 번 마시면 토하거나 쓰러진다.")]
        [SerializeField, Min(0f)] private float _seaWindow = 300;
        [Tooltip("창 안에서 이만큼째 마시면 토한다.")]
        [SerializeField, Min(1)] private int _seaVomitCount = 3;

        [Header("휴식 배율 (앉기 / 눕기). 병이 줄어드는 배율은 시트 StatusCure 4103·4104")]
        [Tooltip("체력 자연 회복 배율.")]
        [SerializeField] private Vector2 _restHealthRegen = new Vector2(1.5f, 2);
        [Tooltip("스태미나 회복 배율.")]
        [SerializeField] private Vector2 _restStaminaRegen = new Vector2(1.5f, 2);

        [Header("디버프 (통합기획서 6-1 · 6-5). 경계 값은 시트 SurvivalStat, 아래는 시트 SurvivalDebuff 배율이 비어 있을 때 쓰는 값")]
        [Tooltip("배고픔 디버프일 때 스태미나 회복 배율(시트 2101 Rate가 비어 있을 때).")]
        [SerializeField, Range(0f, 1f)] private float _hungryStaminaRegen = .5f;
        [Tooltip("수분 0일 때 시야 흐림 세기(0~1, 시트 2102 Rate가 비어 있을 때). 경계에서 0으로 시작해 수분이 줄수록 세진다.")]
        [SerializeField, Range(0f, 1f)] private float _thirstBlurMax = .6f;
        [Tooltip("저체온·고체온일 때 이동·작업 속도 배율(시트 2103 Rate가 비어 있을 때).")]
        [SerializeField, Range(0f, 1f)] private float _temperatureSpeed = .8f;

        [Header("기절에서 깨어날 때")]
        [SerializeField, Min(0f)] private float _respawnHunger = 70;
        [SerializeField, Min(0f)] private float _respawnThirst = 70;

        public float InvulnerableSeconds => _invulnerableSeconds;
        public float RegenDelay => _regenDelay;
        public float Regen => _regen;
        public float HitBleedChance => _hitBleedChance;
        public float FaintSeconds => _faintSeconds;
        public float SoloWakeHealth => _soloWakeHealth;
        public float AllyRescueSeconds => _allyRescueSeconds;
        public float CarryAllySpeed => _carryAllySpeed;
        public float AllyReviveSeconds => _allyReviveSeconds;
        public float AllyReviveHealth => _allyReviveHealth;
        public float AllyFieldReviveHealth => _allyFieldReviveHealth;

        public float RunCost => _runCost;
        public float StaminaRegen => _staminaRegen;
        public float StaminaRegenDelay => _staminaRegenDelay;
        public float ExhaustRecover => _exhaustRecover;
        public bool StaminaDrainOff => _staminaDrainOff;
        public float SafeFallHeight => _safeFallHeight;
        public float FallDamagePerMeter => _fallDamagePerMeter;
        public float FractureFallHeight => _fractureFallHeight;
        public float FractureSeconds => _fractureSeconds;
        public float FractureSpeed => _fractureSpeed;
        public float SwimCost => _swimCost;
        public float DiveCost => _diveCost;
        public float DrownDamage => _drownDamage;

        // ── 시트 SurvivalStat (2001 포만감 · 2002 수분 · 2003 체온) ──
        // 포만감·수분 시트 값은 x100(10000 = 100). 게임은 0~100으로 다룬다.
        private static SurvivalStatRow Fullness => Tables.SurvivalStat[2001];
        private static SurvivalStatRow Hydration => Tables.SurvivalStat[2002];
        private static SurvivalStatRow BodyTemp => Tables.SurvivalStat[2003];

        /// <summary>시작 포만감(0~100).</summary>
        public float StartHunger => Hundredth(Fullness.StartValue) ?? SurvivorHunger.Max;
        /// <summary>걷기 기준으로 최대치가 0이 되는 시간(초) = 최대 ÷ 분당 감소 × 60.</summary>
        public float HungerEmptySeconds => EmptySeconds(Fullness);
        public float StarveDamage => Fullness.HPLossPerSecValue ?? 0;
        /// <summary>'배가 고파요' 알림과 배고픔 디버프 경계(시트 LowThreshold).</summary>
        public float HungerLow => Hundredth(Fullness.LowThreshold) ?? 0;

        /// <summary>시작 수분(0~100).</summary>
        public float StartThirst => Hundredth(Hydration.StartValue) ?? SurvivorThirst.Max;
        public float ThirstEmptySeconds => EmptySeconds(Hydration);
        public float ParchDamage => Hydration.HPLossPerSecValue ?? 0;
        public float DayThirstScale => _dayThirstScale;

        public float IdleActivity => _idleActivity;
        public float WalkActivity => _walkActivity;
        public float RunActivity => _runActivity;
        public float SitActivity => _sitActivity;
        public float LieActivity => _lieActivity;

        // ── 체온 ──
        /// <summary>시작·깨어날 때 체온(°C).</summary>
        public float StartTemperature => Hundredth(BodyTemp.StartValue) ?? BaseTarget;
        public float BaseTarget => Hundredth(Tables.Config.BodyTempBaseTarget) ?? Hundredth(BodyTemp.StartValue) ?? 36.5f;
        public float RainOffset => Tables.Weather[7103].TargetTempAddValue ?? 0;
        public float NightOffset => Tables.DayPhase[7002].TargetTempAddValue;
        public float StormOffset => Tables.Weather[7104].TargetTempAddValue ?? 0;
        public float FireBonus => Hundredth(Tables.Config.CampfireTargetTempAdd) ?? 0;
        public float TorchBonus => Hundredth(Tables.Config.TorchTargetTempAdd) ?? 0;
        public float InWaterOffset(bool night) => night ? _inWaterOffset : _dayInWaterOffset;
        public float WetOffset(bool night) => night ? _wetOffset : _dayWetOffset;
        public float WetSeconds => _wetSeconds;
        public float FireDryScale => _fireDryScale;
        public float SunnyRestTarget => _sunnyRestTarget;
        public float ColdRestOffset => _coldRestOffset;
        public float WarmPerSecond => (BodyTemp.WarmPerMinValue ?? 0) / 60f;
        /// <summary>저체온일 때 데워지는 빠르기의 배율(12-18 사용자 "저체온에서 회복되는 시간 빠르게"). 시트에 없는 값이라 코드에 둔다.</summary>
        public const float HypothermiaWarmScale = 2f;
        public float HypothermiaWarmPerSecond => WarmPerSecond * HypothermiaWarmScale;
        public float CoolPerSecond => (BodyTemp.ChangePerMinValue ?? 0) / 60f;
        public float MinTarget => _minTarget;
        public float MaxTarget => _maxTarget;
        public float HypothermiaAt => Hundredth(BodyTemp.LowThreshold) ?? float.NegativeInfinity;
        public float HyperthermiaAt => Hundredth(BodyTemp.HighThreshold) ?? float.PositiveInfinity;
        public float HypothermiaDamageDelay => BodyTemp.HPLossDelaySeconds ?? 0;
        public float HypothermiaDamagePerDegree => BodyTemp.LowTempHPLossPerDegreeValue ?? 0;
        public float HyperthermiaDamageDelay => _hyperthermiaDamageDelay;
        /// <summary>고체온 초당 체력 감소. 시트 체온 줄의 HPLossPerSec(저체온은 LowTempHPLossPerDegree로 따로 계산).</summary>
        public float HyperthermiaDamage => BodyTemp.HPLossPerSecValue ?? 0;

        // ── 시트 StatusEffect (4001 출혈 · 4002 중독 · 4003 식중독 · 4004 구토 · 4005 경직) ──
        // MaxFullnessAdd·HydrationAdd·FullnessAdd 칸은 x100 표시(Unit)가 없어 직접 100으로 나눈다(가이드 규칙).
        private static StatusEffectRow Bleed => Tables.StatusEffect[4001];
        private static StatusEffectRow Poison => Tables.StatusEffect[4002];
        private static StatusEffectRow FoodPoison => Tables.StatusEffect[4003];
        private static StatusEffectRow Vomit => Tables.StatusEffect[4004];
        private static StatusEffectRow Stiff => Tables.StatusEffect[4005];

        public float BleedSeconds => Bleed.DurationSeconds;
        public float BleedDamage => Bleed.HPLossPerSecValue;

        public float VenomSeconds => Poison.DurationSeconds;
        public float VenomDamage => Poison.HPLossPerSecValue;
        public float VenomFever => Poison.TargetTempAddValue;

        public float FoodPoisonSeconds => FoodPoison.DurationSeconds;
        public float FoodPoisonDamage => FoodPoison.HPLossPerSecValue;
        public float FoodPoisonFever => FoodPoison.TargetTempAddValue;
        public float FoodPoisonHungerCut => -FoodPoison.MaxFullnessAdd / 100f;
        public float VomitEvery => Mathf.Max(1f, FoodPoison.ProcIntervalSeconds);
        public float VomitChance => FoodPoison.ProcChanceValue / 100f;
        public float VomitThirst => -Vomit.HydrationAdd / 100f;
        public float VomitHunger => -Vomit.FullnessAdd / 100f;

        public float SeaWindow => _seaWindow;
        public int SeaVomitCount => _seaVomitCount;
        public float StiffSeconds => Stiff.DurationSeconds;

        /// <summary>소금물(바닷물)로 씻으면 출혈 남은 시간에 곱하는 값(시트 StatusCure 4102, 5000 = 0.5).</summary>
        public float SeaWashRemain => Tables.StatusCure[4102].ValueValue / 100f;

        // ── 시트 SurvivalDebuff (경계는 SurvivalStat LowThreshold) ──
        public float HungerDebuffBelow => HungerLow;
        public float HungryStaminaRegen => DebuffRate(2101) ?? _hungryStaminaRegen;
        public float ThirstDebuffBelow => Hundredth(Hydration.LowThreshold) ?? 0;
        public float ThirstBlurMax => DebuffRate(2102) ?? _thirstBlurMax;
        public float TemperatureSpeed => DebuffRate(2103) ?? _temperatureSpeed;
        /// <summary>연료통을 들었을 때 이동속도 배율(시트 Item 6101 MoveSpeedRate, 9000 = 0.9).</summary>
        public float FuelCanSpeed => Tables.Item[6101].MoveSpeedRateValue / 100f;
        /// <summary>감소 요인을 곱해도 이동속도는 이 배율 아래로 내려가지 않는다(GlobalConfig MoveSpeedMinRate, 5000 = 0.5).</summary>
        public float MinSpeed => (Tables.Config.MoveSpeedMinRate ?? 10000) / 10000f;

        public float RespawnHunger => _respawnHunger;
        public float RespawnThirst => _respawnThirst;

        /// <summary>쉴 때 병의 남은 시간이 줄어드는 배율(시트 StatusCure 4103 앉기 · 4104 눕기, 20000 = 2배).</summary>
        public float RestIllness(RestPose pose) =>
            pose == RestPose.Sit ? Tables.StatusCure[4103].ValueValue / 100f
            : pose == RestPose.Lie ? Tables.StatusCure[4104].ValueValue / 100f
            : 1;
        public float RestHealthRegen(RestPose pose) => ByPose(pose, _restHealthRegen);
        public float RestStaminaRegen(RestPose pose) => ByPose(pose, _restStaminaRegen);

        private static float ByPose(RestPose pose, Vector2 sitLie) => pose == RestPose.Sit ? sitLie.x : pose == RestPose.Lie ? sitLie.y : 1;

        private static float? Hundredth(int? value) => value.HasValue ? value.Value / 100f : (float?)null;

        private static float EmptySeconds(SurvivalStatRow stat)
        {
            float perMinute = stat.ChangePerMin ?? 0;
            // 분당 감소가 비어 있거나 0이면 닳지 않게 아주 긴 시간을 준다(0으로 나누지 않도록).
            return perMinute > 0 ? (stat.MaxValue ?? 10000) / perMinute * 60f : float.MaxValue;
        }

        // SurvivalDebuff Rate는 MoveSpeedRate처럼 10000 = 1배로 본다. 비어 있으면(기획 미정) null.
        private static float? DebuffRate(int id) =>
            Tables.SurvivalDebuff.TryGet(id, out var row) && row.RateValue.HasValue ? row.RateValue.Value / 100f : (float?)null;

        /// <summary>에셋을 넣지 않은 씬에서 쓰는 기본값 수치표.</summary>
        public static SurvivalTuning CreateDefault()
        {
            var tuning = CreateInstance<SurvivalTuning>();
            tuning.name = "SurvivalTuning (기본값)";
            tuning.hideFlags = HideFlags.DontSave;
            return tuning;
        }
    }
}
