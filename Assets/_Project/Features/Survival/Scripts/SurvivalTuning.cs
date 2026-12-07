using UnityEngine;
using UnityEngine.Serialization;

namespace ProjectCE.Features.Survival
{
    /// <summary>
    /// 생존 수치표(기능개발 목록 B-01). HP·스태미나·포만감·수분·체온·상태이상에 쓰는 숫자를 한곳에 모읍니다.
    /// 기획에서 수치가 바뀌면 코드 대신 이 에셋을 고칩니다. 나중에 서버가 수치표를 배포(D-05)할 때도 이 형식을 기준으로 맞춥니다.
    /// 에셋이 없으면 CreateDefault()가 아래 기본값으로 만든 것을 씁니다. 기본값은 지금까지 코드에 있던 값(임시)과 같습니다.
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
        [SerializeField, Range(0f, 1f)] private float _soloWakeHealth = 1;

        [Header("스태미나")]
        [Tooltip("달릴 때 초당 소모량.")]
        [SerializeField, Min(0f)] private float _runCost = 10;
        [Tooltip("초당 회복량.")]
        [SerializeField, Min(0f)] private float _staminaRegen = 15;
        [Tooltip("달리기를 멈추고 회복이 시작되기까지(초).")]
        [SerializeField, Min(0f)] private float _staminaRegenDelay = 1;
        [Tooltip("지친 뒤 이만큼 차야 다시 달릴 수 있다.")]
        [SerializeField, Min(0f)] private float _exhaustRecover = 30;

        [Header("수영 · 잠수 · 익사")]
        [Tooltip("수면에서 헤엄쳐 움직일 때 초당 스태미나 소모. 기본 수영은 거의 지치지 않게 아주 작게(100이 0이 되기까지 약 3분 20초). 수면에 가만히 떠 있으면 소모 없이 회복한다.")]
        [SerializeField, Min(0f)] private float _swimCost = .5f;
        [Tooltip("물속(머리가 잠긴 상태)에 있는 동안 초당 스태미나 소모. 숨 참기 대신 쓴다.")]
        [SerializeField, Min(0f)] private float _diveCost = 8;
        [Tooltip("물속에서 스태미나가 0이면 초당 잃는 HP. HP 0이면 기절(익사)해 거점에서 깨어난다.")]
        [SerializeField, Min(0f)] private float _drownDamage = 12;

        [Header("포만감")]
        [Tooltip("걷기 기준으로 100이 0이 되는 시간(초).")]
        [SerializeField, Min(1f)] private float _hungerEmptySeconds = 900;
        [Tooltip("0일 때 초당 체력 감소.")]
        [SerializeField, Min(0f)] private float _starveDamage = .25f;
        [Tooltip("이 값 아래면 '배가 고파요' 알림.")]
        [SerializeField, Min(0f)] private float _hungerLow = 30;

        [Header("수분")]
        [Tooltip("걷기 기준으로 100이 0이 되는 시간(초).")]
        [SerializeField, Min(1f)] private float _thirstEmptySeconds = 600;
        [Tooltip("0일 때 초당 체력 감소.")]
        [SerializeField, Min(0f)] private float _parchDamage = .25f;
        [Tooltip("낮에는 수분이 이 배율만큼 더 빨리 준다.")]
        [SerializeField, Min(0f)] private float _dayThirstScale = 1.2f;

        [Header("활동 배율 (포만감·수분 소모)")]
        [SerializeField, Min(0f)] private float _idleActivity = .7f;
        [SerializeField, Min(0f)] private float _walkActivity = 1;
        [SerializeField, Min(0f)] private float _runActivity = 2;
        [SerializeField, Min(0f)] private float _sitActivity = .7f;
        [SerializeField, Min(0f)] private float _lieActivity = .5f;

