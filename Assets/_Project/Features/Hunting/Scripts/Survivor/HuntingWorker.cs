using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 사냥 생존자가 건설·나무 베기·재료 줍기를 하게 하는 작업자. 생존자 오브젝트(IslandField의 Player)에 붙입니다.
    /// 망치·도끼 동작이 아직 없어서 동작 중에는 대상 쪽을 보고 멈춰 서기만 합니다.
    /// 사냥과 건설이 같은 키(E 줍기·손질·모닥불과 E 이어 짓기)를 쓰므로, 사냥이 그 키를 쓰려는 동안에는 IsBusy로 양보받습니다.
    /// 채집은 좌클릭이라, 조준(좌클릭 = 발사)이나 사냥감 줍기·손질 중에는 양보받습니다.
    /// </summary>
    public sealed class HuntingWorker : MonoBehaviour, IConstructionWorker, IGatherWorker, ICraftWorker, IEater, IHeldItemUse
    {
        [SerializeField] private IslandField _field;
        // 재료를 줍는 동안 멈춰 있는 시간(초). 줍기 클립 길이(SurvivorMotion의 Gather)와 맞춘다.
        // 12-23: .8에서 줄이면서 이름을 바꿨다(씬에 저장된 예전 값이 남아 있어도 새 기본값을 쓰게).
        [SerializeField, Min(.1f)] private float _pickupSeconds = .6f;
        private bool _building;
        private bool _chopping;
        // 벌목·바위 캐기·코코넛 깨기 중 어느 동작으로 찍는지.
        private SurvivorMotion.Activity _strike = SurvivorMotion.Activity.Chop;
        // 삽으로 땅 파는 중(12-10, ShovelDigger).
        private bool _digging;
        // 파는 동작(삽질·괭이질)과 한 번 동작(줍기·농사) 가운데 어느 것인지.
        private SurvivorMotion.Activity _dig = SurvivorMotion.Activity.Dig, _once = SurvivorMotion.Activity.Gather;
        internal bool HandsOnLadder => _field != null && (_field.HandsOnLadder || _field.RubbingSticks);
        internal bool IsPlayingChop => _field != null && _field.IsPlayingChop;
        /// <summary>돌칼·도끼·곡괭이·삽을 휘두르는 중. 손에 든 도구 모델이 휘두르는 손을 따라가게 한다.</summary>
        internal bool IsSwingingTool => _field != null && _field.SwingingTool;
        internal float ToolSlide => _field != null ? _field.ToolSlide : 0;
        /// <summary>휘두르는 도구가 지금 놓인 선(쥔 손 → 도구 끝). 이 선이 지나간 자리로 짐승을 맞힌다.</summary>
        internal void SetWeaponLine(Vector3 grip, Vector3 tip) => _field?.SetWeaponLine(grip, tip);
        internal bool TryGetShownTool(out ResourceType? shown)
        {
            shown = _field != null ? _field.ShownTool : null;
            return _field != null;
        }
        private bool _crafting;
        // 작업대 제작이면 서서 망치질(건설 클립), 맨손 제작·시설 설치면 바닥에서(제작 클립).
        private bool _atBench;
        private float _pickupUntil;
        // 작업을 시작할 때 대상 쪽으로 도는 목표 방향. 한 번에 홱 돌리면 순간이동한 것처럼 보여서 Update에서 천천히 돌린다.
        private Quaternion? _faceGoal;
        private const float FaceTurnSpeed = 540f;

        public Transform WorkerTransform => transform;
        private bool PickingUp => Time.time < _pickupUntil;
        // 출혈 치료 중이거나 기절해 있으면 건설하지 않습니다.
        bool IConstructionWorker.IsBusy => _chopping || _digging || _crafting || PickingUp || (_field != null && (_field.Rafting || _field.HandsBusy || _field.Treating || _field.IsFainted || _field.Dozing));
        bool IGatherWorker.IsBusy => _building || _chopping || _digging || _crafting || PickingUp || (_field != null && (_field.Rafting || _field.Aiming || _field.HandsBusy || _field.Treating || _field.IsFainted || _field.Dozing));

        // 제작은 다른 일을 하지 않을 때만 시작한다. 죽으면 끊긴다.
        bool ICraftWorker.IsBusy => _building || _chopping || _digging || _crafting || PickingUp || (_field != null && (_field.Rafting || _field.Aiming || _field.HandsBusy || _field.Treating || _field.Dozing));
        // 작업 스태미나(12-31): 찍기·파기는 한 번마다, 건설·철거는 하는 동안 쓴다.
        public bool Tired => _field != null && _field.WorkTired;
        void IGatherWorker.SpendStrike() => _field?.SpendWorkStrike();
        bool ICraftWorker.IsDown => _field != null && _field.IsFainted;

        // 먹기는 가방 창·퀵슬롯에서 부르고, 허기는 생존자(IslandField)가 관리한다.
        bool IEater.CanEat(ResourceType food, out string reason)
        {
            reason = _field == null ? "먹을 수 없어요" : _crafting ? "만드는 중이에요" : null;
            return reason == null && _field.CanEat(food, out reason);
        }

        void IEater.Eat(ResourceType food) => _field?.StartEating(food);

        // 들고 좌클릭(퀵슬롯): 모닥불에 넣기·붕대 치료·바닷물로 씻기·그릇으로 물 뜨기는 생존자(IslandField)가 한다.
        bool IHeldItemUse.CanUseHeld(ResourceType type, out string hint)
        {
            hint = null;
            return _field != null && !_crafting && _field.CanUseHeld(type, out hint);
        }

        bool IHeldItemUse.UseHeld(ResourceType type) => _field != null && !_crafting && _field.UseHeld(type);

        // 가방 창에서 바로 쓰기: 붕대·바닷물 치료는 좌클릭을 누르고 있지 않아도 끝까지 한다.
        bool IHeldItemUse.UseFromBag(ResourceType type) => _field != null && !_crafting && _field.UseFromBag(type);

        public void BeginCraft(Vector3 lookAt, bool atBench = false)
        {
            Face(lookAt);
            _crafting = true;
            _atBench = atBench;
            RefreshLock();
        }

        public void EndCraft()
        {
            _crafting = false;
            RefreshLock();
        }

        private void Awake()
        {
            if (_field == null) _field = FindFirstObjectByType<IslandField>();
            if (_field == null) Debug.LogError("[HuntingWorker] IslandField를 찾지 못했습니다.", this);
        }

        private void Update()
        {
            if (_field != null)
            {
                if (_building) _field.SpendSteadyWork(Time.deltaTime);
                // 찍는 사이사이에 스태미나가 차면 쓴 표가 나지 않는다.
                else if (_chopping || _digging) _field.HoldWorkStamina();
            }
            // 작업 중(이동 잠금)에만 돈다. 잠금이 풀리면 이동 코드가 몸 방향을 맡는다.
            if (_faceGoal.HasValue)
            {
                if (_field == null || !_field.MovementLocked) _faceGoal = null;
                else
                {
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, _faceGoal.Value, FaceTurnSpeed * Time.deltaTime);
                    if (Quaternion.Angle(transform.rotation, _faceGoal.Value) < .5f) _faceGoal = null;
                }
            }

            // 줍기가 끝나면 다시 움직일 수 있게 풉니다.
            if (_pickupUntil > 0f && !PickingUp)
            {
                _pickupUntil = 0f;
                RefreshLock();
            }
        }

        public void BeginConstruction(Vector3 lookAt)
        {
            Face(lookAt);
            _building = true;
            RefreshLock();
        }

        public void StopConstruction()
        {
            _building = false;
            RefreshLock();
        }

        public void BeginChop(Vector3 lookAt) => BeginStrike(SurvivorMotion.Activity.Chop, lookAt);

        public void BeginMine(Vector3 lookAt) => BeginStrike(SurvivorMotion.Activity.Mine, lookAt);

        public void BeginCrack(Vector3 lookAt) => BeginStrike(SurvivorMotion.Activity.Crack, lookAt);

        // 곡괭이질 한 바퀴(1.67초)는 도끼질(3.23초)의 절반쯤이라, 두 번 찍어야 하나가 떨어지게 해서 캐는 빠르기를 예전과 맞춘다.
        bool IGatherWorker.StrikesInPairs => _chopping && _strike == SurvivorMotion.Activity.Mine;

        private void BeginStrike(SurvivorMotion.Activity strike, Vector3 lookAt)
        {
            // 그 동작의 클립이 없으면 도끼질로 대신한다.
            _strike = _field != null && _field.HasMotion(strike) ? strike : SurvivorMotion.Activity.Chop;
            _chopping = true;
            RefreshLock();
            // 도구가 대상에 닿는 자리로 걸어가 그쪽을 본다.
            if (_field == null) Face(lookAt);
            else if (_strike == SurvivorMotion.Activity.Mine) _field.WalkToStrike(lookAt, SurvivorMotion.MinePoint);
            else if (_strike == SurvivorMotion.Activity.Crack) _field.WalkToStrike(lookAt, SurvivorMotion.CrackPoint);
            else _field.WalkToChop(lookAt);
        }

        int IGatherWorker.ChopStrikes => _field != null ? _field.ChopStrikes : -1;

        bool IGatherWorker.CanStrike(out string reason)
        {
            reason = null;
            return _field == null || _field.CanStrike(out reason);
        }

        void IGatherWorker.SpendStrike(bool light)
        {
            if (_field != null) _field.SpendStrike(light);
        }

        public void StopChop()
        {
            _chopping = false;
            RefreshLock();
        }

        // 삽질은 제자리에서 파는 땅 쪽만 본다(벌목처럼 걸어가 자리를 맞추지 않음: 파는 자리가 원래 몸 앞이라).
        public void BeginDig(Vector3 lookAt) => BeginDig(SurvivorMotion.Activity.Dig, lookAt);

        public void BeginTill(Vector3 lookAt) => BeginDig(SurvivorMotion.Activity.Till, lookAt);

        private void BeginDig(SurvivorMotion.Activity motion, Vector3 lookAt)
        {
            _dig = _field != null && _field.HasMotion(motion) ? motion : SurvivorMotion.Activity.Dig;
            Face(lookAt);
            _digging = true;
            RefreshLock();
        }

        public void StopDig()
        {
            _digging = false;
            RefreshLock();
        }

        public float PlayPickup(Vector3 lookAt)
        {
            PlayOnce(SurvivorMotion.Activity.Gather, _pickupSeconds, lookAt);
            return _pickupSeconds;
        }

        public float PlayFarm(FarmMotion motion, Vector3 lookAt)
        {
            var activity = motion switch
            {
                FarmMotion.Plant => SurvivorMotion.Activity.Plant,
                FarmMotion.Water => SurvivorMotion.Activity.WaterCrop,
                FarmMotion.Harvest => SurvivorMotion.Activity.Harvest,
                FarmMotion.Feed => SurvivorMotion.Activity.Feed,
                FarmMotion.Catch => SurvivorMotion.Activity.Lasso,
                _ => SurvivorMotion.Activity.Release,
            };
            // 클립이 없으면 줍기로 대신하고 바로 효과를 준다.
            if (_field == null || !_field.HasMotion(activity) || !SurvivorMotion.TryFarmTimes(activity, out float seconds, out float touch))
            {
                PlayPickup(lookAt);
                return 0f;
            }
            PlayOnce(activity, seconds, lookAt);
            return touch;
        }

        private void PlayOnce(SurvivorMotion.Activity activity, float seconds, Vector3 lookAt)
        {
            Face(lookAt);
            _once = activity;
            _pickupUntil = Time.time + seconds;
            RefreshLock();
        }

        private void Face(Vector3 lookAt)
        {
            Vector3 direction = Vector3.ProjectOnPlane(lookAt - transform.position, Vector3.up);
            if (direction.sqrMagnitude > .001f) _faceGoal = Quaternion.LookRotation(direction);
        }

        private void RefreshLock()
        {
            if (_field == null) return;
            _field.MovementLocked = _building || _chopping || _digging || _crafting || PickingUp;
            // 어떤 작업인지도 알려 생존자가 그 동작 클립을 튼다(벌목 > 삽질 > 건설 > 제작 > 채집).
            _field.WorkMotion = _chopping ? _strike : _digging ? _dig : _building ? SurvivorMotion.Activity.Build
                : _crafting ? (_atBench ? SurvivorMotion.Activity.Build : SurvivorMotion.Activity.Craft) : PickingUp ? _once : SurvivorMotion.Activity.None;
        }

        private void OnDisable()
        {
            _pickupUntil = 0f;
            _building = _chopping = _digging = _crafting = false;
            RefreshLock();
        }
    }
}
