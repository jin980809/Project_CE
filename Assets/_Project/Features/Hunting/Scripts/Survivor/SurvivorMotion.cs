using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 생존자 모델(휴머노이드, Resources/Player/Survivor_Male)의 클립 재생.
    /// 클립은 505 Survival Mocap(Manny)을 휴머노이드로 변환한 것(Resources/Player/Animations)과 모델 FBX에 든 Swim을 쓴다.
    ///
    /// Animator Controller 없이 PlayableGraph 하나에 모든 클립을 연결하고, 매 프레임 가중치를 직접 정해 수동으로 평가한다.
    /// 그래서 FieldMotion처럼 "클립 평가 → 그 위에 Archer의 활·손 자세"라는 순서를 호출하는 쪽이 정할 수 있다.
    /// - 이동: 걸음 클립은 원래 걷는 속도(ClipTravel)와 실제 이동 속도를 견줘 빠르기를 정한다(너무 빠르면 MaxCadence에서 멈춤).
    ///   조준·방패 중 옆걸음·뒷걸음은 몸 기준 이동 방향으로 앞·뒤·옆 클립을 나눠 섞는다. Steady면 서기 자세를 고정한다(조준).
    /// - 상태(Style): 저체온이면 추운 걸음, 크게 다쳤거나 몸이 굳으면 다친 걸음, 다리가 부러지면 다리만 절뚝이는 걸음으로 바꾼다.
    /// - 활동(Activity): 앉기·잠·수영·치료·손질·작업·기절. 시작·반복·끝 클립이 있으면 차례로 틀고, 없으면 부드럽게 넘어간다.
    /// - 사다리(Climb): 시계가 아니라 오른 높이로 클립을 돌린다(SurvivorMotion.Climb).
    /// - 상체 동작(먹기·물병 마시기·횃불 켜기): 팔·머리만 덮어서 걸으면서 한다(SurvivorMotion.Upper).
    /// - Cut: 이동 키를 누르면 끝 클립·한 번 동작을 짧게 섞어 빼고 바로 걷는다(SurvivorMotion.Cut).
    /// - Crouch: 줍기처럼 무릎 꿇는 정도(0~1)를 호출하는 쪽이 정하면 그만큼 쪼그린 자세를 섞는다.
    /// 클립이 하나라도 없으면 경고만 남기고 서 있는 클립으로 대신한다(게임은 멈추지 않음).
    /// </summary>
    public sealed partial class SurvivorMotion : IDisposable
    {
        // 값은 네트워크로 보내므로(NetworkSurvivor) 새 활동은 끝에 붙인다.
        public enum Activity : byte
        {
            None, Sit, Sleep, Swim, Treat, Butcher, Chop, Build, Craft, Gather, Faint, Drink,
            Eat, DrinkBottle, FillBowl, Vomit, PickBerry, LightTorch, AddWood, CookPut, CookTake, FireStick, DrinkScoop,
            SpearAim, SpearThrow, SpearCatch, SpearMiss,
            RodCast, RodSit,
            Dig,
            Climb, ClimbExit, ClimbEnter,
            Mine, Crack,
            SitBench,
            GetUp,
            // 농사·목축(12-31, SurvivorMotion.Farm). 멀티에서 번호로 보내므로 뒤에만 더한다.
            Till, Plant, WaterCrop, Harvest, Feed, Lasso, Release,
        }
        // Limp: 다리 골절. 몸은 보통 걸음 그대로 두고 다리만 부상 걸음 클립으로 덮는다(12-15).
        // 부상 걸음(Hurt)은 몸통을 팔로 감싸 쥐는 동작이라 다리만 다친 모습과 맞지 않았다.
        public enum Style : byte { Normal, Cold, Hurt, Limp }

        public const string ModelResource = "Player/Survivor_Male";
        const string ClipResource = "Player/Animations";
        const string PickUpDownClip = "HumanM@Loot01 - Begin", PickUpUpClip = "HumanM@Loot01 - Stop";
        const string SwimIdleClip = "HumanM@SwimIdle01", SwimForwardClip = "HumanM@Swim01_Forward",
            SwimDownClip = "HumanM@Swim01_Down", SwimUpClip = "HumanM@Swim01_Up";
        // 헤엄 클립 번호(없으면 -1)와 함께 쓰는 시계, 부드럽게 따라가는 나아가기·위아래 정도.
        int swimForward = -1, swimIdle = -1, swimDown = -1, swimUp = -1;
        float swimClock, swimDrive, swimVertical;
        // 헤엄 섞기가 SwimDrive·SwimVertical을 따라가는 빠르기(초당).
        const float SwimBlendRate = 3f;

        // 걸음 클립이 클립 한 바퀴 동안 실제로 나아가는 거리(m). 변환한 클립은 제자리(IP) 클립이라 이동량이 없어서,
        // 같은 동작의 루트 모션 원본(RM_)에서 잰 값을 적어 둔다(2026-12-08). 클립 속도 = 거리 / 클립 길이.
        static readonly Dictionary<string, float> ClipTravel = new Dictionary<string, float>
        {
            { "IP_Walk_Front_Loop", 3.67f }, { "IP_Jog_Front", 5.85f }, { "IP_Sprint", 8.79f },
            { "IP_Walk_Back_Loop", 3.67f }, { "IP_Walk_Strafe_Left", 2.88f }, { "IP_Walk_Strafe_Right", 2.88f },
            { "IP_Jog_Back", 5.85f }, { "IP_Jog_Strafe_Left", 4.76f }, { "IP_Jog_Strafe_Right", 3.54f },
            { "IP_Cold_Walk_Loop_Front", 2.58f }, { "IP_Cold_Jog_Front_Loop", 3.77f },
            { "IP_Walk_Hurt_Front_Loop", 1.96f }, { "IP_Jog_Hurt_Front_Loop", 3.97f },
        };
        // 게임 속도가 클립 속도보다 빠르면 클립을 빨리 튼다. 하지만 너무 빨리 틀면 발이 바동거리므로 이 배수에서 멈추고,
        // 나머지는 발이 조금 미끄러지는 것으로 둔다. 느릴 때도 이 아래로는 늦추지 않는다.
        const float MaxCadence = 1.35f, MinCadence = .6f;
        // 보통 걷기 클립만 이만큼까지 빨리 튼다(게임 걷기 속도가 클립의 2.8배라).
        const float WalkMaxCadence = 1.7f;
        // 방향 전환과 상태 바꿈이 몇 초 만에 넘어가는지. 조준할 때 서기 자세를 고정하는 데 걸리는 시간.
        const float DirectionBlend = .2f, StyleBlend = .5f, SteadyBlend = .25f;
        // 맞았을 때 움찔하는 클립: 들어가고 빠지는 시간(초).
        const float FlinchIn = .08f, FlinchOut = .3f;

        enum Stage { Enter, Loop, Exit, Fade }

        sealed class Act
        {
            public int enter = -1, loop, exit = -1;
            public float fade;
            // 시작·끝 클립에서 실제로 쓰는 구간(초, To가 0 이하면 클립 끝까지)과 재생 빠르기.
            // 원본은 앞뒤로 가만히 있는 시간이 1~2초씩 있어서 그 부분을 잘라 낸다.
            public float enterFrom, enterTo, exitFrom, exitTo, rate = 1;
            // 시작 클립만 다른 빠르기로 틀 때(0이면 rate).
            public float enterRate;
            // 본 클립의 복사본(없으면 -1). 같은 동작을 끝나기 전에 다시 틀 때(Replay) 번갈아 써서 자세를 겹쳐 넘긴다.
            public int alt = -1;
            // 이 활동은 다른 활동의 자세에서 시작하고 그 자세로 끝난다(눕기는 앉은 자세에서 눕고, 일어나면 앉은 자세).
            public Activity via;
            // 한 번만 하는 동작(물 마시기): 클립 하나(exit 구간)를 끝까지 틀고 끝난다. 그동안 원하는 활동이 바뀌어도 끊지 않는다.
            public bool once;
        }

        // 앉기·눕기 시작·끝 클립의 빠르기(잘라 낸 뒤 조금 더 빠르게).
        const float RestRate = 1.2f;
        // 앉았다 일어나기·누웠다 앉기 클립의 빠르기(각각 약 1초). 앉거나 눕는 도중에 일어나려 하면 남은 시작 클립을 이 배수만큼 더 빨리 튼다.
        const float StandRate = 2.6f, WakeRate = 2.2f, LeaveRate = 2.5f;
        // 같은 활동 안에서 시작 → 반복 → 끝 클립으로 바뀔 때 겹쳐 넘기는 시간(초).
        // 클립끼리 첫·끝 자세가 조금씩 달라서(앉은 채 → 눕기 시작 등) 바로 바꾸면 툭 끊긴다.
        const float StageBlend = .35f;
        // 물 마시기 클립 빠르기.
        const float DrinkRate = 2.4f;
        // 낚시대 던지기·거두기 클립 빠르기(원본이 6~7초로 길어서).
        const float RodRate = 1.4f;

        // 서기·앞으로 걷기·앞으로 달리기, 상태마다 하나씩(Normal, Cold, Hurt 순서).
        // 게임 걷기(2.6m/s)는 걷기 클립(0.94m/s)보다 훨씬 빠르다. 조깅 클립은 목이 앞으로 나와 뛰는 것처럼 보여서(사용자 확인 2026-12-08)
        // 걷기 클립을 쓰고, 이 클립만 WalkMaxCadence까지 빨리 튼다(빠른 걸음). 나머지 속도 차이는 발이 조금 미끄러진다.
        // 추위·부상 걷기 클립은 더 느려서(0.4m/s) 걷기·달리기 모두 그 상태의 조깅 클립을 쓴다.
        // 조준 중 옆걸음(1.1m/s)은 걷기 클립과 속도가 맞아 SideWalks는 걷기 그대로.
        static readonly string[,] Gaits =
        {
            { "IP_idle_normal", "IP_Walk_Front_Loop", "IP_Sprint" },
            { "IP_Cold_Idle", "IP_Cold_Jog_Front_Loop", "IP_Cold_Jog_Front_Loop" },
            { "IP_Hurt_Idle", "IP_Jog_Hurt_Front_Loop", "IP_Jog_Hurt_Front_Loop" },
        };
        // 옆걸음·뒷걸음(걷기, 달리기): 뒤, 왼쪽, 오른쪽.
        static readonly string[] SideWalks = { "IP_Walk_Back_Loop", "IP_Walk_Strafe_Left", "IP_Walk_Strafe_Right" };
        static readonly string[] SideRuns = { "IP_Jog_Back", "IP_Jog_Strafe_Left", "IP_Jog_Strafe_Right" };
        const string CrouchClip = "IP_idle_crouched", FlinchClip = "IP_hit";

        static Dictionary<string, AnimationClip> library;

        readonly PlayableGraph graph;
        readonly Animator animator;
        readonly AnimationMixerPlayable mixer;
        readonly AnimationLayerMixerPlayable layers;
        // 횃불 든 오른팔 클립(없으면 비어 있음)과 그 시계, 덮는 정도.
        readonly AnimationClipPlayable torchArm;
        float torchClock, torchWeight;
        const string TorchArmClip = "IP_Idle_torch_01", CrouchToFire = "IP_standed_crouched_fire";
        // 앉아서 낚시할 때 하체를 덮는 땅바닥 앉기 클립과 그 시계·덮는 정도, 넘어가는 시간(초).
        const string SitGroundClip = "IP_idle_sit_ground";
        readonly AnimationClipPlayable sitBody;
        float sitBodyClock, sitBodyWeight;
        const float SitBodyBlend = .25f, StandUpBlend = .1f;
        const float TorchArmBlend = .3f;
        // 다리 골절(Limp): 두 다리만 부상 서기·걷기 클립으로 덮는 층. 걷기 클립은 자기 박자로 돈다.
        const string LimpIdleClip = "IP_Hurt_Idle", LimpWalkClip = "IP_Walk_Hurt_Front_Loop";
        readonly AnimationMixerPlayable limpLegs;
        readonly AnimationClipPlayable limpIdle, limpWalk;
        float limpWeight, limpWalkClock, limpWalkSpeed;
        readonly List<AnimationClipPlayable> playables = new List<AnimationClipPlayable>();
        readonly List<float> lengths = new List<float>();
        readonly Dictionary<string, int> index = new Dictionary<string, int>();
        readonly float[] weights;
        readonly float[] times;

        readonly int[,] gait = new int[3, 3];
        readonly int[] sideWalk = new int[3], sideRun = new int[3];
        // 서기 클립의 첫 프레임만 보여 주는 복사본(상태마다). 조준 중 몸이 흔들리지 않게 한다.
        readonly int[] still = new int[3];
        // 걸음 클립마다 자기 시간으로 돈다(클립마다 들어 있는 걸음 수가 달라서 박자를 함께 쓸 수 없음).
        readonly List<int> gaitClips = new List<int>();
        float[] clocks, clipSpeeds;
        readonly int crouch, flinch;
        readonly Act[] acts;

        float idleClock, crouchClock, speed, steady;
        // 점프: 공중에 있은 시간, 공중에서 무릎을 당긴 정도, 착지에서 굽힌 깊이와 지난 시간.
        float airTime, airTuck, landDepth, landTime = 1;
        // 시선 맞추기: 머리 뼈 기준의 얼굴 앞쪽(처음 서기 자세에서 잼), 목·머리 뼈.
        Vector3 faceLocal;
        bool faceKnown;
        Transform chestBone, neckBone, headBone;
        Vector2 heading = Vector2.up;
        readonly float[] styleWeights = { 1, 0, 0 };
        float flinchTime = -1;

        Activity current;
        Stage stage;
        float actTime, actWeight;
        int shown;
        // 바로 넘어갈 때(Direct) 앞 활동의 자세: 클립 번호, 멈춘 시간, 남은 몫(1 → 0).
        int from = -1;
        float fromTime, fromBlend, fromSeconds = DirectBlend;
        // 방금 끝난 한 번 동작. Want가 다른 것으로 바뀌기 전에는 다시 시작하지 않는다(끝나자마자 또 마시지 않게).
        Activity finishedOnce;
        const float DirectBlend = .7f, WakeBlend = .4f;

        /// <summary>지금 보여 주는 상태(걸음 종류). 매 프레임 정해도 된다.</summary>
        public Style Mood { get; set; }
        /// <summary>하고 싶은 활동. 바뀌면 지금 활동의 끝 클립을 튼 뒤 넘어간다.</summary>
        public Activity Want { get; set; }
        /// <summary>무릎 꿇은 정도(0~1). 줍기에서 쓴다.</summary>
        public float Crouch { get; set; }
        /// <summary>활동 반복 클립의 재생 빠르기(수영할 때 얼마나 힘껏 젓는지 등).</summary>
        public float ActivityRate { get; set; } = 1;
        /// <summary>헤엄쳐 나아가는 정도(0 = 제자리에 떠 있음, 1 = 힘껏 헤엄).</summary>
        public float SwimDrive { get; set; }
        /// <summary>제자리에서 위아래로 움직이는 정도(-1 = 가라앉음, 0 = 떠 있음, 1 = 떠오름).</summary>
        public float SwimVertical { get; set; }
        /// <summary>지금 화면에 보이는 활동(끝 클립을 트는 동안은 아직 그 활동).</summary>
        public Activity Shown => current;
        /// <summary>쓰러진 자세를 랙돌이 덮고 있다. 그 밑의 클립은 보이지 않으므로 일어나는 클립으로 겹치지 않고 바로 넘긴다(섞기는 랙돌이 한다).</summary>
        public bool FaintCovered { get; set; }
        /// <summary>true면 서 있을 때 숨쉬기·두리번거림 없이 고정된 자세로 선다(활 조준 중).</summary>
        public bool Steady { get; set; }

        /// <summary>
        /// 도끼질 클립이 찍는 순간 줄기 표면이 있어야 할 곳(모델 기준, m). 나무 앞에 설 자리와 몸 방향을 정할 때 쓴다.
        /// 오른쪽에서 왼쪽으로 휘둘러 왼쪽 앞을 찍는다. 원본 클립의 손 위치(왼쪽 .41, 앞 .25)에 도끼 자루와 날 길이를 더해 계산했다(12-14).
        /// 예전 값(오른쪽 .26)은 줄기를 바로 왼쪽 옆에 두어 날이 줄기보다 .6m쯤 앞을 지나갔다.
        /// </summary>
        public static readonly Vector3 ChopPoint = new Vector3(-.70f, .95f, .48f);
        /// <summary>
        /// 도끼질 반복 클립(IP_Chop_Loop_01, 3.23초)에서 날이 줄기에 닿는 순간(초). 한 바퀴에 한 번 찍는다.
        /// 프레임마다 몸통·팔이 도는 속도로 쟀다(12-15): .90초에 휘두르기 시작해 1.03초에 가장 빠르고 1.07초에 멈춘다(날이 박힘).
        /// 1.70~1.90초의 큰 움직임은 박힌 날을 빼는 동작이라 세지 않는다(예전 값 1.88은 도끼를 뺄 때 나무가 파였다, 12-15 사용자).
        /// </summary>
        static readonly float[] ChopImpacts = { 1.07f };
        /// <summary>
        /// 곡괭이질(Mine)·코코넛 깨기(Crack) 클립이 찍는 순간 도구 머리가 닿는 곳(모델 기준, m).
        /// 클립의 손 위치(앞 .42 / .60, 높이 .45 / .25)에 자루 길이를 더해 계산했다(12-23).
        /// </summary>
        public static readonly Vector3 MinePoint = new Vector3(.08f, .45f, .78f), CrackPoint = new Vector3(.07f, .15f, .85f);
        // 두 클립에서 도구가 닿는 순간(초). 곡괭이질 한 바퀴 1.67초, 내려치기 한 바퀴 1초. 손이 멈추는 때로 쟀다.
        static readonly float[] MineImpacts = { .85f }, CrackImpacts = { .52f };
        /// <summary>도끼질·곡괭이질·내려치기로 도구가 닿은 횟수. 찍을 때마다 1씩 오른다(나무 베기·바위 캐기·코코넛 깨기가 이것으로 센다).</summary>
        public int ChopStrikes { get; private set; }
        /// <summary>엎드려 마실 때 땅을 짚은 두 손의 가운데(모델 기준, m). 이 점이 물가 끝에 오도록 엎드린다. 머리는 이보다 .3m쯤 더 앞이다.</summary>
        public static readonly Vector3 DrinkHands = new Vector3(-.17f, .17f, .34f);

        /// <summary>
        /// 앉기·눕기처럼 시작·끝 클립이 도는 중이면(또는 want로 바꾸면 끝 클립이 돌게 되면) true.
        /// 그동안 몸을 움직이면 클립과 위치가 어긋나므로, 호출하는 쪽이 이동·회전·점프를 막는다.
        /// </summary>
        /// <summary>이 활동의 클립이 있는지(없으면 그 활동을 원해도 아무것도 틀지 않음).</summary>
        public bool Has(Activity activity) => activity != Activity.None && (acts[(int)activity] != null || HasUpper(activity) || HasFarm(activity));

        public bool Holds(Activity want)
        {
            if (IsUpper(want)) want = Activity.None;
            if (current == Activity.None) return false;
            if (stage == Stage.Enter || stage == Stage.Exit) return true;
            if (stage != Stage.Loop || want == current) return false;
            var act = acts[(int)current];
            bool direct = want != Activity.None && acts[(int)want] != null && Direct(current, want);
            return act.exit >= 0 && !direct;
        }

        public SurvivorMotion(GameObject model)
        {
            LoadLibrary();
            animator = model.GetComponentInChildren<Animator>();
            if (!animator) animator = model.AddComponent<Animator>();
            animator.applyRootMotion = false;
            if (!animator.isHuman) Debug.LogWarning("SurvivorMotion: 모델이 휴머노이드가 아니라 변환 클립이 맞지 않습니다: " + model.name, model);

            graph = PlayableGraph.Create("Survivor");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);

            int idle = Add(Gaits[0, 0], -1);
            if (idle < 0)
            {
                graph.Destroy();
                throw new InvalidOperationException("SurvivorMotion: 기본 서기 클립(" + Gaits[0, 0] + ")이 없어 생존자를 움직일 수 없습니다.");
            }
            for (int s = 0; s < 3; s++)
            for (int g = 0; g < 3; g++)
                gait[s, g] = Add(Gaits[s, g], g == 0 ? idle : g == 1 ? Add(Gaits[0, 1], idle) : Add(Gaits[0, 2], idle));
            for (int i = 0; i < 3; i++)
            {
                sideWalk[i] = Add(SideWalks[i], gait[0, 1]);
                sideRun[i] = Add(SideRuns[i], gait[0, 2]);
            }
            for (int s = 0; s < 3; s++) still[s] = Copy(gait[s, 0]);
            for (int s = 0; s < 3; s++) { GaitClip(gait[s, 1]); GaitClip(gait[s, 2]); }
            for (int i = 0; i < 3; i++) { GaitClip(sideWalk[i]); GaitClip(sideRun[i]); }
            crouch = Add(CrouchClip, idle);
            flinch = Add(FlinchClip, -1);

            acts = new Act[Enum.GetValues(typeof(Activity)).Length];
            // 구간은 골반 높이로 잰 실제 움직임(2026-12-08): 앉기 1.2~3.4초, 일어나기 1.8~3.9초, 눕기 1.2~3.0초, 앉은 채 일어나기 3.6~5.4초.
            // sleep_start·end는 앉은 자세에서 시작·끝나므로 눕기는 앉기를 거친다(via).
            var sit = Define(Activity.Sit, "IP_standing_to_sitting_on_floor", "IP_idle_sit_ground", "IP_sitting_on_floor_to_standing", .3f);
            // 일어나기는 앉기보다 빨리 튼다(약 1초, 12-23 사용자: 움직이려는데 오래 묶이지 않게).
            if (sit != null)
            {
                Trim(sit, 1.0f, 3.7f, 1.6f, 4.2f, StandRate);
                sit.enterRate = RestRate;
            }
            var sleep = Define(Activity.Sleep, "IP_sleep_ground_start_01", "IP_sleep_ground_loop", "IP_sleep_ground_end_01", .3f);
            if (sleep != null)
            {
                Trim(sleep, 1.0f, 3.3f, 3.4f, 5.6f, WakeRate);
                sleep.enterRate = RestRate;
                if (sit != null) sleep.via = Activity.Sit;
            }
            // 헤엄(12-16 사용자): Kevin Iglesias 수영 클립. 앞으로 헤엄(Swim01_Forward)을 반복 클립으로 두고,
            // 멈춰 있으면 선 채 떠 있기(SwimIdle01), 그 자리에서 가라앉거나 떠오르면 Swim01_Down·Up으로 섞는다(SwimDrive·SwimVertical).
            // 예전 클립(모델 FBX의 Swim)은 클립 안에서 몸이 1m 넘게 앞으로 나아가다 반복될 때 제자리로 돌아와서,
            // 몸이 발 뒤쪽 점을 축으로 돌고 5.7초마다 뒤로 튀었다. Kevin 클립은 모두 제자리 클립이다. 없으면 예전 클립을 쓴다.
            var swim = library.ContainsKey(SwimIdleClip) ? Define(Activity.Swim, null, SwimForwardClip, null, .4f) : null;
            if (swim != null)
            {
                swimForward = swim.loop;
                swimIdle = Add(SwimIdleClip, swimForward);
                swimDown = Add(SwimDownClip, swimIdle);
                swimUp = Add(SwimUpClip, swimIdle);
            }
            else Define(Activity.Swim, null, "Swim", null, .4f);
            Define(Activity.Treat, null, "IP_healing_torso", null, .3f);
            Define(Activity.Butcher, "IP_butcher_start", "IP_butcher_loop", "IP_butcher_end", .25f);
            // 도끼질은 반복 클립만 쓴다. 시작·끝 클립은 골반이 60~70° 돌아간 자세에서 끝나·시작해서(반복 클립은 10° 안팎)
            // 넘어갈 때 몸이 홱 돌아 순간이동한 것처럼 보였다(2026-12-08 확인).
            Define(Activity.Chop, null, "IP_Chop_Loop_01", null, .35f);
            // 바위는 두 손으로 머리 위까지 들어 내려찍고, 코코넛은 한쪽 무릎을 꿇고 한 손으로 내려친다(12-23 사용자: 전부 나무 패는 동작이었다).
            Define(Activity.Mine, null, "HumanM@Mining01 - Loop Ground", null, .3f);
            var crack = Define(Activity.Crack, "HumanM@HammeringGround01_R - Begin", "HumanM@HammeringGround01_R - Loop", "HumanM@HammeringGround01_R - Stop", .2f);
            // 꿇는 데 약 .55초: 치는 순간이 예전 도끼질(1.07초)과 같게.
            if (crack != null) Trim(crack, 0, 0, 0, 0, 1.9f);
            Define(Activity.Build, "IP_Build_Standing_Start", "IP_Build_Standing_Loop", "IP_Build_Standing_End", .25f);
            Define(Activity.Craft, "IP_Build_Ground_Start", "IP_Build_Ground_Loop", "IP_Build_Ground_End", .25f);
            // 삽질(12-10): IP_Dig를 반복. 아직 휴머노이드로 변환하지 않았으면 서서 망치질(건설) 클립으로 대신한다.
            if (Define(Activity.Dig, null, "IP_Dig", null, .3f) == null)
                Define(Activity.Dig, "IP_Build_Standing_Start", "IP_Build_Standing_Loop", "IP_Build_Standing_End", .25f);
            // 재료 줍기: 쪼그려 앉으며 오른손을 땅으로 뻗고(Kevin Iglesias Loot01 Begin) 그대로 일어선다(Stop). 원본 0.84초 + 0.92초(12-16 사용자).
            // 원본에서 잰 높이: 골반 94→51cm, 오른손 손목 101→25cm, 왼손은 무릎 위(47cm)에 둔다.
            // 나무 줍기 클립(IP_Pick_Up_Wood)은 두 팔로 장작을 끌어안고, PickUpObject01_R은 손이 허리 높이(101cm)까지만 내려가
            // 땅에 있는 물건을 허공에서 집는 것처럼 보였다.
            // 빠르기는 줍기 동안 멈춰 서는 시간(HuntingWorker._pickupSeconds 0.6초)에 가깝게. 클립이 없으면 나무 줍기로 대신한다.
            if (library.ContainsKey(PickUpDownClip) && library.ContainsKey(PickUpUpClip))
                Once(Activity.Gather, PickUpUpClip, 0, 0, 2.8f, PickUpDownClip, 0, 0, .12f);
            else Once(Activity.Gather, "IP_Pick_Up_Wood", .8f, 3.6f, 4.4f);
            Define(Activity.Faint, null, "IP_loot_body_looted_death_pose_01", null, .6f);
            // 기절에서 깨어나 일어나기(12-29 사용자): 누운 자세에서 일어나 앉고(3.2~5.6초), 앉은 자세에서 선다(1.6~4.2초). 합쳐 3초쯤.
            Once(Activity.GetUp, "IP_sitting_on_floor_to_standing", 1.6f, 4.2f, 1.7f, "IP_sleep_ground_end_01", 3.2f, 5.6f, .3f);
            if (acts[(int)Activity.GetUp] != null) acts[(int)Activity.GetUp].enterRate = 1.6f;
            // 한 번 동작들. 구간은 팔 근육 곡선·골반 높이로 잰 움직이는 부분(2026-12-08).
            // 12-23 사용자: 멈춰 서는 시간이 길어 1.3~3.5초로 줄였다. 가만히 있는 가운데 구간은 잘라 내고, 효과는 손이 닿는 순간(Moment)에 준다.
            // 먹기·물병 마시기·횃불 켜기는 걸으면서 하므로 상체 동작(SurvivorMotion.Upper)에 있다.
            // 물속에 서서 손으로 떠 마시기: 허리 굽혀 손을 물에 넣었다가(낮은 곳 채집) 손을 입으로 가져간다(물병 마시기). 맞는 클립이 없어 둘을 잇는다.
            Once(Activity.DrinkScoop, "IP_drink_bottle", .8f, 3.6f, 1.5f, "IP_Standing_Harvest_Down", 0, 1.0f, .35f);
            // 물 뜨기: 앉아서 그릇을 담그는 데까지(1.4~3.6초)와 들어 올려 일어서는 데(7.0~10.4초)만 잇는다. 그 사이는 담근 채 가만히 있다.
            OnceSkipping(Activity.FillBowl, "IP_fill_bottle", 1.4f, 3.6f, 7.0f, 10.4f, 1.9f);
            Once(Activity.Vomit, "IP_vomit", .3f, 5.2f, 1.2f);
            Once(Activity.PickBerry, "IP_Standing_Harvest_Mid", 0, 0, 1.8f);
            // 모닥불 앞 동작은 쪼그려 앉는 데까지(standed_crouched_fire 1.2~3.4초)를 먼저 틀고 본 동작을 튼다. 끝나면 서기로 섞여 빠진다.
            // 본 동작: .6~1.6초 옆의 장작을 집고, 2.4초쯤 불에 넣고, 3.3초에 손을 거둔다. 올리기·꺼내기는 불에 손을 뻗는 데부터(1.6초) 튼다.
            FireAct(Activity.AddWood, .6f, 1.8f);
            // 전용 클립(IP_cook_ground_*)은 바닥에 다리를 뻗고 앉는 동작이라 무릎 꿇은 다음 또 앉아 어색했다. 장작 넣기와 같은 무릎 꿇는 클립을 쓴다(12-14 사용자).
            FireAct(Activity.CookPut, 1.6f, 1.2f);
            FireAct(Activity.CookTake, 1.6f, 1.2f);
            // 나무 비벼 불 피우기: 시작 → 반복(불이 붙을 때까지) → 끝. 클립을 아직 변환하지 않았으면 빠진다(호출하는 쪽은 시간만 센다).
            Define(Activity.FireStick, "IP_Fire_Stick_Start", "IP_Fire_Stick_Loop", "IP_Fire_Stick_End", .35f);
            // 창 낚시: 물속을 겨누고 찌른 뒤, 잡았으면 물고기를 빼 들고 아니면 빈 창을 거둔다.
            // 겨누다 걸으면 바로 걷기로 넘어가야 해서 시작 클립 없이 반복 클립만 쓴다.
            Define(Activity.SpearAim, null, "IP_fishing_spear_aim_loop", null, .3f);
            Once(Activity.SpearThrow, "IP_fishing_spear_throw", 0, 0, 1.2f);
            Once(Activity.SpearCatch, "IP_fishing_spear_collect_loaded", 0, 0, 1.2f);
            Once(Activity.SpearMiss, "IP_fishing_spear_collect_empty", 0, 0, 1.2f);
            // 낚시대: 던지기(시작) → 찌를 보며 기다리기(반복) → 줄 감아 거두기(끝). 앉아서 낚는 것은 앉은 자세를 거친다(via, 끝나면 다시 앉은 자세).
            var rod = Define(Activity.RodCast, "IP_fishing_cane_start", "IP_fishing_cane_loop", "IP_fishing_cane_end_01", .35f);
            // 구간·순간은 원본 클립의 소품 뼈(weapon_r)로 대 끝 궤적을 잰 값(12-08, 원본 1배속 초):
            // 서서 던지기는 0~2.2초 가만히 → 2.3~3.45초 뒤로 넘김 → 3.5~3.83초 앞으로 휘두름(3.80초에 대가 앞 72°) → 4.25초부터 멈춤.
            // 거두기는 0~0.7초 가만히 → 0.73~1.2초 대를 홱 들어 낚아챔 → 내림.
            if (rod != null)
            {
                Trim(rod, 1.8f, 4.6f, .5f, 0, RodRate);
                SetRodTimes(Activity.RodCast, rod, 3.80f, .73f, 1.2f);
            }
            var rodSit = Define(Activity.RodSit, "IP_fishing_sit_cane_start", "IP_fishing_sit_cane_loop", "IP_fishing_sit_cane_end", .35f);
            if (rodSit != null)
            {
                // 앉아서 던지기는 0~1.9초 가만히 → 2.8~3.4초 뒤로 넘김 → 3.5~4.0초 앞으로 휘두름(3.97초에 대가 수직을 지나 앞으로) → 약 5초에 멈춤.
                // 거두기는 0~0.9초 가만히 → 0.95~1.4초 낚아챔 → 내림.
                Trim(rodSit, 1.6f, 5.6f, .7f, 0, RodRate);
                SetRodTimes(Activity.RodSit, rodSit, 3.97f, .95f, 1.4f);
                if (sit != null) rodSit.via = Activity.Sit;
            }
            // 벤치에 걸터앉기(선착장 대기맵): 앉아서 낚시 클립의 원래 의자 자세를 그대로 쓴다. 손은 무릎 위에 모인다.
            Define(Activity.SitBench, null, "IP_fishing_sit_cane_loop", null, .35f);
            // 물가에서 무릎 꿇고 엎드려 물 마시기(14초 클립). 골반 높이로 잰 움직임: 1.2초에 앉기 시작, 4.2~8초 엎드려 마심, 11.4초에 다 일어섬.
            // 앞뒤 가만히 있는 부분과 엎드려 있는 가운데(5.4~7.4초)를 잘라 2.4배로 튼다(약 3.5초).
            OnceSkipping(Activity.Drink, "IP_drink_floor", 1.1f, 5.4f, 7.4f, 11.5f, DrinkRate);

            DefineClimb();

            clocks = new float[playables.Count];
            clipSpeeds = new float[playables.Count];
            foreach (int i in gaitClips) clipSpeeds[i] = ClipSpeed(i);

            mixer = AnimationMixerPlayable.Create(graph, playables.Count);
            for (int i = 0; i < playables.Count; i++) graph.Connect(playables[i], 0, mixer, i);
            weights = new float[playables.Count];
            times = new float[playables.Count];
            // 횃불을 든 오른팔: 온몸 자세(mixer) 위에 오른팔만 횃불 든 클립으로 덮는다(걸으면서도 횃불을 들고 있게).
            layers = AnimationLayerMixerPlayable.Create(graph, 9);
            graph.Connect(mixer, 0, layers, 0);
            layers.SetInputWeight(0, 1);
            if (library.TryGetValue(TorchArmClip, out var torchClip))
            {
                torchArm = AnimationClipPlayable.Create(graph, torchClip);
                torchArm.SetApplyFootIK(false);
                torchArm.SetApplyPlayableIK(false);
                torchArm.Pause();
                graph.Connect(torchArm, 0, layers, 1);
                layers.SetLayerMaskFromAvatarMask(1, RightArmMask());
            }
            layers.SetInputWeight(1, 0);
            // 앉아서 낚시: 낚시 클립(IP_fishing_sit_cane_*)은 의자에 걸터앉은 동작(엉덩이 0.5m, 무릎 세움)이라
            // 엉덩이·몸통·다리는 땅바닥 앉기 클립으로 덮고, 팔·손가락·머리만 낚시 클립을 쓴다(사용자 선택 12-08).
            if (library.TryGetValue(SitGroundClip, out var groundClip))
            {
                sitBody = AnimationClipPlayable.Create(graph, groundClip);
                sitBody.SetApplyFootIK(false);
                sitBody.SetApplyPlayableIK(false);
                sitBody.Pause();
                graph.Connect(sitBody, 0, layers, 2);
                layers.SetLayerMaskFromAvatarMask(2, LowerBodyMask());
            }
            layers.SetInputWeight(2, 0);
            // 다리 골절: 두 다리만 부상 서기·걷기로 덮는다. 클립이 없으면 보통 걸음으로 걷는다(이동속도만 느림).
            if (library.TryGetValue(LimpIdleClip, out var limpIdleClip) && library.TryGetValue(LimpWalkClip, out var limpWalkClip))
            {
                limpIdle = LayerClip(limpIdleClip);
                limpWalk = LayerClip(limpWalkClip);
                limpLegs = AnimationMixerPlayable.Create(graph, 2);
                graph.Connect(limpIdle, 0, limpLegs, 0);
                graph.Connect(limpWalk, 0, limpLegs, 1);
                graph.Connect(limpLegs, 0, layers, 3);
                layers.SetLayerMaskFromAvatarMask(3, LegsMask());
                limpWalkSpeed = ClipTravel.TryGetValue(LimpWalkClip, out float limpTravel) ? limpTravel / Mathf.Max(.01f, limpWalkClip.length) : 0;
            }
            layers.SetInputWeight(3, 0);
            ConnectUpper();
            ConnectAttack();
            ConnectSwap();
            ConnectFarm();
            AnimationPlayableOutput.Create(graph, "Pose", animator).SetSourcePlayable(layers);
            graph.Play();
        }

        /// <summary>
        /// 이 동작을 할 때 손이 물체에 닿는 곳(모델 기준, m). 정해 둔 값이 없으면 false.
        /// 모닥불·물가·덤불 앞에 설 자리를 정할 때 쓴다(이 점이 물체에 오도록 선다).
        /// </summary>
        public static bool TryReach(Activity activity, out Vector3 reach) => Reaches.TryGetValue(activity, out reach);

        // 손이 닿는 곳(모델 기준 m, +x 오른쪽, +z 앞). 게임을 켤 때 클립을 재는 방식은 늘 선 자세의 손(0.26, 0.89, 0)이 나와서
        // 불·물가·덤불에 너무 붙어 섰다(12-14). 변환 전 원본 클립의 뼈를 생존자 몸 크기로 옮겨 계산한 값이며, 클립을 바꾸면 같이 고친다.
        static readonly Dictionary<Activity, Vector3> Reaches = new Dictionary<Activity, Vector3>
        {
            // 물에 담근 그릇을 쥔 오른손, 앞으로 뻗은 오른손.
            { Activity.FillBowl, new Vector3(.10f, .20f, .51f) },
            { Activity.PickBerry, new Vector3(.09f, .90f, .60f) },
            // 장작은 왼손으로 넣는다(오른손은 가만히 있음). 고기 올리기·꺼내기도 같은 클립이다.
            { Activity.AddWood, new Vector3(-.26f, .35f, .56f) },
            { Activity.CookPut, new Vector3(-.26f, .35f, .56f) },
            { Activity.CookTake, new Vector3(-.26f, .35f, .56f) },
            // 나무 비비기: 두 손 가운데는 앞 .3m지만, 앉고 일어날 때 앞으로 나오는 오른발(앞 .59m)이 화덕 돌에 닿지 않게 더 물러난다.
            { Activity.FireStick, new Vector3(-.13f, .42f, .54f) },
        };

        readonly Dictionary<Activity, float> castTimes = new Dictionary<Activity, float>();
        readonly Dictionary<Activity, Vector2> reelTimes = new Dictionary<Activity, Vector2>();

        // 원본 클립 시간(초)으로 적은 찌를 놓는 순간과 낚아채는 구간을, 잘라 낸 구간·빠르기를 반영해 동작을 튼 뒤 시간으로 바꿔 둔다.
        void SetRodTimes(Activity activity, Act act, float release, float liftFrom, float liftTo)
        {
            castTimes[activity] = Mathf.Max(0, release - act.enterFrom) / act.rate;
            reelTimes[activity] = new Vector2(Mathf.Max(0, liftFrom - act.exitFrom) / act.rate, Mathf.Max(0, liftTo - act.exitFrom) / act.rate);
        }

        /// <summary>낚시대 끝 클립을 튼 뒤 대를 들어 낚아채기 시작하는 때(x)와 다 들어 올린 때(y, 초). 클립이 없으면 false.</summary>
        public bool TryReelTimes(Activity activity, out Vector2 seconds) => reelTimes.TryGetValue(activity, out seconds);

        /// <summary>낚시대 시작 클립을 튼 뒤 찌가 손을 떠나는 때(초). 클립이 없으면 false.</summary>
        public bool TryCastTime(Activity activity, out float seconds) => castTimes.TryGetValue(activity, out seconds);

        /// <summary>횃불을 든 오른팔 자세를 얼마나 덮을지(0~1). 횃불을 들면 1.</summary>
        public float TorchArm { get; set; }

        // 엉덩이·몸통(Body)과 두 다리만 켠 휴머노이드 마스크. 팔·손가락·머리는 아래 층(온몸 클립)을 그대로 쓴다.
        static AvatarMask LowerBodyMask()
        {
            var mask = new AvatarMask();
            for (var part = (AvatarMaskBodyPart)0; part < AvatarMaskBodyPart.LastBodyPart; part++) mask.SetHumanoidBodyPartActive(part, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Root, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, true);
            return mask;
        }

        // 두 다리만 켠 휴머노이드 마스크. 엉덩이·몸통·팔·머리는 아래 층(보통 걸음)을 그대로 쓴다.
        static AvatarMask LegsMask()
        {
            var mask = new AvatarMask();
            for (var part = (AvatarMaskBodyPart)0; part < AvatarMaskBodyPart.LastBodyPart; part++) mask.SetHumanoidBodyPartActive(part, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, true);
            return mask;
        }

        // 층에 따로 거는 클립(메인 믹서에는 넣지 않음). 시간은 직접 맞춘다.
        AnimationClipPlayable LayerClip(AnimationClip clip)
        {
            var playable = AnimationClipPlayable.Create(graph, clip);
            playable.SetApplyFootIK(false);
            playable.SetApplyPlayableIK(false);
            playable.Pause();
            return playable;
        }

        // 오른팔(어깨~손가락)만 켠 휴머노이드 마스크.
        static AvatarMask RightArmMask()
        {
            var mask = new AvatarMask();
            for (var part = (AvatarMaskBodyPart)0; part < AvatarMaskBodyPart.LastBodyPart; part++) mask.SetHumanoidBodyPartActive(part, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
            return mask;
        }

        // 헤엄 클립(앞으로 헤엄)에 간 몫을 나아가는 정도·위아래 움직임에 따라 떠 있기·가라앉기·떠오르기 클립과 나눈다.
        // 셋은 같은 시계로 돌고(ActivityRate만큼 빠르게), 앞으로 헤엄 클립은 활동 시계(ShownTime)를 그대로 쓴다.
        void SplitSwim(float dt)
        {
            if (swimForward < 0) return;
            swimDrive = Mathf.MoveTowards(swimDrive, Mathf.Clamp01(SwimDrive), dt * SwimBlendRate);
            swimVertical = Mathf.MoveTowards(swimVertical, Mathf.Clamp(SwimVertical, -1f, 1f), dt * SwimBlendRate);
            float w = weights[swimForward];
            if (w <= 0f)
            {
                swimClock = 0f;
                return;
            }
            swimClock += dt * Mathf.Max(0f, ActivityRate);
            float still = w * (1f - swimDrive);
            weights[swimForward] = w * swimDrive;
            weights[swimDown] += still * Mathf.Max(0f, -swimVertical);
            weights[swimUp] += still * Mathf.Max(0f, swimVertical);
            weights[swimIdle] += still * (1f - Mathf.Abs(swimVertical));
        }

        void SwimTime(int clip)
        {
            if (clip >= 0 && clip != swimForward) times[clip] = Mathf.Repeat(swimClock, lengths[clip]);
        }

        // 한 번만 하는 동작을 정의한다. clip의 from~to초(to가 0이면 끝까지)를 rate배로 튼다.
        // enter가 있으면 그 클립의 enterFrom~enterTo초를 먼저 튼다(쪼그려 앉기 등).
        void Once(Activity activity, string clip, float from, float to, float rate, string enter = null, float enterFrom = 0, float enterTo = 0, float fade = .3f)
        {
            var act = Define(activity, enter, clip, null, fade);
            if (act == null) return;
            act.once = true;
            act.exit = act.loop;
            Trim(act, enterFrom, enterTo, from, to, rate);
        }

        // 가운데 가만히 있는 구간(enterTo~from)을 건너뛰는 한 번 동작. 같은 클립을 두 번 넣어 앞뒤 구간을 겹쳐 잇는다.
        void OnceSkipping(Activity activity, string clip, float enterFrom, float enterTo, float from, float to, float rate)
        {
            Once(activity, clip, from, to, rate);
            var act = acts[(int)activity];
            if (act == null) return;
            act.enter = Copy(act.loop);
            act.enterFrom = enterFrom;
            act.enterTo = enterTo;
        }

        // 모닥불 앞에서 하는 한 번 동작: 쪼그려 앉고(약 1초) 장작 넣기 클립의 from~3.3초를 튼다.
        void FireAct(Activity activity, float from, float rate)
        {
            Once(activity, "IP_Fire_Add_Wood", from, 3.3f, rate, CrouchToFire, 1.2f, 3.4f, .3f);
            var act = acts[(int)activity];
            if (act == null) return;
            act.enterRate = 2.2f;
            act.alt = Copy(act.exit);
        }

        /// <summary>땅에 내려앉았다. speed는 닿을 때 내려오던 속도(m/s)로, 빠를수록 무릎을 깊이 굽힌다.</summary>
        public void Land(float speed)
        {
            landDepth = Mathf.Clamp(speed / 30f, .06f, .2f);
            landTime = 0;
        }

        /// <summary>맞았을 때 한 번 움찔한다(이동·활동 위에 잠깐 섞음).</summary>
        public void Flinch()
        {
            if (flinch >= 0) flinchTime = 0;
        }

        /// <summary>
        /// 이번 프레임 자세를 계산해 뼈에 쓴다.
        /// travel은 이번 프레임에 움직인 거리(모델 기준 방향, y는 무시), move·run은 걷기·달리기 섞는 정도(0~1),
        /// frozen이면(공중 등) 걸음 박자를 멈춰 지금 보폭 자세를 유지한다.
        /// </summary>
        public void Tick(float dt, Vector3 travel, float move, float run, bool frozen)
        {
            travel.y = 0;
            float distance = travel.magnitude;
            // 이번 프레임 속도(m/s). 프레임마다 들쭉날쭉하므로 살짝 고른다.
            if (dt > 0) speed = Mathf.Lerp(speed, distance / dt, 1 - Mathf.Exp(-dt * 10));
            if (!frozen)
                foreach (int i in gaitClips)
                {
                    // 클립 속도에 맞춰 빠르기를 정한다(MinCadence~MaxCadence). 클립 속도를 모르면 시계대로.
                    float most = i == gait[0, 1] ? WalkMaxCadence : Array.IndexOf(sideRun, i) >= 0 ? Mathf.Lerp(MaxCadence, AttackSideCadence, attackLegs) : MaxCadence;
                    float cadence = clipSpeeds[i] > 0 ? Mathf.Clamp(speed / clipSpeeds[i], MinCadence, most) : 1;
                    clocks[i] = Mathf.Repeat(clocks[i] + dt * cadence, lengths[i]);
                }
            steady = Mathf.MoveTowards(steady, Steady ? 1 : 0, dt / SteadyBlend);
            attackLegs = Mathf.MoveTowards(attackLegs, attackPhase >= 0 ? 1 : 0, dt / AttackStand);
            if (!frozen && distance > 1e-5f)
            {
                var to = AttackHeading(new Vector2(travel.x, travel.z) / distance);
                heading = Vector2.MoveTowards(heading, to, dt / DirectionBlend * 2);
                if (heading.sqrMagnitude < 1e-4f) heading = to;
            }
            idleClock += dt;
            crouchClock += dt;
            // 골절은 몸 전체로는 보통 걸음이고, 다리만 아래(limpLegs 층)에서 덮는다.
            bool limp = Mood == Style.Limp;
            int mood = limp ? (int)Style.Normal : (int)Mood;
            limpWeight = Mathf.MoveTowards(limpWeight, limp ? 1 : 0, dt / StyleBlend);
            for (int s = 0; s < 3; s++)
                styleWeights[s] = Mathf.MoveTowards(styleWeights[s], s == mood ? 1 : 0, dt / StyleBlend);
            TickActivity(dt);
            TickFarm(dt);

            Array.Clear(weights, 0, weights.Length);
            float act = actWeight;
            // 쪼그림: 줍기(Crouch)·농사 동작·점프(공중에서 무릎을 당김, 착지에서 무릎을 굽혀 받음) 중 가장 큰 쪽.
            float bend = Mathf.Clamp01(Mathf.Max(Mathf.Max(Crouch, FarmBend), JumpBend(dt, frozen)));
            float low = bend * (1 - act);
            float stand = (1 - act) * (1 - bend);
            float idleWeight = stand * (1 - Mathf.Clamp01(move)), moveWeight = stand * Mathf.Clamp01(move);
            run = Mathf.Clamp01(run);

            // 앞·뒤·왼쪽·오른쪽 몫. 앞으로 걸을 때는 상태(추위·부상) 걸음을 쓰고, 옆·뒤는 보통 걸음만 있다.
            var h = heading.sqrMagnitude > 1e-4f ? heading.normalized : Vector2.up;
            float front = Mathf.Max(0, h.y), back = Mathf.Max(0, -h.y), left = Mathf.Max(0, -h.x), right = Mathf.Max(0, h.x);
            float sum = front + back + left + right;
            if (sum < 1e-4f) { front = 1; sum = 1; }
            front /= sum; back /= sum; left /= sum; right /= sum;

            for (int s = 0; s < 3; s++)
            {
                float w = styleWeights[s];
                if (w <= 0) continue;
                weights[gait[s, 0]] += idleWeight * w * (1 - steady);
                weights[still[s]] += idleWeight * w * steady;
                weights[gait[s, 1]] += moveWeight * front * (1 - run) * w;
                weights[gait[s, 2]] += moveWeight * front * run * w;
            }
            float[] sides = { back, left, right };
            // 공격하며 옆·뒤로 갈 때는 걷는 빠르기(2.6m/s)여도 조깅 클립을 쓴다. 옆으로 걷는 클립은 0.6m/s라 발이 많이 미끄러진다.
            float sideRunShare = Mathf.Max(run, attackLegs);
            for (int i = 0; i < 3; i++)
            {
                weights[sideWalk[i]] += moveWeight * sides[i] * (1 - sideRunShare);
                weights[sideRun[i]] += moveWeight * sides[i] * sideRunShare;
            }
            weights[crouch] += low;
            if (from >= 0)
            {
                fromBlend = Mathf.MoveTowards(fromBlend, 0, dt / fromSeconds);
                // 같은 클립을 두 시간으로 틀 수는 없으므로, 남겨 둔 클립이 다시 보이는 클립이 되면 겹치기를 그만둔다.
                if (fromBlend <= 0 || current == Activity.None || from == shown) from = -1;
            }
            if (act > 0)
            {
                float keep = from >= 0 ? fromBlend : 0;
                weights[shown] += act * (1 - keep);
                if (from >= 0) weights[from] += act * keep;
            }
            SplitSwim(dt);

            SplitClimb();

            // 움찔: 들어갈 때 빠르게, 끝날 때 천천히 빠진다.
            if (flinchTime >= 0)
            {
                flinchTime += dt;
                float length = lengths[flinch];
                float f = Mathf.Min(Mathf.Clamp01(flinchTime / FlinchIn), Mathf.Clamp01((length - flinchTime) / FlinchOut));
                if (flinchTime >= length) flinchTime = -1;
                else
                {
                    for (int i = 0; i < weights.Length; i++) weights[i] *= 1 - f;
                    weights[flinch] += f;
                }
            }

            // 시간: 서기·쪼그리기는 시계대로(고정 서기는 첫 프레임), 걸음은 클립마다 자기 시간으로, 활동은 지금 단계의 시간으로.
            for (int s = 0; s < 3; s++)
            {
                times[gait[s, 0]] = Mathf.Repeat(idleClock, lengths[gait[s, 0]]);
                times[still[s]] = 0;
            }
            foreach (int i in gaitClips) times[i] = clocks[i];
            times[crouch] = Mathf.Repeat(crouchClock, lengths[crouch]);
            if (from >= 0) times[from] = fromTime;
            if (current != Activity.None) times[shown] = ShownTime();
            if (swimForward >= 0)
            {
                SwimTime(swimIdle);
                SwimTime(swimDown);
                SwimTime(swimUp);
            }
            if (flinchTime >= 0) times[flinch] = flinchTime;
            TimeClimb();

            for (int i = 0; i < playables.Count; i++)
            {
                mixer.SetInputWeight(i, weights[i]);
                if (weights[i] > 0) playables[i].SetTime(times[i]);
            }
            // 횃불 든 오른팔: 활동(앉기·마시기 등) 중에는 그 클립의 팔을 그대로 둔다.
            torchWeight = Mathf.MoveTowards(torchWeight, Mathf.Clamp01(TorchArm) * (1 - act), dt / TorchArmBlend);
            if (torchArm.IsValid())
            {
                torchClock += dt;
                torchArm.SetTime(Mathf.Repeat(torchClock, torchArm.GetAnimationClip().length));
                layers.SetInputWeight(1, torchWeight);
            }
            // 앉아서 낚시하는 동안만 하체를 땅바닥 앉기로 덮는다(앞뒤 앉기 자세와 같은 클립이라 넘어갈 때 튀지 않음).
            // 앉아 있는(앉기 반복) 동안에도 덮어 둔다. 앉은 낚시로 들어가고 나올 때마다 덮기를 켜고 끄면, 그사이 낚시 클립의
            // 의자에 앉은 엉덩이(0.5m)가 잠깐 섞여 던질 때·거둘 때 엉덩이가 들썩였다(12-08). 앉기 반복 클립과 같은 클립이라 덮어도 모습은 같다.
            bool sitLoop = current == Activity.Sit && stage == Stage.Loop;
            // 일어나는 클립(앉기 끝)이 시작되면 엉덩이가 바로 올라가야 해서 빨리 뺀다.
            sitBodyWeight = current == Activity.RodSit || sitLoop ? 1
                : Mathf.MoveTowards(sitBodyWeight, 0, dt / (current == Activity.Sit ? StandUpBlend : SitBodyBlend));
            if (sitBody.IsValid())
            {
                // 앉기 반복 클립과 같은 시간으로 맞춰 숨쉬기가 어긋나지 않게 한다.
                sitBodyClock = sitLoop ? ShownTime() : sitBodyClock + dt;
                sitBody.SetTime(Mathf.Repeat(sitBodyClock, sitBody.GetAnimationClip().length));
                layers.SetInputWeight(2, sitBodyWeight);
            }
            // 다리 골절: 서 있거나 앞으로 걸을 때만 다리를 덮는다(활동·쪼그림·옆걸음·조준 고정 자세는 그대로).
            if (limpLegs.IsValid())
            {
                float legIdle = idleWeight * (1 - steady), legWalk = moveWeight * front;
                float legs = legIdle + legWalk;
                if (!frozen && limpWalkSpeed > 0)
                    limpWalkClock += dt * Mathf.Clamp(speed / limpWalkSpeed, MinCadence, MaxCadence);
                limpIdle.SetTime(Mathf.Repeat(idleClock, Mathf.Max(.01f, limpIdle.GetAnimationClip().length)));
                limpWalk.SetTime(Mathf.Repeat(limpWalkClock, Mathf.Max(.01f, limpWalk.GetAnimationClip().length)));
                if (legs > 1e-4f)
                {
                    limpLegs.SetInputWeight(0, legIdle / legs);
                    limpLegs.SetInputWeight(1, legWalk / legs);
                }
                layers.SetInputWeight(3, limpWeight * Mathf.Clamp01(legs));
            }
            TickUpper(dt);
            TickSwap(dt);
            TickAttack(dt, !frozen && move < .5f && act <= 0 && bend < .5f);
            graph.Evaluate(0);
            TurnLegs(dt, moveWeight, frozen);
            PlaceClimb(dt);
            // 걷기·달리기 클립은 고개를 숙여 땅을 보고 걸어서, 움직이는 만큼 시선을 수평으로 들어 준다.
            LevelHead(moveWeight);
        }

        public void Dispose()
        {
            if (graph.IsValid()) graph.Destroy();
        }

        // ---- 점프·시선

        // 공중에서 무릎을 당기는 정도와 착지에서 굽히는 정도(쪼그린 클립을 섞는 몫). 점프 클립이 없어 쪼그린 클립으로 대신한다.
        // 비탈을 내려가다 잠깐 뜨는 것까지 움츠리지 않게, 공중에 AirDelay초 넘게 있어야 당기기 시작한다.
        // 점프 클립이 없어 쪼그리기 클립을 살짝 섞어 흉내 낸다. 많이 섞으면 무릎만 접힌 어색한 자세가 되어 아주 약하게만 쓴다.
        const float AirTuck = .1f, AirDelay = .15f, TuckSeconds = .2f, LandSeconds = .25f, LandIn = .06f;

        float JumpBend(float dt, bool airborne)
        {
            airTime = airborne ? airTime + dt : 0;
            airTuck = Mathf.MoveTowards(airTuck, airTime > AirDelay ? AirTuck : 0, dt / TuckSeconds);
            landTime += dt;
            float land = landTime < LandSeconds
                ? landDepth * Mathf.Min(landTime / LandIn, 1) * (1 - Mathf.SmoothStep(0, 1, landTime / LandSeconds))
                : 0;
            return Mathf.Max(airTuck, land);
        }

        // 걷기·달리기 클립은 등을 구부리고 목을 앞으로 빼 땅을 보고 걷는다(거북목). 움직이는 만큼 아래 순서로 편다.
        // 1) 윗가슴: 가슴→목 방향이 몸 앞쪽으로 ChestMaxLean보다 기울면 그 넘는 만큼 뒤로 젖힌다.
        // 2) 목: 목→머리 방향이 NeckMaxLean보다 앞으로 기울면 그만큼 뒤로 세운다(목을 뒤로 빼는 효과).
        // 3) 머리: 얼굴 앞쪽이 수평이 되게 든다(MaxHeadLift까지).
        // 얼굴 앞쪽은 처음 서기 자세(서기 클립 첫 프레임, 시선이 수평)에서 머리 뼈 기준으로 잰다.
        const float ChestMaxLean = 12f, NeckMaxLean = 5f, MaxHeadLift = 35f;

        void LevelHead(float weight)
        {
            if (!faceKnown)
            {
                if (!animator.isHuman) return;
                chestBone = animator.GetBoneTransform(HumanBodyBones.UpperChest);
                if (chestBone == null) chestBone = animator.GetBoneTransform(HumanBodyBones.Chest);
                neckBone = animator.GetBoneTransform(HumanBodyBones.Neck);
                headBone = animator.GetBoneTransform(HumanBodyBones.Head);
                if (headBone == null) return;
                var ahead = Vector3.ProjectOnPlane(animator.transform.forward, Vector3.up).normalized;
                faceLocal = Quaternion.Inverse(headBone.rotation) * ahead;
                faceKnown = true;
                return;
            }
            weight = Mathf.Clamp01(weight);
            if (weight <= 0 || headBone == null) return;
            var body = animator.transform;
            if (chestBone != null && neckBone != null) Straighten(chestBone, neckBone.position, ChestMaxLean, weight, body);
            if (neckBone != null) Straighten(neckBone, headBone.position, NeckMaxLean, weight, body);

            var face = headBone.rotation * faceLocal;
            var flat = Vector3.ProjectOnPlane(face, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) return;
            Quaternion.FromToRotation(face, flat.normalized).ToAngleAxis(out float angle, out var axis);
            if (angle > 180) angle -= 360;
            angle = Mathf.Clamp(angle, -MaxHeadLift, MaxHeadLift) * weight;
            if (Mathf.Abs(angle) < .1f || axis.sqrMagnitude < .5f) return;
            headBone.rotation = Quaternion.AngleAxis(angle, axis) * headBone.rotation;
        }

        // bone에서 tip까지가 몸 앞쪽으로 maxLean(도)보다 기울어 있으면, 넘는 만큼 몸 오른쪽 축으로 뒤로 젖힌다.
        static void Straighten(Transform bone, Vector3 tip, float maxLean, float weight, Transform body)
        {
            var up = tip - bone.position;
            if (up.sqrMagnitude < 1e-6f) return;
            // 몸 앞뒤 평면에서 위쪽과 이루는 각도(+면 앞으로 숙임).
            var side = body.right;
            var inPlane = Vector3.ProjectOnPlane(up, side);
            float lean = Vector3.SignedAngle(Vector3.up, inPlane, side);
            float excess = lean - maxLean;
            if (excess <= 0) return;
            bone.rotation = Quaternion.AngleAxis(-excess * weight, side) * bone.rotation;
        }

        // ---- 활동

        void TickActivity(float dt)
        {
            actSeconds += dt;
            var want = IsUpper(Want) ? Activity.None : Want;
            if (want != Activity.None && acts[(int)want] == null) want = Activity.None;
            // 방금 끝낸 한 번 동작을 아직 원하고 있으면(호출하는 쪽이 끝난 걸 늦게 알아챔) 없는 것으로 본다.
            if (want != finishedOnce) finishedOnce = Activity.None;
            else want = Activity.None;
            if (current == Activity.None)
            {
                actWeight = 0;
                if (want != Activity.None)
                {
                    // 다른 자세를 거쳐야 하면(눕기 → 먼저 앉기) 그 활동부터 시작한다.
                    var via = acts[(int)want].via;
                    Begin(via != Activity.None ? via : want);
                }
                if (current == Activity.None) return;
            }
            else if (want != current && want != Activity.None && Direct(current, want))
            {
                // 하던 것을 끝내지 않고 바로 넘어간다(무엇을 하든 기절·수영): 지금 자세에서 새 반복 클립으로 겹쳐 넘긴다.
                CrossTo(want, OnLadder(want) ? LadderBlend : DirectBlend);
                stage = Stage.Loop;
                shown = acts[(int)want].loop;
            }
            else if (want == Activity.GetUp && current == Activity.Faint)
            {
                // 쓰러진 자세가 서기로 섞여 빠지지 않게, 누운 채로 일어나는 클립에 이어 붙인다.
                var up = acts[(int)want];
                CrossTo(want, FaintCovered ? .01f : WakeBlend);
                stage = up.enter >= 0 ? Stage.Enter : Stage.Exit;
                shown = up.enter >= 0 ? up.enter : up.exit;
                actWeight = 1;
                actSeconds = 0;
                cutTime = -1;
            }
            // 한 번 동작(물 마시기)은 끝까지 튼다.
            else if (acts[(int)current].once) { }
            else if (want == current && stage == Stage.Exit)
            {
                // 일어나는 중에 다시 원하면 반복으로 돌아간다.
                Show(acts[(int)current].loop);
                stage = Stage.Loop;
                actTime = 0;
            }
            // 시작 클립(앉는 중 등)은 끝까지 튼 뒤에 다음으로 넘어간다(중간에 끊으면 자세가 튄다).
            else if (want != current && stage == Stage.Loop)
            {
                var next = want != Activity.None ? acts[(int)want] : null;
                if (next != null && next.via == current)
                {
                    // 앉은 채로 눕기: 앉아 있던 자세에서 누워 가는 클립으로 겹쳐 넘긴다.
                    CrossTo(want, StageBlend);
                    stage = next.enter >= 0 ? Stage.Enter : Stage.Loop;
                    shown = next.enter >= 0 ? next.enter : next.loop;
                }
                else
                {
                    var a = acts[(int)current];
                    if (a.exit >= 0) Show(a.exit);
                    stage = a.exit >= 0 ? Stage.Exit : Stage.Fade;
                    cutTime = -1;
                    actTime = 0;
                }
            }

            var act = acts[(int)current];
            float rate = stage == Stage.Loop ? Mathf.Max(0, ActivityRate) : stage == Stage.Enter && act.enterRate > 0 ? act.enterRate : act.rate;
            // 앉거나 눕는 도중에 일어나려 하면 남은 시작 클립을 빨리 튼다(중간에 끊으면 자세가 튄다).
            if (stage == Stage.Enter && (current == Activity.Sit || current == Activity.Sleep)
                && want != current && (want == Activity.None || acts[(int)want].via != current)) rate *= LeaveRate;
            float before = actTime;
            actTime += dt * rate;
            var impacts = current == Activity.Chop ? ChopImpacts : current == Activity.Mine ? MineImpacts : current == Activity.Crack ? CrackImpacts : null;
            if (impacts != null && stage == Stage.Loop && shown == act.loop) CountImpacts(impacts, before, actTime, lengths[act.loop]);
            float target = 1;
            switch (stage)
            {
                case Stage.Enter:
                    float span = Span(act.enter, act.enterFrom, act.enterTo);
                    if (actTime >= span)
                    {
                        // 시작 클립의 끝 자세(지금 ShownTime)를 남겨 두고 반복 클립으로 겹쳐 넘긴다.
                        Show(act.once ? act.exit : act.loop);
                        actTime = act.enterRate > 0 ? 0 : actTime - span;
                        // 한 번 동작은 시작(쪼그려 앉기) 다음에 본 클립을 끝까지 튼다.
                        stage = act.once ? Stage.Exit : Stage.Loop;
                    }
                    break;
                case Stage.Exit:
                    float left = Span(act.exit, act.exitFrom, act.exitTo) - actTime;
                    // 다른 자세로 돌아가는 끝 클립(누웠다 앉기)은 끝까지 다 보이고, 서는 끝 클립은 끝에서 걷기·서기로 섞여 빠진다.
                    if (act.via == Activity.None) target = Mathf.Clamp01(left / act.fade);
                    if (left <= 0)
                    {
                        if (act.via != Activity.None)
                        {
                            // 누웠다 앉은 끝 자세를 남겨 두고 앉아 있는 반복 클립으로 겹쳐 넘긴다.
                            Show(acts[(int)act.via].loop);
                            current = act.via;
                            stage = Stage.Loop;
                            actTime = 0;
                            return;
                        }
                        if (act.once) finishedOnce = current;
                        End();
                        return;
                    }
                    break;
                case Stage.Fade:
                    target = 0;
                    break;
            }
            if (stage == Stage.Fade)
            {
                actWeight = Mathf.MoveTowards(actWeight, 0, dt / (cutTime >= 0 ? CutBlend : act.fade));
                if (actWeight <= 0) End();
            }
            else actWeight = Mathf.Min(Mathf.MoveTowards(actWeight, 1, dt / act.fade), target);
        }

        // 지난 프레임과 이번 프레임 사이에 찍는 순간이 지나갔으면 센다. 한 바퀴를 넘어간 경우도 센다.
        void CountImpacts(float[] impacts, float from, float to, float length)
        {
            if (length <= 0 || to <= from) return;
            int laps = Mathf.FloorToInt(from / length);
            for (int lap = laps; lap * length < to; lap++)
                foreach (float impact in impacts)
                {
                    float at = lap * length + impact;
                    if (at > from && at <= to) ChopStrikes++;
                }
        }

        static bool Direct(Activity now, Activity next) => next == Activity.Faint || next == Activity.Swim
            || OnLadder(now) && OnLadder(next);

        // 지금 보이는 자세를 seconds초 동안 남겨 두고(from) 다른 활동으로 바꾼다.
        void CrossTo(Activity next, float seconds)
        {
            Keep(seconds);
            current = next;
            actTime = 0;
            actWeight = Mathf.Max(actWeight, .01f);
        }

        // 같은 활동 안에서 보여 줄 클립을 바꾼다. 지금 자세를 StageBlend초 동안 겹쳐 두어 툭 끊기지 않게 한다.
        // stage·actTime을 바꾸기 전에 불러야 지금 자세(ShownTime)를 제대로 남긴다.
        void Show(int clip)
        {
            if (clip == shown) return;
            if (actWeight > 0) Keep(StageBlend);
            shown = clip;
        }

        void Keep(float seconds)
        {
            from = shown;
            fromTime = ShownTime();
            fromBlend = 1;
            fromSeconds = seconds;
        }

        void Begin(Activity activity)
        {
            var act = acts[(int)activity];
            current = activity;
            actTime = 0;
            // 한 번 동작은 클립 하나(exit 구간)만 튼다.
            cutTime = -1;
            actSeconds = 0;
            // 이미 쪼그려 앉아 있으면(조리 화면을 열어 둔 동안) 앉는 클립을 건너뛰고 바로 손을 뻗는다.
            bool enter = act.enter >= 0 && !(IsFire(activity) && Crouch > .5f);
            stage = enter ? Stage.Enter : act.once ? Stage.Exit : Stage.Loop;
            shown = enter ? act.enter : act.once ? act.exit : act.loop;
            // 시작 클립이 있으면 그 첫 자세가 서 있는 자세라 금방 넘겨도 된다.
            actWeight = 0;
        }

        void End()
        {
            current = Activity.None;
            actWeight = 0;
        }

        // 시작·끝 클립에서 쓰는 구간의 길이(초).
        float Span(int clip, float start, float end) => Mathf.Max(.01f, (end > 0 ? Mathf.Min(end, lengths[clip]) : lengths[clip]) - start);

        float ShownTime()
        {
            if (stage == Stage.Fade && cutTime >= 0) return cutTime;
            var act = current != Activity.None ? acts[(int)current] : null;
            if (act != null && stage == Stage.Enter && shown == act.enter)
                return act.enterFrom + Mathf.Min(actTime, Span(act.enter, act.enterFrom, act.enterTo));
            if (act != null && stage == Stage.Exit && shown == act.exit)
                return act.exitFrom + Mathf.Min(actTime, Span(act.exit, act.exitFrom, act.exitTo));
            float length = lengths[shown];
            return stage == Stage.Loop || stage == Stage.Fade ? Mathf.Repeat(actTime, length) : Mathf.Min(actTime, length);
        }

        Act Define(Activity activity, string enter, string loop, string exit, float fade)
        {
            int loopIndex = Add(loop, -1);
            if (loopIndex < 0) return null;
            return acts[(int)activity] = new Act
            {
                enter = enter == null ? -1 : Add(enter, -1),
                loop = loopIndex,
                exit = exit == null ? -1 : Add(exit, -1),
                fade = fade,
            };
        }

        static void Trim(Act act, float enterFrom, float enterTo, float exitFrom, float exitTo, float rate)
        {
            act.enterFrom = enterFrom;
            act.enterTo = enterTo;
            act.exitFrom = exitFrom;
            act.exitTo = exitTo;
            act.rate = rate;
        }

        // ---- 클립

        // 클립을 그래프에 넣고 번호를 돌려준다. 없으면 fallback 번호(-1이면 그 동작을 뺀다).
        int Add(string name, int fallback)
        {
            if (index.TryGetValue(name, out int found)) return found;
            if (!library.TryGetValue(name, out var clip))
            {
                Debug.LogWarning("SurvivorMotion: 클립 '" + name + "'이(가) Resources/" + ClipResource + "에 없습니다."
                    + (fallback >= 0 ? " 대신 다른 클립을 씁니다." : " 이 동작은 빠집니다."));
                return fallback;
            }
            var playable = AnimationClipPlayable.Create(graph, clip);
            // 변환한 클립에는 발 IK 목표가 없어서, 켜 두면 발이 엉뚱한 곳으로 끌려간다.
            playable.SetApplyFootIK(false);
            playable.SetApplyPlayableIK(false);
            playable.Pause();
            playables.Add(playable);
            lengths.Add(Mathf.Max(.01f, clip.length));
            index[name] = playables.Count - 1;
            return playables.Count - 1;
        }

        // 한 주기에 몸이 가는 거리. 클립에 루트 이동이 없으면(제자리 클립) 기본값.
        // 클립이 원래 걷는 속도(m/s). 표에 없으면(대신 쓴 클립 등) 0 = 시계대로 튼다.
        float ClipSpeed(int clip)
        {
            var source = playables[clip].GetAnimationClip();
            return ClipTravel.TryGetValue(source.name, out float travel) ? travel / lengths[clip] : 0f;
        }

        void GaitClip(int clip)
        {
            if (clip >= 0 && !gaitClips.Contains(clip)) gaitClips.Add(clip);
        }

        // 같은 클립을 다른 시간으로 쓰려고 그래프에 한 번 더 넣는다(이름 사전에는 넣지 않음).
        int Copy(int clip)
        {
            var playable = AnimationClipPlayable.Create(graph, playables[clip].GetAnimationClip());
            playable.SetApplyFootIK(false);
            playable.SetApplyPlayableIK(false);
            playable.Pause();
            playables.Add(playable);
            lengths.Add(lengths[clip]);
            return playables.Count - 1;
        }

        static void LoadLibrary()
        {
            if (library != null) return;
            library = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);
            foreach (var clip in Resources.LoadAll<AnimationClip>(ClipResource)) library[clip.name] = clip;
            // 모델 FBX에 같이 든 클립(Idle, Walk, Run, Swim). 이름이 겹치지 않아 그대로 넣는다.
            foreach (var clip in Resources.LoadAll<AnimationClip>(ModelResource))
                if (!clip.name.StartsWith("__")) library[clip.name] = clip;
            LoadFarmClips();
        }
    }
}