        [Header("체온 (°C) · 목표 체온 방식 (12-07 확정 R-15·R-16)")]
        [Tooltip("맑은 낮 목표 체온. 여기에 밤·비·폭풍우·모닥불·횃불 보정을 더한다.")]
        [SerializeField] private float _baseTarget = 36.5f;
        [Tooltip("비 올 때 목표 체온 보정.")]
        [SerializeField] private float _rainOffset = -1.2f;
        [Tooltip("밤 보정 = 비 보정 × 이 값(확정: 1.5배).")]
        [SerializeField, Min(0f)] private float _nightPerRain = 1.5f;
        [Tooltip("폭풍우일 때 목표 체온 보정(비 보정 대신). 폭풍우는 체온 변동 속도를 바꾸지 않는다.")]
        [SerializeField] private float _stormOffset = -2.5f;
        [Tooltip("타는 모닥불 곁이면 목표 체온에 더한다. 기획 값이 아직 없어 임시값(맑은 밤 곁이면 예전과 같은 37.0°C).")]
        [SerializeField] private float _fireBonus = 2.3f;
        [Tooltip("횃불을 들면 목표 체온에 더한다(모닥불 곁이면 없음).")]
        [SerializeField] private float _torchBonus = .6f;
        [Tooltip("낮에 그늘 없이 쉴 때 목표 체온.")]
        [SerializeField] private float _sunnyRestTarget = 37.8f;
        [Tooltip("밤에 따뜻하지 않은 곳에서 쉬면 그때 목표 체온에 더한다.")]
        [SerializeField] private float _coldRestOffset = -.4f;
        [Tooltip("목표가 더 높을 때 데워지는 속도(분당 °C).")]
        [SerializeField, Min(0f)] private float _warmPerMinute = 1f;
        [Tooltip("목표가 더 낮을 때 식는 속도(분당 °C).")]
        [SerializeField, Min(0f)] private float _coolPerMinute = .6f;
        [SerializeField] private float _minTarget = 30, _maxTarget = 40;
        [Tooltip("이 체온 이하면 저체온(통합기획서 6-1).")]
        [SerializeField] private float _hypothermiaAt = 35.5f;
        [Tooltip("이 체온 이상이면 고체온(통합기획서 6-1).")]
        [SerializeField] private float _hyperthermiaAt = 38f;
        [Tooltip("저체온이 이만큼 이어지면 체력이 줄기 시작한다(초).")]
        [SerializeField, Min(0f)] private float _hypothermiaDamageDelay = 30;
        [Tooltip("저체온 초당 체력 감소 = 이 값 × (저체온 기준 − 목표 체온).")]
        [SerializeField, Min(0f)] private float _hypothermiaDamagePerDegree = .6f;
        [Tooltip("고체온이 이만큼 이어지면 체력이 줄기 시작한다(초). 기획서는 '일정 시간'이라 임시값.")]
        [FormerlySerializedAs("_temperatureDamageDelay")]
        [SerializeField, Min(0f)] private float _hyperthermiaDamageDelay = 60;
        [Tooltip("고체온이 오래 이어질 때 초당 체력 감소.")]
        [FormerlySerializedAs("_temperatureDamage")]
        [SerializeField, Min(0f)] private float _hyperthermiaDamage = .25f;

        [Header("상태이상: 출혈 (통합기획서 6-4)")]
        [Tooltip("지속 시간(초). 맞으면 확률로 걸린다(HitBleedChance). 붕대로 즉시 멈추고, 소금물로 씻으면 남은 시간 절반(한 번), 쉬면 빨리 끝난다.")]
        [SerializeField, Min(0f)] private float _bleedSeconds = 120;
        [Tooltip("초당 체력 감소.")]
        [FormerlySerializedAs("_bleedRate")]
        [SerializeField, Min(0f)] private float _bleedDamage = .5f;

        [Header("상태이상: 중독 (통합기획서 6-4)")]
        [Tooltip("지속 시간(초). 독 열매·버섯, 독사.")]
        [SerializeField, Min(0f)] private float _venomSeconds = 90;
        [Tooltip("초당 체력 감소(12-07 확정 R-14).")]
        [SerializeField, Min(0f)] private float _venomDamage = .3f;
        [Tooltip("목표 체온에 더하는 값(°C).")]
        [SerializeField] private float _venomFever = 1f;

