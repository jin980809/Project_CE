using UnityEngine;

namespace ProjectCE.Features.Survival
{
    /// <summary>
    /// 생존 수치표(기능개발 목록 B-01). 체력·스태미나·포만감·수분·체온·병에 쓰는 숫자를 한곳에 모읍니다.
    /// 기획에서 수치가 바뀌면 코드 대신 이 에셋을 고칩니다. 나중에 서버가 수치표를 배포(D-05)할 때도 이 형식을 기준으로 맞춥니다.
    /// 에셋이 없으면 CreateDefault()가 아래 기본값으로 만든 것을 씁니다. 기본값은 지금까지 코드에 있던 값(임시)과 같습니다.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectCE/Survival/Survival Tuning", fileName = "SurvivalTuning")]
    public sealed class SurvivalTuning : ScriptableObject
    {
        [Header("체력")]
        [Tooltip("이 비율 이상이면 경상(지장 없음).")]
        [SerializeField, Range(0f, 1f)] private float _lightInjuryAbove = .75f;
        [Tooltip("이 비율 이상이면 중상(절뚝임), 아래면 위급(기어 다님).")]
        [SerializeField, Range(0f, 1f)] private float _seriousInjuryAbove = .5f;
        [Tooltip("맞은 뒤 연속으로 맞지 않는 시간(초).")]
        [SerializeField, Min(0f)] private float _invulnerableSeconds = 1;
        [Tooltip("이만큼 안 맞아야 자연 회복이 시작된다(초).")]
        [SerializeField, Min(0f)] private float _regenDelay = 10;
        [Tooltip("경상일 때 초당 회복량.")]
        [SerializeField, Min(0f)] private float _lightRegen = .5f;
        [Tooltip("중상을 치료한 뒤 초당 회복량.")]
        [SerializeField, Min(0f)] private float _treatedRegen = .5f;
        [Tooltip("위급인데 지혈하지 않았을 때 초당 출혈량.")]
        [SerializeField, Min(0f)] private float _bleedRate = .5f;
        [Tooltip("위급을 지혈한 뒤 초당 회복량.")]
        [SerializeField, Min(0f)] private float _criticalRegen = .25f;
        [Tooltip("쓰러진 화면을 보여 주는 시간(초). 그 뒤 다시 깨어난다.")]
        [SerializeField, Min(0f)] private float _deathSeconds = 4;

        [Header("스태미나")]
        [Tooltip("달릴 때 초당 소모량.")]
        [SerializeField, Min(0f)] private float _runCost = 10;
        [Tooltip("초당 회복량.")]
        [SerializeField, Min(0f)] private float _staminaRegen = 15;
        [Tooltip("달리기를 멈추고 회복이 시작되기까지(초).")]
        [SerializeField, Min(0f)] private float _staminaRegenDelay = 1;
        [Tooltip("지친 뒤 이만큼 차야 다시 달릴 수 있다.")]
        [SerializeField, Min(0f)] private float _exhaustRecover = 30;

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

        [Header("체온 (°C)")]
        [SerializeField] private float _dayTarget = 36.8f;
        [SerializeField] private float _nightTarget = 35.2f;
        [Tooltip("타는 모닥불 곁의 목표 체온.")]
        [SerializeField] private float _fireTarget = 37f;
        [Tooltip("횃불을 들면 목표 체온에 더한다(모닥불 곁이면 없음).")]
        [SerializeField] private float _torchBonus = .6f;
        [Tooltip("낮에 그늘 없이 쉴 때 목표 체온.")]
        [SerializeField] private float _sunnyRestTarget = 37.8f;
        [Tooltip("밤에 따뜻하지 않은 곳에서 쉴 때 목표 체온.")]
        [SerializeField] private float _coldRestTarget = 34.8f;
        [Tooltip("목표 쪽으로 움직이는 속도(초당 °C).")]
        [SerializeField, Min(0f)] private float _temperatureRate = .01f;
        [SerializeField] private float _minTarget = 33, _maxTarget = 40;
        [Tooltip("정상(36.5)에서 이만큼 벗어나면 1·2·3단계, 마지막 값 이상이면 체력이 준다.")]
        [SerializeField] private float[] _temperatureStages = { 1, 1.5f, 2, 3 };
        [Tooltip("체온 마지막 단계에서 초당 체력 감소.")]
        [SerializeField, Min(0f)] private float _temperatureDamage = .25f;

