using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Dock
{
    /// <summary>
    /// 선착장에서 내 캐릭터를 움직인다: 걷기·달리기·점프·헤엄, 섬과 같은 3인칭 카메라.
    ///
    /// 섬의 IslandField를 쓰지 않는 이유: 이동이 사냥·생존·건설과 한 덩어리라 섬이 없으면 켜지지 않는다.
    /// 대기맵에는 생존 수치도 피해도 없으므로 이동만 작게 따로 둔다. 모델·동작·카메라·키는 섬 것을 그대로 쓴다.
    /// 속도·점프·몸 크기는 IslandField와 같은 값이다. 섬 쪽을 바꾸면 여기도 맞춘다.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed partial class DockWalker : MonoBehaviour
    {
        private const float WalkSpeed = 2.6f, RunSpeed = 5.6f, TurnSpeed = 720f;
        private const float JumpHeight = 1f, JumpGravity = 16f, MaxFallSpeed = 18f, StickDown = 2f, LandSoftSpeed = 2.5f;
        private const float BodyHeight = 1.7f, BodyRadius = .3f, BodySkin = .04f, StepHeight = .42f, SlopeLimit = 50f;
        // 헤엄: 물 깊이가 Enter를 넘으면 시작하고 Exit보다 얕아지면 걷는다(경계에서 번갈아 바뀌지 않게 차이를 둔다).
        private const float SwimEnterDepth = 1.25f, SwimExitDepth = .95f, SwimSpeed = 2.2f, SurfaceSwimDepth = 1.08f;
        private const float DiveSpeed = 1.4f, FloatSpeed = .35f, RiseSpeed = 1.6f, SurfaceReturnSpeed = 3f, FloorClearance = .15f;
        // 이보다 아래로 떨어지면(땅 밖으로 빠짐) 입장 위치로 되돌린다.
        private const float LostDepth = 15f;

        [SerializeField] private DockSite _site;
        [SerializeField] private Camera _view;

        private CharacterController _body;
        private BodyContact _contact;
        private DockAvatar _avatar;
        private CharacterLook _look;
        private SurvivorMotion _motion;
        private FollowCamera _camera;
        private bool _cursorLocked, _grounded, _sliding, _swimming, _running;
        private float _liftSpeed, _swimDepth, _blend, _runBlend, _swimDrive;
        private float? _jumpBase;

        private int _seat = -1;

        /// <summary>자리를 받아 걷기 시작했는지.</summary>
        public bool Begun => _camera != null;

        /// <summary>설 자리 번호를 정한다. 대기실에서는 이걸 받아야 캐릭터가 나타난다(먼저 서면 모두 1번 자리에 겹쳤다가 튄다).</summary>
        public void Place(int seat)
        {
            if (_seat < 0) _seat = seat;
        }

        /// <summary>내 자리와 동작. 다른 PC에 이대로 보인다.</summary>
        public DockPose Pose => new DockPose(transform.position, transform.eulerAngles.y,
            DockAvatar.Pack(BodyMotion, Airborne && !Climbing), Flags);

        /// <summary>받은 사다리 연습 도장과 손에 든 것(DockPractice의 비트). DockPractice가 채운다.</summary>
        public byte Flags { get; set; }

        private SurvivorMotion.Activity BodyMotion => _swimming ? SurvivorMotion.Activity.Swim : Climbing ? LadderMotion : BenchMotion;

        /// <summary>옷을 갈아입는다. 켜지기 전에 불러도 된다.</summary>
        public void Wear(CharacterLook look)
        {
            _look = look;
            if (_avatar != null) _avatar.Wear(look);
        }

        private bool Airborne => !_grounded && !_swimming;

        // ---- 사다리 연습(DockPractice)이 읽는 것 ----

        public bool Grounded => _grounded;
        public bool Swimming => _swimming;

        /// <summary>지금 키와 마우스가 캐릭터를 움직이는 중인지(메뉴가 열려 있지 않음).</summary>
        public bool Controlled => _cursorLocked && Application.isFocused;

        /// <summary>[E]로 잡을 수 있게 가까이 있는 사다리. 없으면 null.</summary>
        public FieldLadder NearLadder => _nearLadder;

        /// <summary>사다리를 세울 자리가 화면에 다 들어오게 카메라를 물린다. 둘 다 null이면 평소대로.</summary>
        public void Frame(float? tall, (Vector3 edge, float depth)? drop)
        {
            if (_camera == null) return;
            _camera.TallView = tall;
            _camera.DropView = drop;
        }

        private void Awake()
        {
            // 섬(IslandField)과 같이, 사다리 자리를 재는 레이에 내 몸이 걸리지 않게 한다. 레이어 2 = Ignore Raycast.
            gameObject.layer = 2;
            _body = GetComponent<CharacterController>();
            _body.height = BodyHeight;
            _body.radius = BodyRadius;
            _body.skinWidth = BodySkin;
            _body.center = Vector3.up * (BodyHeight * .5f + BodySkin);
            _body.stepOffset = StepHeight;
            _body.slopeLimit = SlopeLimit;
            _body.minMoveDistance = 0f;
            _contact = gameObject.AddComponent<BodyContact>();
        }

        private void Start()
        {
            if (_site == null || _view == null)
            {
                Debug.LogError("[Dock] DockSite나 카메라가 연결되지 않았습니다. 메뉴 ProjectCE/Dock/Build Dock Scene을 다시 실행하세요.", this);
                enabled = false;
            }
        }

        private void Begin()
        {
            ToSpawn();
            _avatar = DockAvatar.Create(gameObject, _look);
            _motion = _avatar.Motion;
            _camera = new FollowCamera(_view, transform, new HuntWorld(1 << WorldLayers.Ground, 1 << WorldLayers.Obstacle));
            _camera.StartThird(transform.eulerAngles.y);
            _camera.Follow(1f, 0f, 0f, transform.forward);
            LockCursor(true);
        }

        private void OnEnable() => DockFloater.People.Add(transform);

        private void OnDisable()
        {
            DockFloater.People.Remove(transform);
            LockCursor(false);
        }

        private void OnDestroy()
        {
            _camera?.Dispose();
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f);
            if (dt <= 0f) return;
            if (!Begun)
            {
                if (DockLobby.Room != null && _seat < 0) return;
                Begin();
            }

            TickCursor();
            bool control = _cursorLocked && Application.isFocused;
            _camera.Turn(false, dt, control);

            var before = transform.position;
            var keys = control ? HuntInput.Move : Vector2.zero;
            var input = Vector3.ClampMagnitude(new Vector3(keys.x, 0f, keys.y), 1f);
            if (TickBench(control, dt) || TickLadder(control, dt)) input = Vector3.zero;
            else
            {
                UpdateSwimming();
                Walk(input, control, dt);
                if (_swimming) Swim(control, dt);
                else Fall(control, dt);
            }

            if (transform.position.y < _site.SeaLevel - LostDepth) ToSpawn();
            Animate(transform.position - before, input, control, dt);
        }

        private void LateUpdate()
        {
            if (_camera == null) return;
            _camera.JumpBase = _jumpBase;
            _camera.Follow(1f - Mathf.Exp(-6f * Time.deltaTime), 0f, 0f, transform.forward);
            LookAtClothes();
        }

        private float _dressing;

        // 옷을 고르는 동안: 몸을 카메라 쪽으로 돌리고 다가가서 앞모습을 화면 왼쪽에 둔다(오른쪽에는 옷 고르기 창이 뜬다).
        private void LookAtClothes()
        {
            bool open = DockLobby.Room != null && DockLobby.Room.WardrobeOpen;
            _dressing = Mathf.MoveTowards(_dressing, open ? 1f : 0f, Time.deltaTime * 3f);
            if (_dressing <= 0f) return;
            var view = _view.transform;
            var chest = transform.position + Vector3.up * 1f;
            var away = view.position - chest;
            var flat = new Vector3(away.x, 0f, away.z);
            if (open && !Climbing && flat.sqrMagnitude > .01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(flat), TurnSpeed * .5f * Time.deltaTime);
            // 카메라는 몸 쪽으로만 옮긴다. 이미 비어 있는 길이라 벽에 박히지 않는다.
            float near = Mathf.Min(away.magnitude, 2.6f), t = Mathf.SmoothStep(0f, 1f, _dressing);
            var turn = Quaternion.LookRotation(-away);
            var position = chest + away.normalized * near;
            view.SetPositionAndRotation(Vector3.Lerp(view.position, position, t), Quaternion.Slerp(view.rotation, turn * Quaternion.Euler(0f, 18f, 0f), t));
        }

        // 안내 모양과 자리는 섬(IslandField.DrawHints)과 같다: E는 사다리 옆에 동그랗게, 오르는 중 조작은 아래 알약으로.
        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || GameUi.Covered || DockLobby.WindowOpen || DockLobby.Room is { MenuOpen: true }) return;
            if (Climbing)
            {
                if (_step == LadderStep.Hold) GameUi.Prompt(new Vector2(Screen.width * .5f, Screen.height * .72f + 16f * Mathf.Max(1f, Screen.height / 720f)), ClimbHint);
                return;
            }

            if (DrawBenchHint() || _nearLadder == null) return;
            string label = _nearTop ? "사다리 내려가기" : "사다리 타기";
            // 사다리가 화면 밖(카메라 뒤)이면 내 어깨 옆에 띄운다.
            if (!GameUi.WorldKey(_nearLadder.transform, "E", false, label)) GameUi.WorldKey(transform.position + Vector3.up * 1.2f, "E", false, label);
        }

        // Esc로 커서를 풀고, 화면을 누르면 다시 잠근다.
        private void TickCursor()
        {
            // 대기실일 때는 메뉴가 열렸는지에 따른다(Esc는 OutgameDock이 받는다).
            if (DockLobby.Room != null)
            {
                LockCursor(!DockLobby.Room.MenuOpen && !DockLobby.WindowOpen);
                return;
            }

            if (DockLobby.WindowOpen)
            {
                LockCursor(false);
                if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) DockLobby.WindowOpen = false;
                return;
            }

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) LockCursor(false);
            else if (!_cursorLocked && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) LockCursor(true);
        }

        private void LockCursor(bool locked)
        {
            if (locked == _cursorLocked) return;
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void ToSpawn()
        {
            var spawn = _site.Spawn(Mathf.Max(0, _seat));
            if (spawn == null) return;
            _ladder = null;
            _seatSlot = -1;
            _swimming = false;
            Teleport(spawn.position, Quaternion.Euler(0f, spawn.eulerAngles.y, 0f));
        }

        // 부두 위처럼 물 위에 서 있으면 아래가 깊어도 헤엄치지 않는다. 발이 물속으로 들어가야 시작한다.
        private void UpdateSwimming()
        {
            float depth = _site.WaterDepth(transform.position);
            float feet = _site.SeaLevel - transform.position.y;
            bool swim = _swimming ? depth > SwimExitDepth && feet > 0f : depth > SwimEnterDepth && feet >= SurfaceSwimDepth;
            if (swim && !_swimming)
            {
                _swimDepth = feet;
                _liftSpeed = 0f;
                _jumpBase = null;
                _grounded = _sliding = false;
            }

            _swimming = swim;
        }

        // 몸을 가려는 쪽으로 돌린 뒤 몸 앞쪽으로만 간다(섬의 3인칭 이동과 같다).
        private void Walk(Vector3 input, bool control, float dt)
        {
            bool moving = input.sqrMagnitude > .01f;
            _running = moving && !_swimming && control && HuntInput.Run;
            if (!moving) return;
            var direction = Quaternion.Euler(0f, _camera.Yaw, 0f) * input;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), dt * TurnSpeed);
            var forward = transform.forward;
            float speed = _swimming ? SwimSpeed : _running ? RunSpeed : WalkSpeed;
            // 턱 넘기는 땅과 물가에서만. 공중에서 켜 두면 점프 끝에 높은 턱으로 순간이동하듯 올라선다.
            _body.stepOffset = Airborne ? 0f : StepHeight;
            _body.Move(forward * (direction.magnitude * Mathf.Clamp01(Vector3.Dot(forward, direction.normalized)) * speed * dt));
        }

        private void Fall(bool control, float dt)
        {
            float down = 0f;
            if (_grounded && control && HuntInput.JumpPressed)
            {
                _liftSpeed = Mathf.Sqrt(2f * JumpGravity * JumpHeight);
                _jumpBase = transform.position.y;
            }
            else if (_grounded && _liftSpeed <= 0f)
            {
                // 내리막에서 떠오르지 않게, 이번 프레임에 간 만큼 내려갈 수 있는 높이까지 눌러 붙인다.
                _liftSpeed = 0f;
                down = StickDown * dt + (_running ? RunSpeed : WalkSpeed) * dt * Mathf.Tan(SlopeLimit * Mathf.Deg2Rad);
            }
            else _liftSpeed = Mathf.Max(-MaxFallSpeed, _liftSpeed - JumpGravity * dt);

            var motion = Vector3.up * (_liftSpeed * dt - down);
            // 서 있을 수 없는 가파른 면에서는 면을 따라 미끄러져 내린다.
            if (_sliding && _liftSpeed < 0f)
                motion = Vector3.ProjectOnPlane(Vector3.down, _contact.GroundNormal).normalized * (-_liftSpeed * dt) + Vector3.down * (StickDown * dt);

            float from = transform.position.y;
            _contact.Clear();
            bool below = (_body.Move(motion) & CollisionFlags.Below) != 0;
            _sliding = below && _liftSpeed <= 0f && _contact.HasGround && _contact.GroundNormal.y < Mathf.Cos(SlopeLimit * Mathf.Deg2Rad);
            _grounded = below && !_sliding && _liftSpeed <= 0f;
            if (_grounded)
            {
                if (_liftSpeed < -LandSoftSpeed) _motion?.Land(-_liftSpeed);
                _liftSpeed = 0f;
                _jumpBase = null;
            }

            // 머리가 막히면 오르던 속도를 버린다(벽에 스치기만 한 것은 막힌 것으로 치지 않는다).
            if (_liftSpeed > 0f && transform.position.y - from < motion.y * .3f) _liftSpeed = 0f;
        }

        private void Swim(bool control, float dt)
        {
            float floor = Mathf.Max(0f, _site.WaterDepth(transform.position) - FloorClearance);
            bool dive = control && HuntInput.DiveHeld;
            if (dive) _swimDepth += DiveSpeed * dt;
            else _swimDepth -= (control && HuntInput.SwimUpHeld ? RiseSpeed : FloatSpeed) * dt;
            _swimDepth = Mathf.Clamp(_swimDepth, Mathf.Min(SurfaceSwimDepth, floor), floor);
            float offset = _site.SeaLevel - _swimDepth - transform.position.y;
            _body.Move(Vector3.up * Mathf.Clamp(offset, -SurfaceReturnSpeed * dt, SurfaceReturnSpeed * dt));
        }

        private void Animate(Vector3 travel, Vector3 input, bool control, float dt)
        {
            if (_motion == null) return;
            travel.y = 0f;
            bool walking = input.sqrMagnitude > .01f && travel.sqrMagnitude > 1e-8f;
            _blend = Mathf.MoveTowards(_blend, walking && !_swimming ? 1f : 0f, dt * 8f);
            _runBlend = Mathf.MoveTowards(_runBlend, walking && _running ? 1f : 0f, dt * 6f);
            _swimDrive = Mathf.MoveTowards(_swimDrive, _swimming ? Mathf.Clamp01(travel.magnitude / (SwimSpeed * dt)) : 0f, dt * 3f);
            _motion.Want = BodyMotion;
            _motion.ActivityRate = _swimming ? Mathf.Lerp(.6f, 1f, _swimDrive) : 1f;
            _motion.SwimDrive = _swimDrive;
            _motion.SwimVertical = !_swimming || !control ? 0f : HuntInput.DiveHeld ? -1f : HuntInput.SwimUpHeld ? 1f : 0f;
            if (Climbing) _motion.SetLadder(_ladder, transform.position, dt);
            _motion.Tick(dt, transform.InverseTransformDirection(travel), _blend, _runBlend, Airborne);
            _avatar.Hold((Flags & DockPractice.HeldLadder) != 0 && !Climbing && !_swimming);
        }
    }
}