        [Header("상태이상: 식중독 (통합기획서 6-4)")]
        [FormerlySerializedAs("_poisonSeconds")]
        [SerializeField, Min(0f)] private float _foodPoisonSeconds = 180;
        [Tooltip("초당 체력 감소(12-07 확정 R-14).")]
        [FormerlySerializedAs("_poisonDamage")]
        [SerializeField, Min(0f)] private float _foodPoisonDamage = .3f;
        [Tooltip("목표 체온에 더하는 값(°C).")]
        [FormerlySerializedAs("_poisonFever")]
        [SerializeField] private float _foodPoisonFever = 1.2f;
        [Tooltip("최대 포만감에서 빼는 값.")]
        [FormerlySerializedAs("_poisonHungerCut")]
        [SerializeField, Min(0f)] private float _foodPoisonHungerCut = 20;
        [Tooltip("구토를 굴리는 간격(초).")]
        [SerializeField, Min(1f)] private float _vomitEvery = 40;
        [SerializeField, Range(0f, 1f)] private float _vomitChance = .5f;

        [Header("구토")]
        [SerializeField, Min(0f)] private float _vomitThirst = 15;
        [SerializeField, Min(0f)] private float _vomitHunger = 10;

        [Header("바닷물")]
        [Tooltip("이 시간(초) 안에 여러 번 마시면 토하거나 쓰러진다.")]
        [SerializeField, Min(0f)] private float _seaWindow = 300;
        [Tooltip("창 안에서 이만큼째 마시면 토한다.")]
        [SerializeField, Min(1)] private int _seaVomitCount = 3;
        [Tooltip("토한 뒤 창 안에서 또 마시면 경직(쓰러져 움직일 수 없음)되는 시간(초). HP 0의 기절과는 다르다.")]
        [FormerlySerializedAs("_faintSeconds")]
        [SerializeField, Min(0f)] private float _stiffSeconds = 10;

        [Header("휴식 배율 (앉기 / 눕기)")]
        [Tooltip("병의 남은 시간이 줄어드는 배율.")]
        [SerializeField] private Vector2 _restIllness = new Vector2(2, 3);
        [Tooltip("체력 자연 회복 배율.")]
        [SerializeField] private Vector2 _restHealthRegen = new Vector2(1.5f, 2);
        [Tooltip("스태미나 회복 배율.")]
        [SerializeField] private Vector2 _restStaminaRegen = new Vector2(1.5f, 2);

        [Header("디버프 (통합기획서 6-1 · 6-5)")]
        [Tooltip("포만감이 이 값 아래면 배고픔 디버프(HUD 1단계와 같은 경계).")]
        [SerializeField, Range(0f, 100f)] private float _hungerDebuffBelow = 60;
        [Tooltip("배고픔 디버프일 때 스태미나 회복 배율.")]
        [SerializeField, Range(0f, 1f)] private float _hungryStaminaRegen = .5f;
        [Tooltip("수분이 이 값 아래면 시야가 흐려지기 시작한다(HUD 1단계와 같은 경계).")]
        [SerializeField, Range(0f, 100f)] private float _thirstDebuffBelow = 60;
        [Tooltip("수분 0일 때 시야 흐림 세기(0~1). 경계에서 0으로 시작해 수분이 줄수록 세진다.")]
        [SerializeField, Range(0f, 1f)] private float _thirstBlurMax = .6f;
        [Tooltip("저체온·고체온일 때 이동·작업 속도 배율.")]
        [SerializeField, Range(0f, 1f)] private float _temperatureSpeed = .8f;
        [Tooltip("연료통을 들었을 때 이동속도 배율(연료통 G-01이 생기면 연결).")]
        [SerializeField, Range(0f, 1f)] private float _fuelCanSpeed = .9f;
        [Tooltip("감소 요인을 곱해도 이동속도는 이 배율 아래로 내려가지 않는다.")]
        [SerializeField, Range(0f, 1f)] private float _minSpeed = .5f;

        [Header("기절에서 깨어날 때")]
        [SerializeField, Min(0f)] private float _respawnHunger = 70;
        [SerializeField, Min(0f)] private float _respawnThirst = 70;

