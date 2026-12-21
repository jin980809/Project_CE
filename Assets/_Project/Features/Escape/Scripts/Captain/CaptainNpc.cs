using ProjectCE.Core;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 비행기 옆 물가에 서 있는 기장(N01). <see cref="EscapeWorld"/>가 섬 생성의 기장 자리에 모델을 놓고 붙인다.
    /// 연료를 받으면(누가 붓든 모든 PC에서) 새 개수를, 빈손으로 말을 걸면 지금 개수를 말풍선으로 알려 준다.
    /// 엔딩(12-10): 첫 연료통을 받으면 부러진 날개 쪽으로 걸어가 고치는 동작을 하고, 수리가 끝나면(통 2개) 제자리로 돌아온다.
    /// 어디에 있을지는 수리 단계(<see cref="EscapeFuel.Stage"/>)로 정하므로 PC마다 따로 움직여도 같은 곳에 간다.
    /// 애니메이션: 기장 모델의 IDLE, 생존자용으로 변환한 걷기·건설(망치질) 클립을 PlayableGraph로 섞는다(모두 휴머노이드).
    /// </summary>
    public sealed class CaptainNpc : MonoBehaviour, IMovingSurface
    {
        private const float TurnSpeed = 240f;
        private const float ArriveDistance = .15f;
        private const float BlendSeconds = .25f;
        // 날개 끝에서 이만큼 떨어져 선다(m).
        private const float WingStandOff = 1f;
        private const string ClipRoot = "Player/Animations/505 Survival Mocap - UE5/IP/";
        private const string WalkClip = ClipRoot + "Locomotion/Normal/Standing/IP_Walk_Front_Loop";
        private const string RepairClip = ClipRoot + "Build/IP_Build_Standing_Loop";
        private const string IdleFallback = ClipRoot + "Idle/IP_idle_normal";
        // 걷기 클립 한 바퀴에 생존자가 나아가는 거리(m, SurvivorMotion의 ClipTravel 값). 기장은 생존자 키에 맞춰 키웠으므로 같게 본다.
        private const float WalkClipTravel = 3.67f;

        private enum Mode { Home, ToWing, Repair, ToHome }
        private enum Pose { Idle, Walk, Repair }

        public static CaptainNpc Current { get; private set; }

        private SpeechBubble _bubble;
        private float _faceYaw;
        private float _nextCarrierCheck;

        private Mode _mode = Mode.Home;
        private Vector3 _home;
        private float _homeYaw;
        private bool _hasWingStand;
        private Vector3 _wingStand;
        private Vector3 _wing;
        private float _talkUntil;

        private PlayableGraph _graph;
        private AnimationMixerPlayable _mixer;
        private readonly float[] _weights = { 1f, 0f, 0f };

        private static EscapeTuning T => EscapeTuning.Current;

        private void Awake()
        {
            Current = this;
            _home = transform.position;
            _homeYaw = _faceYaw = transform.eulerAngles.y;
            _bubble = gameObject.AddComponent<SpeechBubble>();
            // 걸어서 몸을 통과하지 않게, 동물·카메라가 장애물로 보게 둔다.
            if (GetComponent<Collider>() == null)
            {
                // 모델을 생존자 키에 맞춰 키웠으므로 지금 키(세계)를 자기 크기 단위로 바꿔 넣는다.
                float scale = Mathf.Max(.0001f, transform.lossyScale.y);
                float height = 0f;
                foreach (var r in GetComponentsInChildren<Renderer>())
                    height = Mathf.Max(height, r.bounds.max.y - transform.position.y);
                if (height < .3f) height = 1.8f;
                var body = gameObject.AddComponent<CapsuleCollider>();
                body.height = height / scale;
                body.center = new Vector3(0f, body.height * .5f, 0f);
                body.radius = .3f / scale;
            }
            gameObject.layer = WorldLayers.Obstacle;
            BuildGraph();
            EscapeFuel.Poured += OnPoured;
        }

        private void OnDestroy()
        {
            EscapeFuel.Poured -= OnPoured;
            if (_graph.IsValid()) _graph.Destroy();
            if (Current == this) Current = null;
        }

        private void Update()
        {
            // 내 생존자가 섬보다 늦게 생기는 씬도 있어 아직 없으면 가끔 다시 붙인다.
            if (FuelCarrier.Local == null && Time.time >= _nextCarrierCheck)
            {
                _nextCarrierCheck = Time.time + 1f;
                EscapeWorld.AttachCarrier();
            }
            UpdateMode();
            Pose pose = Move();
            float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y, _faceYaw, TurnSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            Animate(pose);
        }

        /// <summary>제자리에 서 있음(걷거나 고치는 중이 아님). 떠나기 선택지는 이때만 연다.</summary>
        public bool AtHome => _mode == Mode.Home;

        public bool InRange(Vector3 position)
        {
            var d = position - transform.position;
            float dy = d.y;
            d.y = 0f;
            float range = T.CaptainRange;
            return d.sqrMagnitude <= range * range && Mathf.Abs(dy) < 2f;
        }

        public void FaceTowards(Vector3 position)
        {
            var d = position - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > .01f) _faceYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            // 고치는 중이면 잠깐 돌아봤다가 다시 날개를 본다.
            _talkUntil = Time.time + T.BubbleSeconds * .5f;
        }

        /// <summary>빈손으로 말을 걸었을 때: 지금 얼마나 찼는지.</summary>
        public void SayStatus()
        {
            int cans = EscapeFuel.CansPoured;
            string line;
            if (EscapeFuel.Ready) line = T.StatusReadyLine;
            else if (cans <= 0) line = T.StatusEmptyLine;
            else if (EscapeFuel.Stage == PlaneStage.Repairing) line = T.StatusRepairingLine;
            else line = T.StatusLine;
            Say(T.Format(line, cans));
        }

        /// <summary>비행기를 고쳤지만 방장이 아닌 사람이 말을 걸었을 때.</summary>
        public void SayWaitForHost() => Say(T.Format(EscapeFuel.Ready ? T.StatusReadyLine : T.StatusWaitHostLine, EscapeFuel.CansPoured));

        public void SayFull() => Say(T.Format(T.FullLine, EscapeFuel.CansPoured));

        private void OnPoured(FuelCan can, float liters, int slot)
        {
            int cans = EscapeFuel.CansPoured;
            string line;
            // 세지 않는 통은 개수가 그대로라, 아래로 내려가면 이미 한 말(수리 시작 등)을 또 한다.
            if (can != null && !can.Counts) line = T.TraceLine;
            else if (EscapeFuel.Ready) line = T.PourReadyLine;
            else if (cans == T.RepairStartCans) line = T.RepairStartLine;
            else if (cans == T.RepairedCans) line = T.RepairedLine;
            else line = T.PourLine;
            Say(T.Format(line, cans));
        }

        private void Say(string text) => _bubble.Show(text, T.BubbleSeconds, T.BubbleDistance);

        // ---- 날개 고치러 가기 ----

        private void UpdateMode()
        {
            bool repairing = EscapeFuel.Stage == PlaneStage.Repairing && FindWingStand();
            switch (_mode)
            {
                case Mode.Home:
                case Mode.ToHome:
                    if (repairing) _mode = Mode.ToWing;
                    break;
                case Mode.ToWing:
                case Mode.Repair:
                    if (!repairing) _mode = Mode.ToHome;
                    break;
            }
        }

        private Pose Move()
        {
            switch (_mode)
            {
                case Mode.ToWing:
                    if (WalkTo(_wingStand)) _mode = Mode.Repair;
                    return Pose.Walk;
                case Mode.ToHome:
                    if (WalkTo(_home))
                    {
                        _mode = Mode.Home;
                        _faceYaw = _homeYaw;
                    }
                    return Pose.Walk;
                case Mode.Repair:
                    if (Time.time >= _talkUntil) Face(_wing);
                    return Pose.Repair;
                default:
                    return Pose.Idle;
            }
        }

        // 수평으로 target까지 걷고 발은 땅(물속이면 바닥)에 붙인다. 다 왔으면 true.
        private bool WalkTo(Vector3 target)
        {
            var position = transform.position;
            var d = target - position;
            d.y = 0f;
            float distance = d.magnitude;
            if (distance <= ArriveDistance)
            {
                transform.position = new Vector3(target.x, GroundY(target, position.y), target.z);
                return true;
            }
            var step = d / distance * Mathf.Min(distance, T.CaptainWalkSpeed * Time.deltaTime);
            var next = position + step;
            next.y = GroundY(next, position.y);
            transform.position = next;
            _faceYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            return false;
        }

        private void Face(Vector3 position)
        {
            var d = position - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > .01f) _faceYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        private static float GroundY(Vector3 at, float fallback)
        {
            return Physics.Raycast(new Vector3(at.x, fallback + 3f, at.z), Vector3.down, out var hit, 10f, 1 << WorldLayers.Ground, QueryTriggerInteraction.Ignore)
                ? hit.point.y : fallback;
        }

        // 제자리에서 날개 쪽으로 걸어가되, 날개 앞 1m 또는 물이 너무 깊어지기 직전에서 멈출 자리. 한 번만 정한다.
        private bool FindWingStand()
        {
            if (_hasWingStand) return true;
            var plane = EscapePlane.Current;
            if (plane == null || !plane.TryGetWing(out _wing)) return false;
            var water = FindWater();
            var flat = _wing - _home;
            flat.y = 0f;
            float length = flat.magnitude - WingStandOff;
            var dir = flat.sqrMagnitude > .0001f ? flat.normalized : Vector3.forward;
            var stand = _home;
            for (float s = 0f; s <= length; s += .25f)
            {
                var p = _home + dir * s;
                if (water != null && water.TryGetWaterColumn(p, out _, out float depth) && depth > T.CaptainMaxWadeDepth) break;
                stand = p;
            }
            _wingStand = stand;
            _hasWingStand = true;
            return true;
        }

        private static IWaterMap FindWater()
        {
            foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                if (behaviour is IWaterMap water) return water;
            return null;
        }

        // ---- 애니메이션 ----

        private void BuildGraph()
        {
            var animator = GetComponentInChildren<Animator>();
            if (animator == null) return;
            var controller = animator.runtimeAnimatorController;
            var idle = controller != null && controller.animationClips.Length > 0 ? controller.animationClips[0] : Resources.Load<AnimationClip>(IdleFallback);
            var walk = Resources.Load<AnimationClip>(WalkClip);
            var repair = Resources.Load<AnimationClip>(RepairClip);
            if (idle == null || walk == null || repair == null)
            {
                Debug.LogWarning("[Escape] 기장 걷기·수리 클립을 못 찾아 IDLE만 씁니다: Resources/" + WalkClip + ", " + RepairClip);
                return;
            }
            // 제자리(IP) 클립이라 이동은 코드가 한다.
            animator.applyRootMotion = false;
            _graph = PlayableGraph.Create("Captain");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            _mixer = AnimationMixerPlayable.Create(_graph, 3);
            _graph.Connect(Clip(idle), 0, _mixer, (int)Pose.Idle);
            var walking = Clip(walk);
            walking.SetSpeed(T.CaptainWalkSpeed * walk.length / WalkClipTravel);
            _graph.Connect(walking, 0, _mixer, (int)Pose.Walk);
            _graph.Connect(Clip(repair), 0, _mixer, (int)Pose.Repair);
            for (int i = 0; i < _weights.Length; i++) _mixer.SetInputWeight(i, _weights[i]);
            AnimationPlayableOutput.Create(_graph, "Captain", animator).SetSourcePlayable(_mixer);
            _graph.Play();
        }

        // 변환 클립은 Foot IK를 켜 두면 발이 원본 자리로 끌려가 무릎이 굽는다(12-10). 생존자(SurvivorMotion)처럼 끈다.
        private AnimationClipPlayable Clip(AnimationClip clip)
        {
            var playable = AnimationClipPlayable.Create(_graph, clip);
            playable.SetApplyFootIK(false);
            playable.SetApplyPlayableIK(false);
            return playable;
        }

        private void Animate(Pose pose)
        {
            if (!_graph.IsValid()) return;
            float step = Time.deltaTime / BlendSeconds;
            for (int i = 0; i < _weights.Length; i++)
            {
                _weights[i] = Mathf.MoveTowards(_weights[i], i == (int)pose ? 1f : 0f, step);
                _mixer.SetInputWeight(i, _weights[i]);
            }
        }
    }
}