        [Header("식중독")]
        [SerializeField, Min(0f)] private float _poisonSeconds = 180;
        [Tooltip("초당 체력 감소.")]
        [SerializeField, Min(0f)] private float _poisonDamage = .15f;
        [Tooltip("체력 회복 배율.")]
        [SerializeField, Range(0f, 1f)] private float _poisonRegenScale = .5f;
        [Tooltip("목표 체온에 더하는 값(°C).")]
        [SerializeField] private float _poisonFever = 1.2f;
        [Tooltip("최대 포만감에서 빼는 값.")]
        [SerializeField, Min(0f)] private float _poisonHungerCut = 20;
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
        [Tooltip("토한 뒤 창 안에서 또 마시면 쓰러져 있는 시간(초).")]
        [SerializeField, Min(0f)] private float _faintSeconds = 10;

        [Header("휴식 배율 (앉기 / 눕기)")]
        [Tooltip("병의 남은 시간이 줄어드는 배율.")]
        [SerializeField] private Vector2 _restIllness = new Vector2(2, 3);
        [Tooltip("체력 자연 회복 배율.")]
        [SerializeField] private Vector2 _restHealthRegen = new Vector2(1.5f, 2);
        [Tooltip("스태미나 회복 배율.")]
        [SerializeField] private Vector2 _restStaminaRegen = new Vector2(1.5f, 2);

        [Header("다시 깨어날 때")]
        [SerializeField, Min(0f)] private float _respawnHunger = 70;
        [SerializeField, Min(0f)] private float _respawnThirst = 70;

        public float LightInjuryAbove => _lightInjuryAbove;
        public float SeriousInjuryAbove => _seriousInjuryAbove;
        public float InvulnerableSeconds => _invulnerableSeconds;
        public float RegenDelay => _regenDelay;
        public float LightRegen => _lightRegen;
        public float TreatedRegen => _treatedRegen;
        public float BleedRate => _bleedRate;
        public float CriticalRegen => _criticalRegen;
        public float DeathSeconds => _deathSeconds;

        public float RunCost => _runCost;
        public float StaminaRegen => _staminaRegen;
        public float StaminaRegenDelay => _staminaRegenDelay;
        public float ExhaustRecover => _exhaustRecover;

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

        public float DayTarget => _dayTarget;
        public float NightTarget => _nightTarget;
        public float FireTarget => _fireTarget;
        public float TorchBonus => _torchBonus;
        public float SunnyRestTarget => _sunnyRestTarget;
        public float ColdRestTarget => _coldRestTarget;
        public float TemperatureRate => _temperatureRate;
        public float MinTarget => _minTarget;
        public float MaxTarget => _maxTarget;
        public float TemperatureDamage => _temperatureDamage;

        public float PoisonSeconds => _poisonSeconds;
        public float PoisonDamage => _poisonDamage;
        public float PoisonRegenScale => _poisonRegenScale;
        public float PoisonFever => _poisonFever;
        public float PoisonHungerCut => _poisonHungerCut;
        public float VomitEvery => _vomitEvery;
        public float VomitChance => _vomitChance;
        public float VomitThirst => _vomitThirst;
        public float VomitHunger => _vomitHunger;

        public float SeaWindow => _seaWindow;
        public int SeaVomitCount => _seaVomitCount;
        public float FaintSeconds => _faintSeconds;

        public float RespawnHunger => _respawnHunger;
        public float RespawnThirst => _respawnThirst;

        /// <summary>체온이 정상에서 벗어난 정도 → 0(정상), 1~3단계, 4(체력이 준다).</summary>
        public int TemperatureStage(float deviation)
        {
            int stage = 0;
            if (_temperatureStages == null) return stage;
            for (int i = 0; i < _temperatureStages.Length; i++)
                if (deviation >= _temperatureStages[i]) stage = i + 1;
            return stage;
        }

        /// <summary>단계 수(마지막 단계에서 체력이 준다).</summary>
        public int TemperatureStageCount => _temperatureStages != null ? _temperatureStages.Length : 0;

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