        public float InvulnerableSeconds => _invulnerableSeconds;
        public float RegenDelay => _regenDelay;
        public float Regen => _regen;
        public float HitBleedChance => _hitBleedChance;
        public float FaintSeconds => _faintSeconds;
        public float SoloWakeHealth => _soloWakeHealth;

        public float RunCost => _runCost;
        public float StaminaRegen => _staminaRegen;
        public float StaminaRegenDelay => _staminaRegenDelay;
        public float ExhaustRecover => _exhaustRecover;
        public float SwimCost => _swimCost;
        public float DiveCost => _diveCost;
        public float DrownDamage => _drownDamage;

        public float HungerEmptySeconds => _hungerEmptySeconds;
        public float StarveDamage => _starveDamage;
        public float HungerLow => _hungerLow;

        public float ThirstEmptySeconds => _thirstEmptySeconds;
        public float ParchDamage => _parchDamage;
        public float DayThirstScale => _dayThirstScale;

        public float IdleActivity => _idleActivity;
        public float WalkActivity => _walkActivity;
        public float RunActivity => _runActivity;
        public float SitActivity => _sitActivity;
        public float LieActivity => _lieActivity;

        public float BaseTarget => _baseTarget;
        public float RainOffset => _rainOffset;
        public float NightOffset => _rainOffset * _nightPerRain;
        public float StormOffset => _stormOffset;
        public float FireBonus => _fireBonus;
        public float TorchBonus => _torchBonus;
        public float SunnyRestTarget => _sunnyRestTarget;
        public float ColdRestOffset => _coldRestOffset;
        public float WarmPerSecond => _warmPerMinute / 60f;
        public float CoolPerSecond => _coolPerMinute / 60f;
        public float MinTarget => _minTarget;
        public float MaxTarget => _maxTarget;
        public float HypothermiaAt => _hypothermiaAt;
        public float HyperthermiaAt => _hyperthermiaAt;
        public float HypothermiaDamageDelay => _hypothermiaDamageDelay;
        public float HypothermiaDamagePerDegree => _hypothermiaDamagePerDegree;
        public float HyperthermiaDamageDelay => _hyperthermiaDamageDelay;
        public float HyperthermiaDamage => _hyperthermiaDamage;

        public float BleedSeconds => _bleedSeconds;
        public float BleedDamage => _bleedDamage;

        public float VenomSeconds => _venomSeconds;
        public float VenomDamage => _venomDamage;
        public float VenomFever => _venomFever;

        public float FoodPoisonSeconds => _foodPoisonSeconds;
        public float FoodPoisonDamage => _foodPoisonDamage;
        public float FoodPoisonFever => _foodPoisonFever;
        public float FoodPoisonHungerCut => _foodPoisonHungerCut;
        public float VomitEvery => _vomitEvery;
        public float VomitChance => _vomitChance;
        public float VomitThirst => _vomitThirst;
        public float VomitHunger => _vomitHunger;

        public float SeaWindow => _seaWindow;
        public int SeaVomitCount => _seaVomitCount;
        public float StiffSeconds => _stiffSeconds;

        public float HungerDebuffBelow => _hungerDebuffBelow;
        public float HungryStaminaRegen => _hungryStaminaRegen;
        public float ThirstDebuffBelow => _thirstDebuffBelow;
        public float ThirstBlurMax => _thirstBlurMax;
        public float TemperatureSpeed => _temperatureSpeed;
        public float FuelCanSpeed => _fuelCanSpeed;
        public float MinSpeed => _minSpeed;

        public float RespawnHunger => _respawnHunger;
        public float RespawnThirst => _respawnThirst;

        public float RestIllness(RestPose pose) => ByPose(pose, _restIllness);
        public float RestHealthRegen(RestPose pose) => ByPose(pose, _restHealthRegen);
        public float RestStaminaRegen(RestPose pose) => ByPose(pose, _restStaminaRegen);

        private static float ByPose(RestPose pose, Vector2 sitLie) => pose == RestPose.Sit ? sitLie.x : pose == RestPose.Lie ? sitLie.y : 1;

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
