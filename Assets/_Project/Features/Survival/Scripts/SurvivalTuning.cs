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
        [SerializeField, Min(0f)] private float _runCost = 2;
        [Tooltip("초당 회복량.")]
        [SerializeField, Min(0f)] private float _staminaRegen = 15;
        [Tooltip("달리기를 멈추고 회복이 시작되기까지(초).")]
        [SerializeField, Min(0f)] private float _staminaRegenDelay = 1;
        [Tooltip("지친 뒤 이만큼 차야 다시 달릴 수 있다.")]
        [SerializeField, Min(0f)] private float _exhaustRecover = 20;
        // 12-09에 조작 정리 동안 꺼 두었다가, 12-21 상태이상 체계(피로·허기·탈수가 스태미나를 막음)가 스태미나가 돌아야 동작해서 다시 켰다.
        [Tooltip("켜면 달리기·공격·수영·잠수·낚시대 던지기 등 모든 스태미나 소모를 막는다(테스트용).")]
        [SerializeField] private bool _staminaDrainOff;
        [Tooltip("점프 한 번에 쓰는 스태미나(12-21).")]
        [SerializeField, Min(0f)] private float _jumpStamina = 5;
        [Tooltip("활을 한 번 쏠 때 쓰는 스태미나(12-21).")]
        [SerializeField, Min(0f)] private float _bowStamina = 5;
        [Tooltip("근접 공격 한 번에 쓰는 스태미나(무기 공통, 12-21).")]
        [SerializeField, Min(0f)] private float _meleeStamina = 3;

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
        [Tooltip("골절일 때 이동속도 배율. 시트 4006이 비었을 때만 쓴다. 다른 감소 요인과 곱한다.")]
        [SerializeField, Range(0f, 1f)] private float _fractureSpeed = .6f;

        [Header("수영 · 잠수 · 익사")]
        [Tooltip("수면에서 헤엄쳐 움직일 때 초당 스태미나 소모(12-21: 3, 가득에서 약 33초). 수면에 가만히 떠 있으면 소모 없이 회복한다.")]
        [SerializeField, Min(0f)] private float _swimCost = 3;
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
        [SerializeField, Min(0f)] private float _runActivity = 3;
        [SerializeField, Min(0f)] private float _sitActivity = .7f;
        [SerializeField, Min(0f)] private float _lieActivity = .5f;

        [Header("체온 (°C) · 목표 체온 방식 (나머지는 시트 SurvivalStat 2003·GlobalConfig·DayPhase·Weather)")]
        [Tooltip("낮에 그늘 없이 쉴 때 목표 체온.")]
        [SerializeField] private float _sunnyRestTarget = 37.8f;
        [Tooltip("밤에 따뜻하지 않은 곳에서 쉬면 그때 목표 체온에 더한다.")]
        [SerializeField] private float _coldRestOffset = -.4f;
        [Tooltip("쉼터(지붕 + 벽 3면) 안에서 목표 체온에 더한다(°C). GDD 5-1, 시트에 없음.")]
        [SerializeField, Min(0f)] private float _shelterBonus = 1f;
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

        // 출혈·중독의 시간과 초당 양은 시트 StatusEffect에서 읽는다. 아래는 12-21 결정(상태이상 8종) 중 시트에 칸이 없는 값.

        [Header("상태이상 (12-21 결정, 상태이상·HUD 변경 전달)")]
        [Tooltip("중독이 지금 HP 끝에서부터 덮을 수 있는 최대 양. 초당 시트 HPLossPerSec씩 늘어나고, 풀리면 돌아온다.")]
        [SerializeField, Min(0f)] private float _poisonCoverMax = 30;
        // 12-21 변경: 허기·탈수는 60부터 세 단계(화면에 포만감·수분 게이지가 없어 20 아래에서만 걸리면 걷기로 12분 뒤에야 드러났다).
        // 시트에 단계 기준 열이 아직 없어 60·40은 코드 값. 3단계 기준(20)은 시트 SurvivalStat LowThreshold와 같은 값.
        [Tooltip("포만감·수분이 이 값 아래면 허기·탈수 1단계(최대 스태미나만 막음).")]
        [SerializeField, Min(0f)] private float _needStage1Below = 60;
        [Tooltip("포만감·수분이 이 값 아래면 2단계(최대 스태미나만 더 막음).")]
        [SerializeField, Min(0f)] private float _needStage2Below = 40;
        [Tooltip("포만감·수분이 이 값 아래면 3단계(스태미나 회복 감소·소모 증가가 붙고 HP 자연 회복이 멈춘다).")]
        [SerializeField, Min(0f)] private float _needDebuffBelow = 20;
        [Tooltip("허기 1·2·3단계에서 막는 최대 스태미나.")]
        [SerializeField, Min(0f)] private float _hungerBlock1 = 10;
        [SerializeField, Min(0f)] private float _hungerBlock2 = 20;
        [SerializeField, Min(0f)] private float _hungerBlock = 30;
        [Tooltip("허기 3단계: 스태미나 회복 배율.")]
        [SerializeField, Range(0f, 1f)] private float _hungryStaminaRegen = .6f;
        [Tooltip("탈수 1·2·3단계에서 막는 최대 스태미나.")]
        [SerializeField, Min(0f)] private float _thirstBlock1 = 5;
        [SerializeField, Min(0f)] private float _thirstBlock2 = 10;
        [SerializeField, Min(0f)] private float _thirstBlock = 20;
        [Tooltip("탈수 3단계: 스태미나 회복 배율.")]
        [SerializeField, Range(0f, 1f)] private float _thirstyStaminaRegen = .7f;
        [Tooltip("탈수 3단계: 스태미나 소모에 더하는 배율(0.4 = 1.4배). 겹치면 더한다.")]
        [SerializeField, Min(0f)] private float _thirstyStaminaCost = .4f;
        [Tooltip("저체온: 스태미나 회복 배율.")]
        [SerializeField, Range(0f, 1f)] private float _coldStaminaRegen = .4f;
        [Tooltip("고체온: 스태미나 소모에 더하는 배율(0.4 = 1.4배). 겹치면 더한다.")]
        [SerializeField, Min(0f)] private float _heatStaminaCost = .4f;
        [Tooltip("피로: 하루(낮+밤) 동안 안 자면 초당 이만큼 최대 스태미나를 막는다.")]
        [SerializeField, Min(0f)] private float _fatigueRate = .1f;
        [Tooltip("피로가 막는 최대 양.")]
        [SerializeField, Min(0f)] private float _fatigueMax = 30;
        [Tooltip("가득 쌓인 피로가 침대에 누워 다 풀리는 데 걸리는 시간(초). 중간에 일어나도 줄어든 만큼 남는다(12-23 사용자).")]
        [SerializeField, Min(1f)] private float _bedRecoverSeconds = 30;
        [Tooltip("피로·허기·탈수가 막는 양의 합은 최대 스태미나의 이 비율까지.")]
        [SerializeField, Range(0f, 1f)] private float _blockedMax = .9f;

        [Header("휴식 배율 (앉기 / 눕기). 병이 줄어드는 배율은 시트 StatusCure 4103·4104")]
        [Tooltip("체력 자연 회복 배율.")]
        [SerializeField] private Vector2 _restHealthRegen = new Vector2(1.5f, 2);
        [Tooltip("스태미나 회복 배율.")]
        [SerializeField] private Vector2 _restStaminaRegen = new Vector2(1.5f, 2);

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
        /// <summary>골절되는 낙하 높이(m). 시트 GlobalConfig FractureFallHeight(600 = 6m), 시트가 비면 에셋 값.</summary>
        public float FractureFallHeight => Hundredth(Tables.Config.FractureFallHeight) ?? _fractureFallHeight;
        public float FractureSeconds => _fractureSeconds;
        /// <summary>골절 이동속도 배율. 시트 StatusEffect 4006 MoveSpeedRate(4000 = 0.4, 12-21 "60% 감소"), 시트가 비면 에셋 값.</summary>
        public float FractureSpeed => Tables.StatusEffect.TryGet(4006, out var row) && row.MoveSpeedRate > 0 ? row.MoveSpeedRateValue / 100f : _fractureSpeed;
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
        /// <summary>물에서 나와 마르기까지(초). 시트 GlobalConfig WetDuration.</summary>
        public float WetSeconds => Hundredth(Tables.Config.WetDuration) ?? _wetSeconds;
        /// <summary>불 곁에서 마르는 배율. 시트에는 불 곁에서 다 마르는 시간(WetDryNearFire)으로 적혀 있어 나눠서 구한다.</summary>
        public float FireDryScale => Tables.Config.WetDryNearFire is int near && near > 0 ? Mathf.Max(1f, WetSeconds / (near / 100f)) : _fireDryScale;
        public float SunnyRestTarget => _sunnyRestTarget;
        public float ColdRestOffset => _coldRestOffset;
        public float WarmPerSecond => (BodyTemp.WarmPerMinValue ?? 0) / 60f;
        /// <summary>저체온일 때 데워지는 빠르기의 배율(12-18 사용자 "저체온에서 회복되는 시간 빠르게"). 시트에 없는 값이라 코드에 둔다.</summary>
        public const float HypothermiaWarmScale = 2f;
        public float HypothermiaWarmPerSecond => WarmPerSecond * HypothermiaWarmScale;
        public float CoolPerSecond => (BodyTemp.ChangePerMinValue ?? 0) / 60f;
        public float ShelterBonus => _shelterBonus;
        public float MinTarget => _minTarget;
        public float MaxTarget => _maxTarget;
        public float HypothermiaAt => Hundredth(BodyTemp.LowThreshold) ?? float.NegativeInfinity;
        public float HyperthermiaAt => Hundredth(BodyTemp.HighThreshold) ?? float.PositiveInfinity;
        public float HypothermiaDamageDelay => BodyTemp.HPLossDelaySeconds ?? 0;
        public float HypothermiaDamagePerDegree => BodyTemp.LowTempHPLossPerDegreeValue ?? 0;
        /// <summary>
        /// 저체온으로 1초에 잃는 체력의 최대(12-22 사용자). 밤에 물속이면 목표 체온이 30도까지 내려가 1초에 3.3씩 줄어
        /// 가득 찬 체력도 30초 만에 바닥났다. 시트에 없는 값이라 코드에 둔다.
        /// </summary>
        public const float HypothermiaDamageMax = 1f;
        public float HyperthermiaDamageDelay => _hyperthermiaDamageDelay;
        /// <summary>고체온 초당 체력 감소. 시트 체온 줄의 HPLossPerSec(저체온은 LowTempHPLossPerDegree로 따로 계산).</summary>
        public float HyperthermiaDamage => BodyTemp.HPLossPerSecValue ?? 0;
        /// <summary>고체온 한 번에 잃는 체력의 최대(GlobalConfig HeatMaxHPBlock, 4000 = 40). 저체온은 잃는 양에는 상한이 없고 1초에 잃는 양만 <see cref="HypothermiaDamageMax"/>까지다.</summary>
        public float HyperthermiaDamageMax => Hundredth(Tables.Config.HeatMaxHPBlock) ?? float.PositiveInfinity;

        // ── 시트 StatusEffect (4001 출혈 · 4002 중독 · 4006 골절) ──
        // 12-21 결정으로 식중독(4003)은 중독으로 합쳐지고 구토(4004)·경직(4005)은 없어져 읽지 않는다.
        private static StatusEffectRow Bleed => Tables.StatusEffect[4001];
        private static StatusEffectRow Poison => Tables.StatusEffect[4002];

        public float BleedSeconds => Bleed.DurationSeconds;
        public float BleedDamage => Bleed.HPLossPerSecValue;

        public float VenomSeconds => Poison.DurationSeconds;
        /// <summary>중독이 HP를 덮는 빠르기(초당). 시트 HPLossPerSec를 그대로 쓴다(0.3 × 90초 ≈ 최대 30).</summary>
        public float VenomCoverRate => Poison.HPLossPerSecValue;
        public float PoisonCoverMax => _poisonCoverMax;

        public float JumpStamina => _jumpStamina;
        public float BowStamina => _bowStamina;
        public float MeleeStamina => _meleeStamina;

        public float NeedDebuffBelow => _needDebuffBelow;
        public float NeedStage1Below => _needStage1Below;
        public float NeedStage2Below => _needStage2Below;
        /// <summary>허기 단계(1~3)에서 막는 최대 스태미나. 0단계는 0.</summary>
        public float HungerBlockAt(int stage) => stage >= 3 ? _hungerBlock : stage == 2 ? _hungerBlock2 : stage == 1 ? _hungerBlock1 : 0;
        /// <summary>탈수 단계(1~3)에서 막는 최대 스태미나. 0단계는 0.</summary>
        public float ThirstBlockAt(int stage) => stage >= 3 ? _thirstBlock : stage == 2 ? _thirstBlock2 : stage == 1 ? _thirstBlock1 : 0;
        public float HungryStaminaRegen => _hungryStaminaRegen;
        public float ThirstyStaminaRegen => _thirstyStaminaRegen;
        public float ThirstyStaminaCost => _thirstyStaminaCost;
        public float ColdStaminaRegen => _coldStaminaRegen;
        public float HeatStaminaCost => _heatStaminaCost;
        public float FatigueRate => _fatigueRate;
        public float FatigueMax => _fatigueMax;
        public float BedRecoverSeconds => _bedRecoverSeconds;
        public float BlockedMax => _blockedMax;

        /// <summary>소금물(바닷물)로 씻으면 출혈 남은 시간에 곱하는 값(시트 StatusCure 4102, 5000 = 0.5).</summary>
        public float SeaWashRemain => Tables.StatusCure[4102].ValueValue / 100f;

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
