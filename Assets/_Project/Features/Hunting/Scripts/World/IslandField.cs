using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    public sealed partial class IslandField : MonoBehaviour, IInventorySection, ISurvivalStatus
    {
        [SerializeField] private Transform _landscape, _player;
        [SerializeField] private Transform[] _rabbits;
        // Walkable ground and what blocks the way (trees, rocks). The island's own meshes are put on these layers at start;
        // in another level, put its ground and obstacles on them or choose its layers here. See HuntWorld.
        [SerializeField] private LayerMask _groundLayers = 1 << GroundLayer, _obstacleLayers = 1 << ObstacleLayer;
        const int GroundLayer = WorldLayers.Ground, ObstacleLayer = WorldLayers.Obstacle;
        [Header("시야 제한 (통합기획서 9-2, V-03 · 수치 임시)")]
        [Tooltip("낮에 보이는 거리(m). 이 거리의 75%까지 또렷하고, 그 밖은 서서히 어두워진다.")]
        [SerializeField, Min(1f)] private float _sightRadius = 22;
        [Tooltip("밤에 보이는 거리(m). 횃불을 들면 TorchSight만큼 넓어진다.")]
        [SerializeField, Min(1f)] private float _nightSightRadius = 12;
        [SerializeField, Min(0f)] private float _torchSight = 5;
        [Tooltip("시야 밖 어둠의 진하기(0 = 끔).")]
        [SerializeField, Range(0f, 1f)] private float _sightDarkness = .8f;
        // 시드 섬처럼 동물 자리를 알려 주는 쪽(IWildlifeHabitat). 넣으면 장면에 미리 둔 토끼·쥐 대신
        // WildlifeSpawner가 플레이어 근처 서식지에 가끔 한 마리씩 내보내고, 잡은 토끼를 같은 수로 채우지 않는다.
        [SerializeField] private MonoBehaviour _habitatBehaviour;
        // 허리에 매단 짐승을 E 길게로 내려 바로 손질하는 기능(퀵슬롯이 없는 사냥 테스트 씬만). 건축과 같이 쓰면 E(이어 짓기)와 겹쳐서 끌 수 있게 둔다.
        [SerializeField] private bool _butcherFromBelt = true;
        IWildlifeHabitat habitat;
        WildlifeSpawner wildlife;
        Transform ratRoot;
        int ratCount;
        // 장면에 토끼가 하나도 없을 때(서식지 모드) 새 토끼의 크기. 사냥 테스트 씬의 토끼와 같다.
        const float DefaultHareScale = 1.4f;
        HuntWorld world;
        // 생존자 클립 재생(휴머노이드). 이동·활동 클립 위에 Archer가 활·손 자세를 얹는다.
        SurvivorMotion playerMotion;
        SurvivorMotion.Activity motionActivity;
        SurvivorMotion.Style motionMood;
        // 줍기 중 쪼그린 정도(0~1). PosePickUp이 정하고 다음 프레임 클립에 쓴다.
        float motionCrouch;
        // 시작·끝 클립(앉기·일어나기 등)이 도는 중이라 움직일 수 없으면 true.
        bool motionHold;
        // 한 번 하는 동작(손으로 물 마시기·먹기·물 뜨기·토하기·장작 넣기·꼬치·열매 따기·횃불 켜기). 클립이 한 번 돌고 끝나면 None.
        SurvivorMotion.Activity oneShot;
        bool oneShotShown;
        // 모닥불 세트를 설치하는 중(나무를 비벼 불 피우는 동작을 보임).
        bool kindling;
        readonly List<FieldRat> rats = new List<FieldRat>();
        // 멧돼지(적대 동물)와 생존자 체력. 체력은 팀 시스템이 생기기 전까지 쓰는 최소 구현(SurvivorHealth).
        readonly List<FieldBoar> boars = new List<FieldBoar>();
        Transform boarRoot;
        int boarCount;
        // 생존 수치표. 비워 두면 기본값(SurvivalTuning.CreateDefault)을 쓴다.
        [SerializeField] private SurvivalTuning _survivalTuning;
        // 체력·스태미나·포만감·수분·체온·병은 Survival 기능의 SurvivorVitals가 맡는다. 여기서는 입력·알림·연출만 다룬다.
        // 플레이어 조작이 Features/Player로 옮겨 가기 전까지 Hunting에서 Survival을 직접 쓴다(임시).
        SurvivorVitals vitals;
        SurvivorVitals Vitals => vitals ??= new SurvivorVitals(_survivalTuning != null ? _survivalTuning : SurvivalTuning.CreateDefault());
        SurvivorHealth Health => Vitals.Health;
        SurvivorStamina Stamina => Vitals.Stamina;
        SurvivorHunger Hunger => Vitals.Hunger;
        SurvivorThirst Thirst => Vitals.Thirst;
        SurvivorTemperature Warmth => Vitals.Warmth;
        SurvivorStatusEffects Effects => Vitals.Effects;
        // 출혈 중 바닥에 남는 핏자국(A-07). 딛고 설 수 있는 면(standMask)에만 묻는다.
        BloodTrail bloodTrail;
        // 손질한 자리에 남는 뼈와 피 웅덩이.
        CarcassRemains remains;
        // 날씨는 Core의 WorldWeather가 정한다. 여기서는 지붕·쉼터 안인지와, 마지막으로 알린 날씨만 기억한다.
        const float RoofFrom = 1.6f, WallFrom = 1.3f, RoofCheckEvery = .25f, WeatherTellAfter = 3;
        CoverKind cover;
        // 폭풍우에 횃불이 꺼져 가거나 꺼진 것을 이미 알렸는지.
        bool torchGuttering, torchOut;
        float roofCheck, weatherSame;
        WeatherKind weatherSeen = WeatherKind.Clear, weatherTold = WeatherKind.Clear;
        // 이보다 가까운 모닥불이 폭풍우에 꺼져 갈 때만 미리 알린다(m).
        const float FireTellRange = 20;
        // 이 거리 안에 타고 있는 모닥불이 있으면 몸이 데워진다(m, 임시).
        const float WarmRadius = 4;
        // ---- 물 뜨기·휴식 (휴식 배율은 SurvivalTuning)
        // 섬 생성 쪽이 알려 주는 바다·연못. 없는 씬에서는 물을 뜰 수 없다.
        IWaterMap waterMap;
        const float SwimEnterDepth = 1.25f, SwimExitDepth = .95f, SwimSpeed = 2.2f;
        const float SurfaceSwimDepth = 1.08f, DiveFloorClearance = .15f;
        // Ctrl을 떼면 몸이 FloatSpeed로 서서히 떠오르고, Space를 누르면 RiseSpeed로 빨리 올라간다.
        // 지치면(스태미나 0) 잠수할 수 없고(떠오르기만 함) 헤엄 속도도 ExhaustedSwimScale만큼 준다.
        const float DiveSpeed = 1.4f, FloatSpeed = .35f, RiseSpeed = 1.6f, SurfaceReturnSpeed = 3f, ExhaustedSwimScale = .5f;
        // 발이 수면에서 이만큼(SurfaceSwimDepth + 이 값) 넘게 내려가면 머리가 잠긴 것으로 본다(스태미나를 숨처럼 쓴다).
        const float UnderwaterMargin = .3f;
        bool swimming, underwater;
        // 수면에서 발까지의 목표 깊이(m). Ctrl로 늘리고, 떼면 서서히(Space면 빨리) 줄어든다.
        float swimDepth;
        float swimSurface, swimWeight, swimDrive;
        float diveBlend;
        // 잠수할 때 몸을 앞으로 숙이는 각도(도). 앞으로 헤엄 클립(Kevin Swim01_Forward)이 이미 수평(74~88°)이라 조금만 더 숙인다.
        const float DiveLean = 30f;
        WaterKind waterHere;
        // 물가에서 이만큼 안이면 뜰 수 있다(m). 손으로 떠 마시면 그릇 반 잔만큼.
        const float WaterReach = 1.2f, HandSip = .5f;
        RestPose rest;
        int restHits;
        // 앉은 순간 몸 방향(도)과, 앉은 채 활을 겨눌 수 있는 한쪽 각도(도). 이보다 돌리면 앉은 다리·허리 위로 상체가 꼬인다.
        float seatYaw;
        const float SeatAimArc = 60;
        bool Resting => rest != RestPose.None;
        // 허기가 낮아졌다는 알림을 한 번만 하려고 지난 단계를 기억한다(0 보통, 1 배고픔, 2 굶주림).
        int hungerStage;
        // 저체온으로 체력이 줄기 시작한 것을 알렸는지. 멎으면 다시 false.
        bool coldHurtTold;
        // 퀵슬롯으로 드는 횃불(아이템).
        SurvivorTorch torch;
        // ---- 근접 전투·창 낚시 (돌 창, R&D 10번. 돌칼·방패는 12-08 삭제)
        SurvivorBlade blade;
        // 물가 얕은 물에서 헤엄치는 물고기(창 낚시).
        FishSchool fishSchool;
        // 3인칭 조작으로 고정한다(쿼터뷰 안 씀). 시점 전환 키(V)는 12-28에 없앴다.
        static readonly bool ThirdPersonOnly = true;
        // 12/4 기획 변경으로 탑뷰로 시작했었다(true면 탑뷰, false면 3인칭 백뷰로 시작).
        // 탑뷰에서 A/D는 옆걸음 대신 몸을 그쪽으로 돌린 뒤 몸 앞쪽으로 걷는다.
        // 12/8: 기본 시점을 다시 3인칭 백뷰로.
        static readonly bool TopViewStart = false;
        // 휘두르는 중이면 지난 시간(초), 아니면 음수.
        float swingTime = -1;
        // 들이받혔을 때: 밀려나는 속도(줄어듦)와 조작이 안 되는 남은 시간. KnockDistance를 KnockSeconds 동안 밀려난다.
        const float KnockDistance = 4, KnockSeconds = .6f, GoreHop = 3.5f;
        Vector3 knock;
        // 이번에 밀려나는 거리(m). 멧돼지 돌진은 1.6m, 늑대 물기는 더 짧다(Gore의 push 길이로 정함).
        float knockDistance = KnockDistance;
        // 맞았을 때 생존자 몸을 붉게 깜빡인다. 체력의 Flash(맞은 직후 1 → 0)가 올라가면 시작한다.
        HitFlash playerFlash;
        float lastHitFlash;
        float stunned;
        // 기절·치료·경직은 기존 무릎 꿇기 자세를 쓴다.
        float injuryKneel;

        // ---- 출혈 치료 (H 길게, 통합기획서 6-4)
        // 붕대: 출혈이 즉시 멈춘다. 붕대가 없으면 소금물 한 그릇으로 씻어 남은 시간을 절반으로(출혈마다 한 번).
        const float BandageSeconds = 1.5f, WashSeconds = 2, SplintSeconds = 2;
        static readonly ResourceCost[] SplintCosts = { new ResourceCost(ResourceType.Splint, 1) };
        static readonly ResourceCost[] BandageCosts = { new ResourceCost(ResourceType.Bandage, 1) };
        // 상처를 씻는 데 쓰는 소금물(그릇 또는 코코넛 껍데기에 담긴 것).
        ResourceType washItem = ResourceType.MedicalSaline;
        // 생존자 오브젝트의 가방. 없는 씬(HuntingTest)에서는 출혈을 치료할 수 없고 쉬어서 줄인다.
        IResourceStore supplies;
        // 퀵슬롯(손에 든 것). 있으면 활은 퀵슬롯에서 활을 들었을 때만 쓰고, 쏠 때마다 화살을 하나 쓴다.
        // 없는 씬(HuntingTest)은 예전처럼 Q로 메고 꺼내며 화살이 끝없다.
        IHeldItem heldItem;
        IHungTools hungTools;
        SurvivorPack pack;
        readonly ToolSwap toolSwap = new ToolSwap();
        // 손에 든 무기가 닳는 것(12-14). 퀵슬롯이 없는 씬(HuntingTest)에서는 null이고 닳지 않는다.
        IHeldWear heldWear;
        // 신은 신발이 걸은 거리로 닳는 것(12-14). 장비 칸이 없는 씬에서는 null.
        IFootwear footwear;
        ITravelWear travelWear;
        static readonly ResourceCost[] ArrowCost = { new ResourceCost(ResourceType.Arrow, 1) };
        bool treating, treatByWash, treatSplint;
        // 가방 창에서 시작한 치료: 좌클릭을 누르고 있지 않아도, 손에 들지 않아도 이어진다(이동 키·피격으로 그만둠).
        bool treatFromBag;
        float treatTime;
        // 처음 선 자리. 본진 모닥불이 없는 씬에서는 기절 뒤 여기서 깨어난다.
        Vector3 spawnPoint;
        bool spawnKnown, snapCamera;
        bool wasFainted;
        // 뛰고 있으면 멧돼지가 소리로 알아챈다.
        bool playerRunning;
        // 멧돼지는 크고 무거워서 손질이 더 오래 걸린다.
        const float BoarButcherSeconds = 4;
        // Squirrels and birds on the bare trees.
        TreeCritters critters;
        // Meat, hides and feathers from butchering, and the campfire where meat is roasted.
        // camp는 본진 모닥불(알림·남은 수 표시도 맡음), camps는 본진과 모닥불 세트로 새로 피운 모닥불 전부.
        Camp camp;
        readonly List<Camp> camps = new List<Camp>();
        CampfireBuilder campfireBuilder;
        // 12-10 사용자: 섬 시작 구역에는 비행기·기장 말고 아무것도 두지 않는다 → 섬(서식지가 있는 씬)에서는 본진 모닥불을 보이지 않게 치운다.
        // 알림·남은 수 표시는 그대로 본진 모닥불(camp)이 맡는다. 다시 두려면 켠다.
        [SerializeField] private bool _homeCampfireOnIsland;
        // 모닥불 가운데끼리 이보다 가까우면 돌 고리가 겹친다(m, 고리 지름 약 .75m).
        const float CampfireOverlap = .8f;
        // 다 피운 뒤 몸을 불 가운데서 이만큼(m) 떨어진 곳으로 뺀다(불 둘레 Camp.FireBlock .5m 밖).
        const float FireStepBack = .8f;
        // Butchering: the shot body within reach or being cut up, how long it has been cut, and how far down on one knee.
        object carcass;
        bool butchering, butcherWalked;
        float butcherTime, butcherKneel, butcherApproach;
        Vector3 butcherPoint;
        // F held this long, once on one knee, cuts a body up. The survivor first steps to within ButcherReach of it.
        const float ButcherSeconds = 2, ButcherReach = .55f, ButcherKneelSeconds = .45f;
        // Putting down: a tap of G drops the last one hung, holding G keeps dropping one every DropRepeat seconds after DropHold.
        // A rabbit is let go with a small push forward so it lands in front of the feet, where it can be seen and picked up.
        const float DropHold = .5f, DropRepeat = .3f, DropPush = 1.2f, DropLift = .4f;
        float dropTimer;

        enum HareState { Idle, Walk, Run, Graze, Turn, Leap, Dead }

        // Matches the clips built by work/rabbit_gait.py. takeoff/touchdown are clip phases;
        // lead/tail are the shares of the distance covered while the feet are on the ground.
        // crouch/air/settle are seconds, so a leap keeps its speed while the clip plays each part at its own rate.
        sealed class LeapStyle
        {
            public int clip;
            public float crouch, air, settle, takeoff, touchdown, lead, tail, height, reach;
        }
        static readonly LeapStyle LongLeap = new LeapStyle
            { clip = 3, crouch = .09f, air = .40f, settle = .05f, takeoff = .20f, touchdown = .80f,
                lead = .0955f, tail = .0815f, height = .28f, reach = 1.57f };
        // The shorter, slower version used to hop down from a rock.
        static readonly LeapStyle DropLeap = new LeapStyle
            { clip = 3, crouch = .12f, air = .37f, settle = .07f, takeoff = .20f, touchdown = .80f,
                lead = .14f, tail = .12f, height = .24f, reach = 1.07f };
        static readonly LeapStyle HighLeap = new LeapStyle
            { clip = 4, crouch = .18f, air = .42f, settle = .12f, takeoff = .28f, touchdown = .78f, height = .30f };
        const int GrazeClip = 5;
        const float GrazeSeconds = 3.75f;
        // What a hit adds to the ragdoll: kept running speed, push along the arrow, a small hop, and a blow where it struck.
        // RollSpin (radians per second) starts the roll onto its side.
        const float KeptSpeed = .7f, KnockSpeed = 1.8f, KnockHop = .6f, KnockImpulse = .8f, RollSpin = 8;
        // A new rabbit appears this long after a kill, away from the player and out of view when possible.
        const float SpawnSeconds = 6, SpawnRetry = .5f, SpawnDistance = 9, SpawnMinHeight = .3f;
        const int SpawnSamples = 60, HiddenTries = 10;
        // Bodies stay on the island up to this many; see ClearBodies.
        const int MaxBodies = 20, MaxBodiesHard = 30;
        // A living animal that keeps failing to move this long is put on the nearest open ground, searched in rings out to 1.6m (UnwedgeRings x UnwedgeStep).
        const float StuckSeconds = 1.5f, UnwedgeStep = .2f;
        const int UnwedgeRings = 8, UnwedgeSpokes = 12;
        // Seen from this far out at this height, a trunk's sides block every way in (see Enclosed).
        const float EncloseReach = .8f, EncloseHeight = .15f;
        // How deep an arrow sinks past the point where it meets a rat.
        const float RatPierce = .05f;
        // Rats are carried by the tail, apart from the rabbits: where they hang (right, up, forward from the hips), outside the thighs.
        const int RatCapacity = 4;
        // On the belt a rat is fastened by its trunk: how far below the belt its middle sits, how far out from the hip,
        // and which way its head points (right, up, forward from the hips).
        static readonly Vector3 RatTuck = new Vector3(0, -.10f, 0), RatHang = new Vector3(0, -1, .15f);
        const float RatOut = .03f;
        static readonly Vector3[] RatPlaces =
        {
            new Vector3(.27f, .05f, -.08f), new Vector3(-.27f, .05f, -.08f),
            new Vector3(.25f, .05f, .12f), new Vector3(-.25f, .05f, .12f),
        };
        // Squirrels and birds on the belt: how many, and where, relative to the hips like Belt.Places
        // (back middle between the two rabbits, then front left, front right and front middle). They hang by tail or feet without physics.
        const int CritterCapacity = 4;
        static readonly Vector3[] CritterPlaces =
        {
            new Vector3(0, .05f, -.25f), new Vector3(.18f, .05f, .20f),
            new Vector3(-.18f, .05f, .20f), new Vector3(0, .05f, .24f),
        };
        // An arrow that lands within ScareRadius of a living animal sends it running; rabbits keep running at least this long.
        const float ScareRadius = 3.5f, HareScareSeconds = 2.5f;
        // 사슴은 겁이 많아 화살·창이 더 멀리 떨어져도 달아난다.
        const float DeerScareRadius = 10;

        sealed class Hare
        {
            public Transform body;
            public Ragdoll ragdoll;
            public FieldMotion motion;
            public HareState state;
            public Vector3 heading, leapFrom, leapTo;
            public LeapStyle leap;
            public bool perched;
            public int action = GrazeClip;
            public float timer, clock, speed, phase;
            public float leapWait, ledgeWait, takeoffY, touchdownY, actionTime, actionWeight;
            public float deadTime, stuck, scare, calm;
            public CornerWatch corner;
            public Vector3 scareFrom;
            public bool settled;
            public Vector3 velocity;
            // 로컬 멀티: 방장이 붙인 번호와, 참가자 화면에서 따라갈 방장 쪽 위치(IslandField.Net.cs).
            public long netId;
            public Vector3 netPos;
            public Quaternion netRot;
            public bool netSet;
            // 농사·목축(IslandField.Livestock): 가축 표시와 먹으러 가는 자리.
            public Tamed tame;
            public Vector3? goal;
        }

        sealed class Spawn
        {
            public float wait;
            public int tries;
        }

        sealed class Arrow
        {
            public Transform body;
            public Vector3 tip, velocity;
            public bool stuck;
            // 로컬 멀티: 다른 사람이 쏜 화살(보이기만, 맞혀도 판정하지 않음). 박히면 life초 뒤 사라진다.
            public bool ghost;
            public float life;
            public Hare hare;
            public FieldRat rat;
            public FieldBoar boar;
            public FieldWolf wolf;
            public FieldDeer deer;
            public FieldWolfPup pup;
            // 나무·바위·땅에 박힌 자리(IslandField.StuckGear). 짐승에 박혔으면 null.
            public Perch perch;
        }

        // 걷기·달리기 속도와 조준하며 걷는 속도. 카메라 값은 FollowCamera에 있다.
        // 기획서 5장은 4m/s·7m/s(임시)지만, 1.75m 사람 모델로는 다리가 초당 3번씩 헛돌아 종종걸음이 된다.
        // 모델을 키우지 않고 걸음 박자가 자연스러운 속도로 낮췄다(걷기 약 1.7회/초, 달리기 약 2회/초).
        const float WalkSpeed = 2.6f, RunSpeed = 5.6f;
        // 커서가 몸에서 이만큼(m) 안에 있으면 몸을 돌리지 않는다(발밑에서 빙글빙글 돌지 않게).
        const float CursorDeadZone = .4f;
        const float AimWalkSpeed = 1.1f;
        const float ArrowSpeed = 55, WeakShot = .6f, AimRange = 130, SeaLevel = -.21f, ShotMemory = .4f;
        // 탄도: 십자선은 ZeroRange m에 영점이 맞아 있다(그 안은 십자선 그대로 꽂힘). 더 멀면 중력만큼 떨어지고,
        // 공기 저항(속도 제곱에 비례, ArrowDrag)으로 느려진다. 생존자에게서 MaxArrowRange m를 넘은 화살은 사라져 맞지 않는다.
        const float ZeroRange = 15, ArrowDrag = .001f, MaxArrowRange = 120;
        // 낙차 보정선을 그릴 거리(m). 조준할 때 십자선 아래 가로선으로 보인다. 닿지 못하는 거리는 그리지 않는다.
        static readonly float[] DropMarks = { 25, 50, 100 };
        static readonly string[] DropLabels = { "25", "50", "100" };
        readonly Vector2[] dropMarkAt = new Vector2[DropMarks.Length];
        readonly bool[] dropMarkShown = new bool[DropMarks.Length];
        GUIStyle dropStyle;
        // The bow never turns toward a point closer ahead of the chest than AimNear.
        // A shot needs its target at least ShotNear past the arrow tip; otherwise it flies straight along the arrow.
        const float AimNear = 1.8f, ShotNear = .3f;
        const int MaxArrows = 40;
        // Picking up a rabbit: how close it has to be, and how long each part takes.
        const float PickRange = 1.4f, PickHeight = .8f;
        // 12-23 사용자: 모두 2.7초이던 것을 1.5초로 줄였다.
        const float KneelSeconds = .4f, GripSeconds = .15f, RiseSeconds = .5f, TieSeconds = .45f;
        // Where the ears should be, seen from the survivor, and the walk to get there.
        const float EarsAhead = .61f, EarsAside = .16f, ApproachSpeed = 1.5f, ApproachLimit = 1.5f;
        // Lowest the hand goes, and where it holds the rabbit after standing up and while tying it on (right, up, forward).
        const float HandClearance = .05f;
        static readonly Vector3 CarryAt = new Vector3(.30f, 1.08f, .30f), TieAt = new Vector3(.42f, 1.0f, .02f);
        // Rabbits run when the player comes within HareAlarm and settle down again beyond HareSafe.
        const float HareAlarm = 2.6f, HareSafe = 4.5f;
        // Faster than the player's sprint.
        const float HareWalkSpeed = .5f, HareRunSpeed = 4.4f;
        // Ground covered by one clip cycle at model scale 1 (see work/rabbit_gait.py).
        const float HareWalkStride = .24f, HareRunStride = .75f;
        // Run phase where the hind feet have just landed; leaps start and end here.
        const float HareGather = .36f;
        const float HareNose = .22f, HareMouth = .21f;
        // Rock tops a rabbit can jump onto: height above its feet, and the flat room needed around the landing point.
        const float LedgeMin = .08f, LedgeMax = .6f, LedgeRoom = .09f;
        const float GrassBladeWidth = .06f, GrassReach = .25f;
        readonly Dictionary<Vector2Int, List<Vector3>> grass = new Dictionary<Vector2Int, List<Vector3>>();
        Mesh solidScenery;

        readonly List<Hare> hares = new List<Hare>();
        readonly List<Spawn> spawns = new List<Spawn>();
        Transform warren;
        PhysicsMaterial fur;
        Vector3 hareScale;
        Archer archer;
        Belt belt;
        // Rabbits on the belt, in the order they were hung.
        readonly List<Hare> carried = new List<Hare>();
        Hare nearby, picked;
        // The rat being picked up, the one within reach, and the rats on the belt.
        FieldRat nearbyRat, pickedRat;
        readonly List<FieldRat> carriedRats = new List<FieldRat>();
        // Rabbits and rats in the order they were hung, so G always takes off the last one.
        readonly List<object> hungOrder = new List<object>();
        // The squirrel or bird being picked up, the one within reach, and those on the belt.
        TreeCritters.Critter nearbyCritter, pickedCritter;
        readonly List<TreeCritters.Critter> carriedCritters = new List<TreeCritters.Critter>();
        bool Picking => picked != null || pickedRat != null || pickedCritter != null;
        Vector3 PickTarget => picked != null ? picked.ragdoll.Ears : pickedRat != null ? pickedRat.TailTip : TreeCritters.Grip(pickedCritter);
        // Set when the bow touched a tree or rock while aiming; cleared when the right button is let go.
        bool aimBlocked;
        float pickTime, approachTime, kneelNow;
        Vector3 pickFacing = Vector3.forward, gripPoint;
        bool kneeling, gripped, hung;
        readonly List<Arrow> arrows = new List<Arrow>();
        bool aiming, cursorLocked;
        Camera view;
        Material paint;
        // Third-person camera; swap it for another that gives a heading (Yaw), a Camera (View) and a Reach.
        FollowCamera cam;
        NeedVision needVision;
        float runBlend;
        float blend, shotWanted;
        // 점프: 위로 가는 속도(아래로 떨어지면 음수). 생존자 몸(CharacterController)이 Move로 실제로 오르내린다.
        // 높이 1m, 체공 약 .7초. 떨어질 때는 같은 중력으로 점점 빨라지고, 아주 높은 데서는 MaxFallSpeed에서 더 빨라지지 않는다.
        const float JumpHeight = 1f, JumpGravity = 16, MaxFallSpeed = 18;
        float liftSpeed;
        // 뛰어오른 자리의 발 높이(카메라가 점프 동안 이 높이를 기준으로 봄). 땅에 있으면 null.
        float? jumpBase;
        // 이보다 느리게 내려와 닿으면(계단·비탈) 무릎을 굽히지 않는다(m/s).
        const float LandSoftSpeed = 2.5f;
        bool bodyGrounded = true;
        // 비탈 한도(SlopeLimit)보다 가파른 면에 닿아 미끄러지는 중인지와 그 면의 법선. 미끄러지는 동안은 땅이 아니라서 다시 뛸 수 없다.
        // CharacterController는 가파른 면에 닿아도 CollisionFlags.Below를 켜서, 예전에는 돌산 옆면에서 점프를 반복해 올라갈 수 있었다(12-15).
        bool sliding;
        Vector3 slideNormal = Vector3.up;
        // 미끄러지는 면에서 서 있을 수 있는 가장 가파른 경사(도). 미끄러지는 속도는 이 경사에서 가장 느리다.
        float slideFrom = SlopeLimit;
        // 미끄러지는데 거의 내려가지 못한 시간(초). 작은 턱·틈에 걸리면 이 시간만큼 면 바깥쪽으로 세게 민다.
        float slideStuck;
        // 미끄러지다 설 수 있는 면에 닿은 채 지난 시간(초). SlideSettleSeconds가 되어야 선 것으로 본다.
        float slideSettle;
        CharacterController body;
        // 몸이 Move 중에 실제로 닿은 발밑 면(미끄러짐 판정).
        BodyContact bodyContact;
        bool Airborne => !bodyGrounded || liftSpeed > 0;
        // 공중에서 가장 높았던 발 높이(낙하 데미지). 땅·물·사다리에서는 null.
        float? fallTop;

        static void EnsureModel(Transform holder, string model)
        {
            if (holder.childCount == 0)
                Instantiate(Resources.Load<GameObject>("Hunting/Models/" + model), holder, false);
        }

        void Start()
        {
            // 구조물에서 떨어진 것(박치기 바위 둥지)에 맞으면 다친다(12-16).
            WorldHazards.Impact += OnWorldImpact;
            // 늑대 굴 우두머리 번호(참가자 화면에서 같은 늑대를 우두머리 모습으로).
            GimmickStates.Changed += OnGimmickChanged;
            HookStew();
            Spoilage.InMyBag += OnFoodSpoiled;
            GimmickCutscene.IntroStarted += OnIntroStarted;
            GimmickCutscene.Subject = CutsceneSubject;
            // 기절하면 가운데 상자로 보이게(UI 기능이 읽음).
            FaintScreen.Source = FaintInfo;
            FaintScreen.Revive = AskRevive;
            // E 대상은 이 몸의 정면 기준으로 고른다(12-11, Core InteractFacing).
            InteractFacing.SetBody(_player);

            // landscape is the island; another level leaves it empty and brings its own colliders on the hunting layers.
            if (_landscape) EnsureModel(_landscape, "Island");
            // 생존자 모델은 플레이어 기능의 휴머노이드 모델(Resources/Player/Survivor_Male)을 쓴다. 다른 사람 아바타도 같은 모델.
            if (_player.childCount == 0) SurvivorBody.Create(_player);
            var playerModel = _player.GetChild(0);
            foreach (var rabbit in _rabbits) EnsureModel(rabbit, "FieldRabbit");
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.57f, .61f, .66f);
            paint = new Material(Resources.Load<Shader>("Hunting/Shaders/IslandPaint"));
            foreach (var renderer in GetComponentsInChildren<Renderer>())
                renderer.sharedMaterial = paint;
            // 위에서 칠한 섬 재질 대신 생존자 재질(URP Lit)을 다시 입힌다.
            SurvivorBody.Dress(playerModel.gameObject);
            // Island only: colliders for its shore and for its trees and rocks (without the grass), on the hunting layers.
            if (_landscape)
                foreach (var part in _landscape.GetComponentsInChildren<MeshFilter>())
                {
                    if (part.name != "Shore" && part.name != "PinesStonesAndGrass") continue;
                    var collider = part.gameObject.AddComponent<MeshCollider>();
                    if (part.name == "Shore")
                    {
                        collider.sharedMesh = part.sharedMesh;
                        part.gameObject.layer = GroundLayer;
                    }
                    else
                    {
                        collider.sharedMesh = solidScenery = SplitGrass(part.transform, part.sharedMesh);
                        part.gameObject.layer = ObstacleLayer;
                    }
                }
            Physics.SyncTransforms();
            // 레이어 28·29는 이름이 없어서 Inspector에 "Nothing"으로 보이고, 실수로 저장되면 0이 된다. 그럴 때는 기본 레이어를 쓴다.
            if (_groundLayers == 0)
            {
                Debug.LogWarning("IslandField: Ground Layers가 비어 있어 기본 레이어 " + GroundLayer + "을 씁니다.");
                _groundLayers = 1 << GroundLayer;
            }
            if (_obstacleLayers == 0)
            {
                Debug.LogWarning("IslandField: Obstacle Layers가 비어 있어 기본 레이어 " + ObstacleLayer + "을 씁니다.");
                _obstacleLayers = 1 << ObstacleLayer;
            }
            world = new HuntWorld(_groundLayers, _obstacleLayers);
            // 생존자가 딛고 설 수 있는 것: 지면, 바위·나무 같은 장애물, 기본(0) 레이어의 건축물.
            standMask = _groundLayers | _obstacleLayers | 1;
            bloodTrail = new BloodTrail(standMask);
            remains = new CarcassRemains(standMask);
            Ground(_player);
            Settle(_player);
            SetUpBody();
            playerMotion = new SurvivorMotion(playerModel.gameObject);
            playerMotion.Tick(0, Vector3.zero, 0, 0, true);
            selfRagdoll = SurvivorRagdoll.Create(_player, playerModel.gameObject, turnRoot: true);
            playerFlash = new HitFlash(playerModel.gameObject, new Color(1, .18f, .12f, .9f));
            archer = new Archer(_player, paint);
            pack = SurvivorPack.Of(_player);
            belt = new Belt(_player, paint);
            fur = new PhysicsMaterial("Fur") { dynamicFriction = .45f, staticFriction = .6f, bounciness = 0 };
            // Small bodies need finer physics steps than the default.
            Time.fixedDeltaTime = .01f;
            // Remembered here because the scene rabbits can be cleared later.
            if (_rabbits.Length > 0)
            {
                warren = _rabbits[0].parent;
                hareScale = _rabbits[0].localScale;
            }
            else
            {
                warren = new GameObject("Rabbits").transform;
                warren.SetParent(transform, false);
                hareScale = Vector3.one * DefaultHareScale;
            }
            for (int i = 0; i < _rabbits.Length; i++)
            {
                var t = _rabbits[i];
                // 참가자 화면의 동물은 방장이 보내 준 것만 둔다.
                if (RemoteWildlife)
                {
                    Destroy(t.gameObject);
                    continue;
                }
                Ground(t);
                Settle(t);
                AddHare(t, i * .57f).timer = .24f + i * .29f;
            }
            SpawnRats();
            SpawnBoars();
            SpawnWolves();
            SpawnDeer();
            SpawnPupRoot();
            // Island only: its bare trees are marked in the model; another level places CritterTree components instead.
            if (_landscape) CritterTree.FromMarkers(_landscape);
            critters = new TreeCritters(this, transform, paint, fur);
            camp = MakeCamp();
            if (_habitatBehaviour != null && !_homeCampfireOnIsland) camp.Retire();
            else AddCamp(camp);
            habitat = _habitatBehaviour as IWildlifeHabitat;
            if (_habitatBehaviour != null && habitat == null)
                Debug.LogWarning("IslandField: Habitat Behaviour가 IWildlifeHabitat가 아니어서 무시합니다.", this);
            if (habitat != null && !RemoteWildlife) wildlife = new WildlifeSpawner(this, habitat);
            waterMap = _habitatBehaviour as IWaterMap;
            if (waterMap == null)
                foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                    if (behaviour is IWaterMap map)
                    {
                        waterMap = map;
                        break;
                    }
            supplies = _player.GetComponent<IResourceStore>();
            heldItem = _player.GetComponent<IHeldItem>();
            hungTools = _player.GetComponent<IHungTools>();
            heldWear = _player.GetComponent<IHeldWear>();
            footwear = _player.GetComponent<IFootwear>();
            travelWear = _player.GetComponent<ITravelWear>();
            camp.Store = supplies;
            torch = new SurvivorTorch(transform, paint);
            blade = new SurvivorBlade(transform, paint);
            rodView = new SurvivorRod(transform, paint);
            if (waterMap != null) fishSchool = new FishSchool(waterMap, transform, paint);
            MakePackCritters();
            ChoppableLandmarks.Felled += OnLandmarkFelled;
            HookFishSchool();
            campfireBuilder = new CampfireBuilder(this);
            Facilities.Register(FacilityKind.Campfire, campfireBuilder);
            RegisterLadder();
            RegisterTorch();
            if (heldItem != null) archer.StowNow();
            view = Camera.main;
            if (view)
            {
                view.backgroundColor = new Color(.62f, .82f, .93f); // sky, now that the horizon is visible
                cam = new FollowCamera(view, _player, world);
                // 12/3 결정: 3인칭 조작으로 고정(V는 탑뷰 ↔ 백뷰). 쿼터뷰로 돌아가려면 ThirdPersonOnly를 false로.
                if (ThirdPersonOnly && TopViewStart) cam.StartTop(_player.eulerAngles.y);
                else if (ThirdPersonOnly) cam.StartThird(_player.eulerAngles.y);
                cam.Follow(1, 0, 0, pickFacing);
            }
        }

        // Sample from above the actual mesh so animals can also use high ridges.
        // The campfire goes on open, level ground a few steps in front of where the survivor starts.
        // A campfire spot in the scene takes precedence.
        Camp MakeCamp()
        {
            var placed = Spots(HuntSpot.Kind.Campfire);
            if (placed.Count > 0 && LandHit(placed[0].Item1, out var at0)) return new Camp(transform, at0.point, at0.normal, paint);
            var centre = _player.position + Flat(_player.forward) * 2.6f;
            for (int ring = 0; ring <= 10; ring++)
                for (int spoke = 0; spoke < (ring == 0 ? 1 : 12); spoke++)
                {
                    var at = centre + Quaternion.Euler(0, spoke * 30 + ring * 15, 0) * Vector3.forward * (ring * .35f);
                    if (!LandHit(at, out var hit) || hit.normal.y < .9f || !OpenAround(hit.point) || Gap(hit.point) < 1.4f * 1.4f) continue;
                    return new Camp(transform, hit.point, hit.normal, paint);
                }
            GroundAt(centre, out var ground);
            return new Camp(transform, ground, Vector3.up, paint);
        }

        // ---- 물속에 서 있기 (연못·얕은 바다)
        // 발이 물에 잠긴 깊이(m). 수영 중이 아니어도 잰다. 다리 위처럼 수면보다 높으면 0.
        float wadeDepth;
        // 이만큼 넘게 잠기면 젖는다(체온 목표가 내려감), 걸음이 느려진다, 든 횃불이 꺼진다(m).
        const float WetDepth = .3f, WadeSlowDepth = .25f, TorchDouseDepth = .6f;
        // 물을 헤치고 걸을 때 이동 속도 배율.
        const float WadeSpeed = .6f;
        // 멧돼지·늑대·사슴·쥐가 들어갈 수 있는 물 깊이(m). 이보다 깊은 곳에 선 생존자는 물가에서 기다리다 포기한다.
        internal const float AnimalWadeDepth = .45f;
        // 사람을 노리는 늑대·멧돼지는 헤엄을 시작하기(SwimEnterDepth) 바로 전 깊이까지 들어온다(GDD 6-3). 바다도 이 깊이까지.
        // AttackSink: 몸이 이만큼 잠기면 바닥을 걷지 않고 물에 떠서 간다(m).
        const float AttackWade = 1.2f, AttackSink = .6f;
        // 지금 움직이는 짐승이 사람을 노리는 중인지. 늑대·멧돼지 Tick을 부르는 동안만 켠다.
        bool wadeDeep;

        /// <summary>깊이 들어간 짐승이 물 밑바닥을 걷지 않게 물에 띄운다.</summary>
        internal Vector3 Afloat(Vector3 feet)
        {
            float depth = WaterDepthAt(feet);
            if (depth > AttackSink) feet.y += depth - AttackSink;
            return feet;
        }

        /// <summary>쫓던 사람이 깊은 물에 있을 때 물가에서 기다리는 시간(초). 낮 30·밤 45(GDD 6-3, 시트 PondGiveUpDay·Night).</summary>
        internal static float ShoreGiveUp => Night ? (Tables.Config.PondGiveUpNight ?? 4500) / 100f : (Tables.Config.PondGiveUpDay ?? 3000) / 100f;

        /// <summary>적의 탐지 범위 배율. 밤에는 2배(GDD 6-1).</summary>
        internal static float SenseScale => Night ? 2 : 1;

        static bool Night => WorldClock.Running && WorldClock.IsNight;

        bool Wading => !swimming && wadeDepth > WadeSlowDepth;
        bool InWater => swimming || wadeDepth > WetDepth;

        // 그 자리 발밑 물 깊이. 바다와 연못 중 깊은 쪽, 발 높이 기준(수면 - 발).
        float WaterDepthAt(Vector3 feet)
        {
            if (waterMap == null) return 0f;
            float depth = 0f;
            if (waterMap.TryGetWaterColumn(feet, out float sea, out _)) depth = sea - feet.y;
            if (waterMap.TryGetPondColumn(feet, out float pond, out _)) depth = Mathf.Max(depth, pond - feet.y);
            return Mathf.Max(0f, depth);
        }

        /// <summary>
        /// 짐승이 들어가지 못하는 물인지: 깊은 연못 물(물가 바닥 기준 수심이 AnimalWadeDepth 넘음)이나 바다(땅이 해수면 아래, GroundHit 못 함).
        /// 늑대는 불 곁처럼 이런 곳의 생존자를 쫓아 들어가지 않고 가장자리에서 기다리고(Repels), 멧돼지는 물가에서 앞발을 구르며 기다린다.
        /// 예전에는 연못만 봐서, 바다에 들어간 생존자에게 멧돼지가 계속 돌진해 물가에 부딪혀 멍해지기를 되풀이했다(12-18 사용자).
        /// </summary>
        internal bool DeepWater(Vector3 point) =>
            (waterMap != null && waterMap.TryGetPondColumn(point, out _, out float depth) && depth > (wadeDeep ? AttackWade : AnimalWadeDepth))
            || !GroundHit(point, out _, wadeDeep ? AttackWade : 0);

        // 물이 아닌 땅. 바다는 해수면 높이로 거르고, 연못은 해수면보다 높아서 섬의 물 지도(IWaterMap)에 따로 묻는다.
        // 예전에는 연못을 걸러 내지 않아 짐승이 연못 속으로 그냥 걸어 들어가고, 연못 바닥에 짐승·모닥불이 놓이기도 했다.
        bool LandHit(Vector3 at, out RaycastHit hit) => GroundHit(at, out hit) && !InPond(hit.point);

        // 물 여부는 보지 않는 지면(해수면에서 under(m) 밑까지).
        bool GroundHit(Vector3 at, out RaycastHit hit, float under = 0)
        {
            Bounds bounds = world.Area;
            var ray = new Ray(new Vector3(at.x, bounds.max.y + 1, at.z), Vector3.down);
            bool found = world.Ground(ray, out hit, bounds.size.y + 2) && hit.point.y > -.04f - under;
            // 늑대 굴 안: 지형은 굴 바닥 판 속에 있다. 짐승이 굴 바닥 위를 걷게 바닥 높이로 올린다(12-18, Core GimmickSpots).
            if (found && GimmickSpots.TryGetHollowFloor(hit.point, AnimalHeadroom, out var floor, out var up))
            {
                hit.point = floor;
                hit.normal = up;
            }
            return found;
        }

        // 속 빈 구조물(늑대 굴) 안을 짐승이 지나가려면 바닥에서 천장까지 있어야 하는 높이(m). 우두머리 늑대 키에 여유를 둔다.
        // 벽과 바닥이 만나 천장이 낮아지는 곳은 굴 안으로 치지 않아 벽처럼 막힌다.
        const float AnimalHeadroom = 1.3f;

        // 연못 물 안인지(물가선 그대로, 여유 없음).
        bool InPond(Vector3 point) => waterMap != null && waterMap.TryGetPondColumn(point, out _, out _);

        // 짐승 걸음의 다음 땅. 연못 얕은 물가(AnimalWadeDepth까지)는 들어간다. 물가 바로 앞에 선 생존자도 안전하지 않게.
        // 이미 깊은 물에 들어가 있으면(밀려 들어감 등) 갇히지 않게 물속 걸음도 허락해 걸어 나오게 한다.
        // 바다 얕은 곳에서 사람을 노리다 그만둔 짐승은 더 깊어지지 않는 쪽으로만 걸어 나온다.
        bool StepHit(Vector3 from, Vector3 end, out RaycastHit hit)
        {
            bool inSea = from.y < -.04f;
            if (!GroundHit(end, out hit, wadeDeep || inSea ? AttackWade : 0)) return false;
            if (!wadeDeep && inSea && GroundHit(from, out var here, AttackWade * 2) && hit.point.y < here.point.y - .01f) return false;
            return DeepWater(from) || !DeepWater(hit.point);
        }

        internal bool GroundPoint(Vector3 at, out Vector3 point) => GroundAt(at, out point);

        bool GroundAt(Vector3 at, out Vector3 point)
        {
            bool found = LandHit(at, out var hit);
            point = hit.point;
            return found;
        }

        internal bool RatStep(Vector3 from, Vector3 direction, float distance, out Vector3 next, out Vector3 up)
        {
            next = from;
            up = Vector3.up;
            var end = from + direction * distance;
            if (!StepHit(from, end, out var hit)) return false;
            // 깔아 둔 묶음 바닥에도 올라선다(IslandField.Walls).
            var foot = hit.point;
            bool deck = OntoDeck(ref foot, from.y);
            if (!deck && hit.normal.y < .76f && !DugSlope(hit)) return false;
            if (!StepHit(from, end + direction * .14f, out var noseHit)) return false;
            var nose = noseHit.point;
            OntoDeck(ref nose, from.y);
            if (ObstacleAt(nose) || ObstacleAt(foot)) return false;
            Vector3 delta = foot - from;
            var feet = from;
            if (deck || StandsOnDeck(from))
            {
                feet.y = Mathf.Max(from.y, foot.y);
                delta.y = 0;
            }
            if (delta.sqrMagnitude > .000001f &&
                world.Obstacle(new Ray(feet + Vector3.up * .065f, delta.normalized), delta.magnitude + .09f)) return false;
            if (SmallWallAhead(feet, delta, delta.magnitude + .14f)) return false;
            next = foot;
            up = deck ? Vector3.up : hit.normal;
            return true;
        }

        void SpawnRats()
        {
            if (!Resources.Load<GameObject>("Hunting/Models/FieldRat")) throw new System.InvalidOperationException("FieldRat model missing");
            ratRoot = new GameObject("Field rats").transform;
            ratRoot.SetParent(transform, false);
            if (RemoteWildlife) return;
            // One rat at each rat spot in the scene, or at six clearings on the island when there are none.
            // 서식지 모드에서는 섬 기본 자리를 쓰지 않는다(그 좌표는 예전 손으로 만든 섬 기준).
            var spots = Spots(HuntSpot.Kind.Rats);
            if (spots.Count == 0 && _habitatBehaviour == null)
                foreach (var c in new[] { new Vector2(1.7f, 2.4f), new Vector2(-4, 1), new Vector2(9, -4),
                                          new Vector2(-12, 5), new Vector2(5, 12), new Vector2(-16, -5) })
                    spots.Add((new Vector3(c.x, 0, c.y), 3.2f));
            for (int i = 0; i < spots.Count; i++)
            {
                var (centre, radius) = spots[i];
                for (int j = 0; j < 24; j++)
                {
                    Vector3 at = centre + Quaternion.Euler(0, 137.5f * j, 0) * Vector3.forward * (radius / 23 * j);
                    if (!LandHit(at, out var hit) || hit.normal.y < .76f || !OpenAround(hit.point)) continue;
                    AddRat(hit.point, hit.normal, i * 67, .3f + i * .21f);
                    break;
                }
            }
        }

        void AddRat(Vector3 point, Vector3 normal, float yaw, float delay)
        {
            var forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            AddRatAt(point, Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, normal), normal), delay);
        }

        FieldRat AddRatAt(Vector3 point, Quaternion rotation, float delay)
        {
            var body = new GameObject("Rat " + (++ratCount)).transform;
            body.SetParent(ratRoot, false);
            body.SetPositionAndRotation(point, rotation);
            body.localScale = Vector3.one * 1.4f;
            var model = Instantiate(Resources.Load<GameObject>("Hunting/Models/FieldRat"), body, false);
            foreach (var r in model.GetComponentsInChildren<Renderer>()) r.sharedMaterial = paint;
            var rat = new FieldRat(this, body, model, delay, fur);
            rats.Add(rat);
            rat.NetId = Announce(WildlifeKind.Rat, rat, body);
            return rat;
        }

        // The spots of one kind placed in the scene, with their radius.
        static List<(Vector3, float)> Spots(HuntSpot.Kind kind)
        {
            var list = new List<(Vector3, float)>();
            foreach (var spot in FindObjectsByType<HuntSpot>(FindObjectsSortMode.None))
                if (spot.SpotKind == kind && spot.isActiveAndEnabled) list.Add((spot.transform.position, spot.Radius));
            return list;
        }

        void Ground(Transform actor)
        {
            if (GroundAt(actor.position, out var p)) actor.position = p;
        }

        // Moves an actor placed in the scene off a trunk or rock it would start inside.
        void Settle(Transform actor)
        {
            if (!OpenAround(actor.position) && Unwedge(actor.position, out var free, out _)) actor.position = free;
        }

        // Nearest open, walkable ground around a spot where an animal is wedged, closest ring first.
        // (12-11) 돌산 속으로 옮기지 않게 하늘에서 본 바위 아래는 빼고, 가까이 없으면 UnwedgeFar m까지 넓혀 찾는다
        // (돌산 깊숙이 들어가 버린 짐승도 밖으로 나오게).
        internal bool Unwedge(Vector3 from, out Vector3 free, out Vector3 normal)
        {
            for (int ring = 1; ring <= UnwedgeRings + UnwedgeFarRings; ring++)
            {
                float reach = ring <= UnwedgeRings ? ring * UnwedgeStep : UnwedgeRings * UnwedgeStep + (ring - UnwedgeRings) * UnwedgeFarStep;
                for (int spoke = 0; spoke < UnwedgeSpokes; spoke++)
                {
                    var way = Quaternion.Euler(0, (spoke + ring * .5f) * 360f / UnwedgeSpokes, 0) * Vector3.forward;
                    // 몸통이 줄기와 겹치는 자리로 옮기면 또 끼므로 몸이 들어갈 자리(AnimalFits)만 고른다(12-17).
                    if (!LandHit(from + way * reach, out var hit) || hit.normal.y < .76f || !OpenAround(hit.point) || RockOver(hit.point, BoarRock) || !AnimalFits(hit.point)) continue;
                    // 벽에 막힌 짐승을 벽 너머로 빼내지 않는다.
                    // 몸이 이미 목책에 걸쳐 있으면 WallAhead는 그 목책을 못 보므로, 가는 선으로도 본다(12-23).
                    if (WallAhead(from, way, reach) || Barred(from, hit.point)) continue;
                    free = hit.point;
                    normal = hit.normal;
                    return true;
                }
            }
            free = from;
            normal = Vector3.up;
            return false;
        }

        // 가까운 곳에 빈 땅이 없을 때 더 넓혀 찾는 고리 수와 간격(m): 1.6m 다음 .5m씩 6m까지.
        const int UnwedgeFarRings = 9;
        const float UnwedgeFarStep = .5f;

        /// <summary>
        /// 하늘에서 내려다봐서 이 땅(ground) 위를 바위 등 장애물이 clearance(m)보다 높게 덮고 있으면 true(바위 속이거나 바위 밑).
        /// ObstacleAt·SceneryAt은 땅 바로 위에서 아래로 쏘므로, 돌산처럼 큰 바위 속에서는 레이가 바위 안에서 시작해 못 맞혀
        /// 바위 속이 빈 땅으로 보였다(12-11: 사슴이 돌산에 끼고 Unwedge가 바위 속으로 옮김).
        /// </summary>
        bool RockOver(Vector3 ground, float clearance)
        {
            float top = Mathf.Max(world.Area.max.y, ground.y) + 60f;
            var ray = new Ray(new Vector3(ground.x, top, ground.z), Vector3.down);
            if (!world.Obstacle(ray, out var hit, top - ground.y) || hit.point.y - ground.y <= clearance) return false;
            // 속 빈 늑대 굴 안(천장 밑 빈 곳)은 지붕이 덮고 있어도 바위 속이 아니다(12-18 사용자: 우두머리가 굴에 끼임).
            // 예전에는 굴 안 어디서도 걸음이 막혀, 굴로 따라 들어가거나 덮치기로 내려앉으면 빠져나오지 못했다.
            return !GimmickSpots.TryGetHollowFloor(ground, AnimalHeadroom, out _, out _);
        }

        /// <summary>짐승이 내려앉을 수 있는 땅(바위 속·밑이 아니고 몸이 들어감). 우두머리 덮치기 자리를 고를 때 쓴다.</summary>
        internal bool LandingPoint(Vector3 at, out Vector3 point)
        {
            if (!GroundAt(at, out point)) return false;
            // 노리는 사람이 묶음 바닥 위에 있으면 그 바닥에 내려앉는다(at의 높이 = 그 사람 발 높이).
            OntoDeck(ref point, at.y);
            return !RockOver(point, BoarRock) && AnimalFits(point);
        }

        // ---- 생존자 이동: CharacterController(캡슐)로 물리 충돌한다.
        // 예전에는 레이 몇 줄로 설 곳·막힘을 직접 판정했는데, 둥근 바위·비스듬한 면에서 걸리거나 빠지는 문제가 계속 생겨 바꿨다.
        // 턱(StepHeight, 조립식 계단 한 칸 포함)은 걸어서 넘고, 그보다 높은 바위·작업대·건축물 윗면은 점프해서 발이 넘으면 올라선다.
        // 가장자리에서 걸어 나가면 떨어진다. 동물들은 지금처럼 지형(CanMove)만 쓴다.
        const float BodyHeight = 1.7f, BodyRadius = .3f, BodySkin = .04f, StepHeight = .42f, SlopeLimit = 50;
        // 땅에 서 있을 때 아래로 붙이는 속도(m/s). 비탈·계단을 내려갈 때 발이 떠서 "공중"이 되지 않게, 수평으로 간 거리만큼도 더 내린다.
        const float StickDown = 2;
        // 서 있을 수 있는 경사보다 가파른 면 미끄러짐(12-15). 보통은 비탈 한도(50°), 이끼 바위는 초록으로 칠해지는 경사(약 64°)까지 선다(StandLimit).
        // 그런 면에서는 땅이 아니라서 뛸 수 없고(벽 타고 오르기 방지), 경사에 따라 빨라지며 미끄러져 내려간다.
        // MinSlideSpeed·MaxSlideSpeed: 서 있을 수 있는 경사 바로 위·SteepSlope(80°) 이상에서의 속도(m/s). SlideMinPull: 가장 느릴 때의 가속(중력 대비, 80°에서 1).
        // SlidePush: 턱·틈에 걸려 SlideStuckSeconds 동안 못 내려가면 면 바깥쪽으로 미는 속도(m/s).
        const float MinSlideSpeed = 2, MaxSlideSpeed = 9, SteepSlope = 80, SlideMinPull = .3f, SlidePush = 2.5f, SlideStuckSeconds = .25f, SlideSettleSeconds = .1f;
        const int IgnoreRaycastLayer = 2;
        int standMask;
        float movedThisFrame;
        readonly Collider[] nearConstruction = new Collider[32];

        void SetUpBody()
        {
            body = _player.GetComponent<CharacterController>();
            if (body == null) body = _player.gameObject.AddComponent<CharacterController>();
            body.height = BodyHeight;
            body.radius = BodyRadius;
            body.skinWidth = BodySkin;
            // 캡슐 바닥이 발(_player 위치)에 오게. 스킨만큼 올려야 서 있을 때 발이 땅에 닿아 보인다.
            body.center = Vector3.up * (BodyHeight * .5f + BodySkin);
            body.stepOffset = StepHeight;
            body.slopeLimit = SlopeLimit;
            body.minMoveDistance = 0;
            bodyContact = _player.GetComponent<BodyContact>();
            if (bodyContact == null) bodyContact = _player.gameObject.AddComponent<BodyContact>();
            // 예전 판정처럼 지면·장애물·기본 레이어하고만 부딪힌다(허리에 매단 짐승은 Belt가 따로 레이어를 쓴다).
            body.excludeLayers = ~standMask;
            // 몸(캡슐)은 Unity 기본 "Ignore Raycast" 레이어(2)에 둔다. 건설·시설 배치·화살 같은 레이가 생존자 몸에 맞지 않게
            // (예전에는 몸에 콜라이더가 없었다). 모델·장비는 자식이라 레이어가 그대로다.
            _player.gameObject.layer = IgnoreRaycastLayer;
            Physics.SyncTransforms();
        }

        // 한 프레임 수평 이동. 캠프(모닥불 둘레)로는 들어가지 않는다. 벽·바위에 비스듬히 닿으면 미끄러진다. 실제로 간 수평 거리를 돌려준다.
        float MovePlayer(Vector3 step)
        {
            step.y = 0;
            if (step.sqrMagnitude < 1e-10f || CampBlocks(_player.position, _player.position + step)) return 0;
            if (swimming && waterMap is IIslandMap island)
            {
                Vector3 next = _player.position + step;
                if (!island.MapArea.Contains(new Vector2(next.x, next.z))) return 0;
            }
            // 미끄러지는 중에는 그 면 쪽으로 파고드는 걸음을 뺀다(옆으로·바깥으로만 간다).
            // 예전에는 걸린 몸을 바깥으로 미는 힘(SlidePush)과 벽 쪽으로 가는 입력이 서로 밀어 벽에 낀 채 덜덜 떨었다(12-15).
            if (sliding)
            {
                var outward = new Vector3(slideNormal.x, 0, slideNormal.z);
                if (outward.sqrMagnitude > 1e-6f)
                {
                    outward.Normalize();
                    float into = -Vector3.Dot(step, outward);
                    if (into > 0) step += outward * into;
                    if (step.sqrMagnitude < 1e-10f) return 0;
                }
            }
            IgnoreUnfinishedConstruction();
            var before = _player.position;
            body.slopeLimit = WalkLimit(step);
            body.Move(step);
            var moved = _player.position - before;
            moved.y = 0;
            movedThisFrame += moved.magnitude;
            return moved.magnitude;
        }

        // 이번 걸음에서 걸어 오를 수 있는 가장 가파른 경사(도). 서 있을 수 있는 경사(StandLimit)와 같게 맞춘다(12-15 사용자: 이끼 바위 초록 면은 걸어서도 오름).
        // 앞에 닿을 면이 있으면 그 면, 없으면 발밑 면 기준. CharacterController의 걷기 한도는 하나뿐이라 걸음마다 바꾼다.
        float WalkLimit(Vector3 step)
        {
            Collider surface = bodyContact != null && bodyContact.HasGround ? bodyContact.GroundCollider : null;
            var center = _player.position + body.center;
            var half = Vector3.up * (BodyHeight * .5f - BodyRadius);
            var at = _player.position;
            if (Physics.CapsuleCast(center + half, center - half, BodyRadius, step.normalized, out var hit, step.magnitude + BodySkin * 2,
                    standMask, QueryTriggerInteraction.Ignore))
            {
                surface = hit.collider;
                at.y = Mathf.Max(at.y, hit.point.y);
            }
            return Mathf.Acos(Mathf.Min(1f, StandLimitAt(surface, at))) * Mathf.Rad2Deg;
        }

        // 올라서지 못하는 구조물(늑대 굴 지붕, Core GimmickSpots.SetNoStand) 위 높은 곳에서의 한도. 1보다 커서 어떤 면에도 서지 못한다.
        const float NoStandLimit = 1.01f;
        // 서지 못하는 면에서 미끄러지는 방향(바깥쪽, 위쪽 비율): 약 53° 비탈처럼 빠르게 가장자리로 내려간다.
        static readonly Vector2 NoStandTilt = new Vector2(.8f, .6f);

        // 굴 안으로 보려면 발 위로 같은 구조물 천장까지 있어야 하는 높이(m). 겉면의 작은 턱 밑(몸이 들어가지 않음)은 굴 안으로 치지 않는다.
        const float NoStandRoof = 1f;
        // 천장 밑이라도 겉면 한도(top)보다 이만큼(m)까지만 선다. 굴 안 바닥은 벽 쪽에서 굴 바닥+0.5m까지 오른다.
        // 12-18 사용자: 입구 양옆 바위(굴 바닥에서 1.1~1.3m, 위를 입구 아치가 덮음)가 천장 밑으로 쳐져 올라설 수 있었다.
        const float NoStandRoofRise = .4f;

        // at(발 높이)에서 surface 위에 설 수 있는 가장 낮은 법선 y값. 늑대 굴처럼 올라서지 못하게 한 면은 정한 높이 위에서는 서지 못한다(12-17 사용자).
        // 같은 구조물 천장 밑(굴 안)은 조금 더 높이까지 선다(12-18: 겉면 한도를 낮추면서 굴 안 바닥이 막히지 않게).
        float StandLimitAt(Collider surface, Vector3 at)
        {
            if (!GimmickSpots.TryGetNoStand(surface, out _, out float top) || at.y <= top) return StandLimit(surface);
            bool inside = at.y <= top + NoStandRoofRise && GimmickSpots.UnderRoof(surface, at, NoStandRoof);
            return inside ? StandLimit(surface) : NoStandLimit;
        }

        // 다 짓지 않은 건축 부지는 지나갈 수 있다(예전 판정과 같음). 몸 가까운 부품마다 충돌을 켜고 끈다.
        void IgnoreUnfinishedConstruction()
        {
            int count = Physics.OverlapSphereNonAlloc(_player.position + Vector3.up * (BodyHeight * .5f), BodyHeight + 1, nearConstruction, standMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var part = nearConstruction[i].GetComponentInParent<IConstructionTraversal>();
                if (part != null) Physics.IgnoreCollision(body, nearConstruction[i], !part.IsSolidConstruction);
            }
        }

        // 순간이동(기절 뒤 깨어남 등). CharacterController는 켜진 채 위치를 바꾸면 다음 Move에서 예전 자리로 돌아가므로 잠깐 끈다.
        void TeleportPlayer(Vector3 point)
        {
            body.enabled = false;
            _player.position = point;
            body.enabled = true;
            liftSpeed = 0;
            bodyGrounded = true;
            sliding = false;
            // 옮겨진 자리에서 예전 낙하 높이를 이어 쓰지 않는다.
            fallTop = null;
        }

        bool CanMove(Vector3 from, Vector3 to, out Vector3 ground)
        {
            if (!GroundAt(to, out ground)) return false;
            bool deck = OntoDeck(ref ground, from.y);
            var delta = to - from; delta.y = 0;
            // Too short a move has no direction to check.
            if (delta.sqrMagnitude < 1e-8f) return true;
            if (deck || StandsOnDeck(from)) from.y = Mathf.Max(from.y, ground.y);
            return !world.Obstacle(new Ray(from + Vector3.up * .32f, delta.normalized), delta.magnitude + .11f)
                && !SmallWallAhead(from, delta, delta.magnitude + HareNose);
        }


        void Update()
        {
            // Start가 도중에 실패하면 매 프레임 NullReference가 쌓여 첫 오류가 묻힌다. 준비가 안 됐으면 아무것도 하지 않는다.
            if (archer == null) return;
            var dt = Time.deltaTime;
            PlayerFocus.PoseHeld = Climbing || ridingRaft != null || rest == RestPose.Lie || dozing;
            HuntInput.Tick(dt);
            movedThisFrame = 0;
            var input = Vector3.ClampMagnitude(new Vector3(HuntInput.Move.x, 0, HuntInput.Move.y), 1);
            // 작업 중(제작·건설·나무 베기·손질·치료)에 이동 키를 새로 누르면 그만두고 움직인다.
            // 제작·건설·채집은 다른 기능이라 Core로 알리고, 손질·치료는 여기서 바로 멈춘다.
            if (HuntInput.MovePressed && !PlayerFocus.CursorNeeded && (MovementLocked || butchering || treating))
            {
                PlayerFocus.RequestCancelWork();
                butchering = false;
                treating = false;
            }
            // 처음 선 자리. 섬 생성(IslandTerrainBuilder)이 Start에서 생존자를 옮기므로 첫 Update에서 기억한다.
            if (!spawnKnown)
            {
                spawnPoint = _player.position;
                spawnKnown = true;
            }
            Health.Tick(dt);
            if (Health.Flash > lastHitFlash + .01f) playerFlash.Trigger(.45f, 2);
            lastHitFlash = Health.Flash;
            playerFlash.Tick(dt);
#if UNITY_EDITOR
            DebugHurt();
            DebugWeather();
#endif
            UpdateFaint();
            UpdateDoze(dt);
            UpdateSleep(dt);
            // 수심과 발 높이를 함께 검사해 다리 위와 공중에서는 걷기 상태를 유지한다.
            if (ridingRaft == null) CarryDeckPassenger();
            bool onRaft = UpdateRaft(dt);
            bool wasSwimming = swimming;
            float minDepth = swimming ? SwimExitDepth : SwimEnterDepth;
            float depth = 0f;
            swimming = !onRaft && waterMap != null
                && (waterMap.TryGetPondColumn(_player.position, out swimSurface, out depth)
                    || waterMap.TryGetWaterColumn(_player.position, out swimSurface, out depth))
                && depth >= minDepth && swimSurface - _player.position.y >= (swimming ? .75f : 1.1f);
            PlayerFocus.Swimming = swimming;
            wadeDepth = WaterDepthAt(_player.position);
            if (!onRaft)
            {
                UpdateRest();
                // 아래 E들은 순서와 상관없이 InteractArbiter가 고른 하나만 받는다. 쓰러진 동료 업기·깨우기만 그보다 먼저다(PlayerFocus.InteractTaken).
                UpdateRescue(dt);
                UpdateBed();
                // 매달린 동안은 W·S로 오르내리고 걷기·점프는 하지 않는다.
                UpdateLadder(dt);
                UpdateLadderPreview();
                // 세운 횃불 뽑기(우클릭 길게)는 창·활 조준보다 먼저 본다.
                UpdatePlacedTorch(dt);
                UpdateRetrieve();
                // 창 조준은 Look 앞에서 정한다(UpdateSpearThrow 설명).
                UpdateSpearThrow(dt);
                Look();
                UpdateRodFishing(dt);
                UpdateMelee(dt);
                UpdateTorch();
                UpdatePickUp(dt);
                HighlightBush();
                HighlightBody();
                UpdateTreat(dt);
            }
            else
            {
                StopSwing();
                Look();
            }
            cam?.Close(Picking, pickFacing, dt);
            stunned -= dt;
            UpdatePin(dt);
            injuryKneel = Mathf.MoveTowards(injuryKneel, Health.Fainted || treating ? 1 : 0, dt / ButcherKneelSeconds);
            // 앉기·눕기 같은 시작·끝 클립이 도는 동안은 움직이지 않는다(일어나는 클립이 끝나야 걸을 수 있음).
            // 작업 자리로 걸어가는 중에도 마찬가지(자리에 닿을 때까지 조작을 막음).
            // 창을 겨누거나 던지는 동안은 활 조준처럼 천천히 걸을 수 있다.
            LeaveMotion(input);
            motionHold = spotActive || RodLineOut || OneShotStarting || playerMotion != null && playerMotion.Holds(MotionActivity());
            if (Picking || butchering || treating || MovementLocked || Stunned || Resting || motionHold || Climbing || onRaft || PlayerFocus.MenuOpen) input = Vector3.zero;
            if (aiming && HuntInput.FirePressed) shotWanted = ShotMemory;
            // 쿼터뷰: WASD는 화면 기준(W = 화면 위쪽). 3인칭은 카메라 방향 기준(W = 화면 안쪽), 조준 중에는 조준 방향 기준(A/D 옆걸음, S 뒷걸음).
            float moveYaw = cam == null ? _player.eulerAngles.y : aiming ? cam.AimYaw : cam.Yaw;
            var direction = Quaternion.Euler(0, moveYaw, 0) * input;
            bool runWanted = !swimming && !aiming && !SpearAimView && input.sqrMagnitude > .01f && HuntInput.Run && Stamina.CanRun && !Eating;
            // 공격하며 옆·뒤로 갈 때는 달리지 못한다(12-29). 그 속도(5.6m/s)를 내는 옆걸음 클립이 없어 발이 미끄러진다. 앞과 앞 대각선은 그대로 달린다.
            bool swingFacing = SwingFacing;
            bool swingAside = swingFacing && Vector3.Angle(Quaternion.Euler(0, swingYaw, 0) * Vector3.forward, direction) > SurvivorMotion.AttackFrontArc;
            bool runRequested = runWanted && !swingAside;
            swingSlow = Mathf.MoveTowards(swingSlow, swingAside ? 1 : 0, dt / SwingSlowSeconds);
            float runPace = runWanted ? Mathf.Lerp(RunSpeed, WalkSpeed, swingSlow) : WalkSpeed;
            // 골절·연료통 같은 감소 요인은 곱해서 적용하고, 기본값의 50% 아래로는 내려가지 않는다(통합기획서 6-5).
            float speed = (swimming ? SwimSpeed * (Stamina.Usable ? 1f : ExhaustedSwimScale) : aiming || SpearAimView ? AimWalkSpeed : runPace) * Vitals.MoveSpeedScale(PlayerFocus.LoadHeld, allyHeld);
            // 물을 헤치고 걸으면 느리다. 연못에 숨었다가 물가로 나가는 순간 짐승에게 따라잡힐 수 있게(연못이 무적 자리가 되지 않게).
            if (Wading) speed *= WadeSpeed;
            float yaw = FaceYaw(direction, runRequested);
            // 3인칭(탑뷰·백뷰): 어느 방향이든 옆걸음·뒷걸음하지 않고 몸을 가려는 쪽으로 돌린 뒤 몸 앞쪽으로 걷는다.
            // 마우스로 시점만 돌려 몸과 카메라 방향이 달라도 W는 화면 안쪽으로 몸을 돌려 걷는다.
            // 조준 중에는 예전처럼 옆걸음·뒷걸음(시선을 유지해야 하므로).
            // 근접 공격 중에도 카메라 쪽을 보고 옆걸음·뒷걸음한다(12-29 사용자).
            if (swingFacing) yaw = swingYaw;
            bool turnToWalk = (swimming || cam != null && cam.ThirdPerson) && !aiming && !SpearAimView && !swingFacing && input.sqrMagnitude > .01f;
            if (turnToWalk) yaw = Quaternion.LookRotation(direction).eulerAngles.y;
            Vector3 beforeMove = _player.position;
            bool walking = Approach(dt) || butcherWalked || StepToSpot(dt);
            FaceOneShot(dt);
            FaceStation(dt);
            if (MovementLocked && WorkMotion is SurvivorMotion.Activity.Chop or SurvivorMotion.Activity.Mine or SurvivorMotion.Activity.Crack)
                _player.rotation = Quaternion.RotateTowards(_player.rotation, ChopFacing(), dt * SpotTurn);
            // 몸은 커서 쪽(조준 중에는 조준 방향, 달릴 때는 가는 쪽)을 본다. 그래서 걸을 때는 옆걸음·뒷걸음도 된다.
            // 줍기·손질·건설·나무베기·치료 중에는 그쪽 코드가 몸을 돌리거나 멈춰 있으므로 건드리지 않는다.
            if (!Picking && !butchering && !treating && !reviving && !MovementLocked && !Health.Fainted && !Pinned && !Resting && !motionHold && !Climbing && !onRaft)
                _player.rotation = Quaternion.RotateTowards(_player.rotation, Quaternion.Euler(0, yaw, 0), dt * (swingFacing ? SwingTurn : 720));
            // 앉아서 활을 겨누면 앉은 몸이 조준 쪽으로 돈다. 조준이 앉은 방향 ± SeatAimArc로 묶여 있어 그 밖으로는 돌지 않는다(Look).
            else if (rest == RestPose.Sit && aiming && cam != null && !Health.Fainted && !Stunned)
                _player.rotation = Quaternion.RotateTowards(_player.rotation, Quaternion.Euler(0, cam.AimYaw, 0), dt * 240);
            if (turnToWalk)
            {
                // 몸 앞쪽으로만 간다. 덜 돌았으면 그만큼 느리게(90° 넘게 어긋나면 제자리에서 돌기만) 해서 "돌고 나서 직진"이 된다.
                var forward = _player.forward;
                forward.y = 0;
                forward.Normalize();
                direction = forward * (direction.magnitude * Mathf.Clamp01(Vector3.Dot(forward, direction.normalized)));
            }
            // 걷기·점프 중 이동. 턱·계단은 몸(CharacterController)이 넘고, 벽·바위에 비스듬히 닿으면 미끄러진다.
            if (input.sqrMagnitude > .01f && MovePlayer(direction * speed * dt) > 1e-4f) walking = true;
            if (Knockback(dt)) walking = false;
            PushApart(direction * speed, dt);
            playerRunning = walking && runRequested;
            bool striking = MovementLocked && WorkMotion is SurvivorMotion.Activity.Chop or SurvivorMotion.Activity.Mine;
            Stamina.Tick(dt, playerRunning, Vitals.StaminaRegenScale(rest), striking);
            UpdateNeeds(dt, walking);
            // 물속·공중에서는 바닥에 떨어지지 않는다. 기절해 누워 있어도 출혈이면 그 자리에 고인다.
            bloodTrail?.Tick(dt, _player.position, Vitals.Bleeding, !swimming && !Airborne, PlayerDeck?.transform, FieldRaft.DeckHeight);
            remains?.Tick(dt);
            UpdateRot(dt);
            UnsettleDugBodies();
            runBlend = Mathf.MoveTowards(runBlend, walking && runRequested ? 1f : 0f, dt * 6f);
            Vector3 travel = _player.position - beforeMove;
            travel.y = 0;
            // 공중에서는 걸음 박자를 멈춰, 뛰어오른 순간의 보폭 자세를 그대로 들고 간다.
            bool wasAirborne = Airborne;
            bool swimControl = swimming && Application.isFocused && !PlayerFocus.MoveBlocked && !Health.Fainted && !MovementLocked;
            bool diveHeld = swimControl && !allyHeld && Stamina.Usable && HuntInput.DiveHeld;
            bool riseHeld = swimControl && !diveHeld && HuntInput.SwimUpHeld;
            if (swimming)
            {
                liftSpeed = 0f;
                jumpBase = null;
                bodyGrounded = false;
                sliding = false;
                // 물에 빠지면 낙하 데미지가 없다.
                fallTop = null;
                float floorDepth = Mathf.Max(0f, depth - DiveFloorClearance);
                // 물에 막 들어왔으면 지금 발 깊이에서 시작한다(수면으로 튀어 오르지 않게).
                if (!wasSwimming) swimDepth = swimSurface - _player.position.y;
                // Ctrl은 내려가기. 떼면 지쳤든 아니든 서서히 떠오르고, Space를 누르면 빨리 올라간다.
                if (diveHeld) swimDepth += DiveSpeed * dt;
                else swimDepth -= (riseHeld ? RiseSpeed : FloatSpeed) * dt;
                swimDepth = Mathf.Clamp(swimDepth, Mathf.Min(SurfaceSwimDepth, floorDepth), floorDepth);
                float offset = swimSurface - swimDepth - _player.position.y;
                body.Move(Vector3.up * Mathf.Clamp(offset, -SurfaceReturnSpeed * dt, SurfaceReturnSpeed * dt));
                underwater = swimSurface - _player.position.y > SurfaceSwimDepth + UnderwaterMargin;
                UpdateBreath(dt, walking);
            }
            else
            {
                underwater = false;
                // 업혀 있는 동안은 업은 사람을 따라가므로 떨어지지 않는다.
                if (!Climbing && !Carried && !onRaft) Jump(dt);
                // 사다리에 매달린 높이는 낙하로 치지 않는다(놓으면 그 높이부터 잰다).
                else
                {
                    fallTop = null;
                    sliding = false;
                }
            }
            // 턱 넘기(StepHeight)는 땅을 걸을 때만 쓴다. CharacterController는 공중에서 옆으로 갈 때도 턱 넘기를 해서,
            // 점프 꼭대기(1m)에서 앞으로 밀면 1.4m 높이까지 마지막에 순간이동하듯 올라섰다(12-15). 미끄러지는 중도 공중으로 친다.
            // 헤엄칠 때(물가로 올라서기)와 사다리에서는 그대로 둔다. 다음 프레임 이동부터 적용된다.
            body.stepOffset = !swimming && !Climbing && !Carried && Airborne ? 0 : StepHeight;
            blend = Mathf.MoveTowards(blend, walking && !swimming ? 1 : 0, dt * 8);
            swimWeight = Mathf.MoveTowards(swimWeight, swimming ? 1f : 0f, dt * 3f);
            float progress = dt > 0f ? Mathf.Clamp01(travel.magnitude / (SwimSpeed * dt)) : 0f;
            swimDrive = Mathf.MoveTowards(swimDrive, swimming ? progress : 0f, 3f * dt);
            archer.Tick(dt, aiming, walking, runBlend);
            archer.Reset();
            // 클립(서기·걷기·달리기·활동)을 먼저 틀고, 그 위에 활·손 자세(Archer)를 LateUpdate에서 얹는다.
            // 걸음 박자는 SurvivorMotion이 움직인 거리로 센다. 공중에서는 박자를 멈춰 뛰어오른 순간의 보폭 자세를 유지한다.
            TickUpperAct(dt);
            motionActivity = MotionActivity();
            motionMood = MotionMood();
            playerMotion.Want = motionActivity;
            // 수영·사다리에서는 두 팔을 쓰므로 먹는 모습 없이 시간만 센다.
            playerMotion.UpperWant = swimming || Climbing ? SurvivorMotion.Activity.None : upperAct;
            playerMotion.Mood = motionMood;
            // 활을 겨누는 동안은 서기 클립의 숨쉬기·두리번거림을 멈춰 몸이 흔들리지 않게 한다.
            playerMotion.Steady = aiming || archer.Aim > 0 || spearRaise > 0;
            playerMotion.Crouch = motionCrouch;
            playerMotion.ActivityRate = swimming ? Mathf.Lerp(.6f, 1f, swimDrive) : 1f;
            // 헤엄 클립 섞기: 나아가면 앞으로 헤엄, 멈추면 떠 있기, 그 자리에서 Ctrl·Space면 가라앉기·떠오르기.
            playerMotion.SwimDrive = swimming ? swimDrive : 0f;
            playerMotion.SwimVertical = !swimming ? 0f : diveHeld ? -1f : riseHeld ? 1f : 0f;
            PoseLadder(dt);
            playerMotion.Attack(swings, swingMove, SwingPhase);
            toolSwap.Tick(dt, HeldType, CanSwapTools, KeepsTool);
            playerMotion.Swap(toolSwap);
            playerMotion.Carrying = !swimming && !Climbing && ShownTool is ResourceType inArms && Crops.IsCaughtAnimal(inArms);
            playerMotion.Tick(dt, _player.InverseTransformDirection(travel), blend, runBlend, wasAirborne);
            // 누우면 배낭이 바닥·침대를 뚫어서 걸린 도구와 함께 숨긴다. 기절해 쓰러졌을 때는 그대로 둔다(12-23 사용자).
            if (pack != null) pack.Hidden = playerMotion.Shown == SurvivorMotion.Activity.Sleep;
            TickOneShot();
            // 헤엄칠 때처럼 사다리에서도 활은 등에 멘다(두 손으로 가로대를 잡음).
            archer.SetSwimming(Mathf.Max(swimWeight, climbWeight));
            // Ctrl을 누르고 헤엄쳐 나아가면 잠수: 앞으로 헤엄 클립 위에서 머리를 아래로 숙여 물속으로 들어간다.
            // 제자리에서 Ctrl이면 가라앉는 클립(Swim01_Down)이 하므로 숙이지 않는다. 앞으로 헤엄 클립은 이미 몸이 수평이라
            // 물속에서 그냥 헤엄칠 때도 숙이지 않는다(예전 클립은 반쯤 서 있어서 숙여 주었다).
            float diveTarget = diveHeld ? swimDrive : 0f;
            diveBlend = Mathf.MoveTowards(diveBlend, swimming ? diveTarget : 0f, dt * 2.5f);
            archer.Dive(DiveLean * Mathf.SmoothStep(0f, 1f, diveBlend));
            // 로컬 멀티 참가자: 살아 있는 동물은 방장이 보낸 위치를 따라가기만 한다(생각은 방장 PC에서).
            // 방장·혼자: 가장 가까운 사람(나 또는 다른 참가자)을 보고 움직인다.
            foreach (var h in hares)
            {
                if (RemoteWildlife && h.state != HareState.Dead) Follow(h, dt);
                else
                {
                    PennedStep = h.tame != null;
                    Advance(h, dt);
                    PennedStep = false;
                }
            }
            foreach (var rat in rats)
            {
                if (RemoteWildlife && !rat.Dead) rat.Follow(dt);
                else rat.Tick(dt, NearestPlayer(rat.Body.position));
            }
            foreach (var boar in boars)
            {
                if (RemoteWildlife && !boar.Dead)
                {
                    boar.Follow(dt);
                    continue;
                }
                var target = BoarTarget(boar.Body.position, out _, out bool targetable);
                wadeDeep = !boar.Unaware;
                boar.Tick(dt, target, targetable);
                wadeDeep = false;
            }
            TickWolves(dt);
            TickDeer(dt);
            TickPups(dt);
            TickBirds();
            critters.Tick(dt, _player.position);
            TickPackCritters(dt);
            TickLivestock(dt);
            if (!RemoteWildlife) SeparateAnimals(dt);
            // 게는 참가자 PC에서도 스스로 움직이므로 모든 PC에서 부른다.
            SettleDeckEases(dt);
            foreach (var c in camps)
            {
                bool battered = c.Source.Battered;
                bool wentOut = c.Tick(dt);
                if (!wentOut)
                {
                    if (!battered && c.Source.Battered && c.Source.Burning && Across(c.Fire, _player.position) < FireTellRange) camp.Notify("폭풍우에 모닥불이 꺼지려고 해요");
                    continue;
                }
                if (c.Source.Battered)
                {
                    if (!c.StormDoused) camp.Notify(c.Title + "이 폭풍우에 꺼졌어요");
                    c.StormDoused = true;
                }
                else camp.Notify(c.Home ? "본진 모닥불이 불씨만 남았어요. 장작을 넣어 주세요" : "모닥불이 꺼졌어요");
            }
            if (!RemoteWildlife) Repopulate(dt);
            wildlife?.Tick(dt);
            if (!RemoteWildlife) ClearBodies();
            RememberDeck();
        }

        // 몸이 볼 방향(도). 조준 중이면 조준 방향, 3인칭이면 가는 쪽(멈추면 그대로). 쿼터뷰에서는 달리면 가는 쪽, 그 밖에는 마우스 커서가 가리키는 땅 쪽.
        // 커서가 발밑이거나 하늘을 가리키면, 창에 포커스가 없거나 Alt 회전으로 커서가 잠겨 있으면 지금 방향을 그대로 둔다.
        float FaceYaw(Vector3 direction, bool running)
        {
            float now = _player.eulerAngles.y;
            if (cam == null) return now;
            if (aiming) return cam.AimYaw;
            // 창을 겨누거나 던지는 중: 활 조준처럼 조준 방향을 보고 옆걸음·뒷걸음한다.
            if (SpearAimView) return cam.AimYaw;
            // 3인칭: 시점(마우스)과 몸 방향은 따로 논다. 움직이면 가는 쪽을 보고, 멈추면 마지막으로 가던 쪽을 그대로 본다.
            if (cam.ThirdPerson) return direction.sqrMagnitude > .01f ? Quaternion.LookRotation(direction).eulerAngles.y : now;
            if (running && direction.sqrMagnitude > .01f) return Quaternion.LookRotation(direction).eulerAngles.y;
            if (!Application.isFocused || cursorLocked || PlayerFocus.CursorNeeded || !cam.CursorGround(HuntInput.CursorPosition, _player.position.y, out var point)) return now;
            var toCursor = point - _player.position;
            toCursor.y = 0;
            return toCursor.sqrMagnitude > CursorDeadZone * CursorDeadZone ? Quaternion.LookRotation(toCursor).eulerAngles.y : now;
        }

        // Space로 뛰어오르고, 중력으로 떨어진다. 조준·줍기·손질 중이거나 이미 공중이면 뛰지 않는다.
        // 앞으로 가는 속도는 땅에서와 같다. 발이 바위·작업대 윗면보다 높이 뜨면 그 위에 올라선다(약 1m까지).
        void Jump(float dt)
        {
            float down = 0;
            // 연료통이나 동료를 들고는 점프하지 않는다(탈출 기능이 PlayerFocus.FuelCanHeld로 알림).
            // 골절이면 뛰지 못하고, 한 번 뛸 때 JumpStamina를 쓴다(12-21).
            if (!Airborne && HuntInput.JumpPressed && Application.isFocused && !PlayerFocus.HandsFull && !Stamina.Locked && !PlayerFocus.MenuOpen
                && !aiming && !Picking && !butchering && !treating && !MovementLocked && !Stunned && !Resting && !motionHold)
            {
                liftSpeed = Mathf.Sqrt(2 * JumpGravity * JumpHeight);
                Stamina.Spend(Vitals.Tuning.JumpStamina);
                jumpBase = _player.position.y;
            }
            else if (bodyGrounded && liftSpeed <= 0)
            {
                // 땅에 붙인다. 이번 프레임 수평으로 간 만큼 걷기 한도(이끼 바위면 그 초록 경사)로 내려갈 수 있는 높이까지 더 내린다.
                liftSpeed = 0;
                down = StickDown * dt + movedThisFrame * Mathf.Tan(Mathf.Max(SlopeLimit, body.slopeLimit) * Mathf.Deg2Rad);
            }
            else if (sliding)
            {
                // 경사가 클수록 빨리 미끄러진다: 서 있을 수 있는 경사(slideFrom)에서 MinSlideSpeed, SteepSlope(80°) 이상에서 MaxSlideSpeed까지.
                // 가속도 경사만큼 커진다. 더 가파른 데서 내려와 속도가 넘치면 그 경사의 속도로 줄인다.
                float steep = Mathf.InverseLerp(slideFrom, SteepSlope, Vector3.Angle(slideNormal, Vector3.up));
                float target = Mathf.Lerp(MinSlideSpeed, MaxSlideSpeed, steep);
                float pull = JumpGravity * Mathf.Lerp(SlideMinPull, 1, steep);
                liftSpeed = Mathf.MoveTowards(Mathf.Min(liftSpeed, 0), -target, pull * dt);
            }
            else liftSpeed = Mathf.Max(-MaxFallSpeed, liftSpeed - JumpGravity * dt);
            var motion = Vector3.up * (liftSpeed * dt - down);
            // 가파른 면 위: 곧장 떨어지는 대신 면을 따라 아래로 미끄러진다. 면에서 떨어지지 않게 살짝 눌러 붙인다.
            // 오래 걸려 있으면(작은 턱·두 면 사이) 면 바깥쪽으로 밀어 떨어뜨린다. 예전에는 걸리면 선 것으로 쳐서 다시 뛸 수 있었다.
            if (sliding && liftSpeed < 0)
            {
                var outward = new Vector3(slideNormal.x, 0, slideNormal.z).normalized;
                motion = Vector3.ProjectOnPlane(Vector3.down, slideNormal).normalized * (-liftSpeed * dt) + Vector3.down * (StickDown * dt)
                    + outward * (SlidePush * Mathf.Clamp01(slideStuck / SlideStuckSeconds) * dt);
            }
            float beforeY = _player.position.y;
            bodyContact.Clear();
            var flags = body.Move(motion);
            bool below = (flags & CollisionFlags.Below) != 0;
            // 뛰어오르는 중(liftSpeed > 0)에 스친 면은 따지지 않는다.
            bool wasSliding = sliding;
            if (below && liftSpeed <= 0 && SteepUnder(out var steepNormal, out float steepFrom))
            {
                sliding = true;
                slideNormal = steepNormal;
                slideFrom = steepFrom;
                slideSettle = 0;
            }
            // 미끄러지다 설 수 있는 면에 닿아도 SlideSettleSeconds 동안 계속 닿아 있어야 선 것으로 본다.
            // 벽 아래 작은 턱에서 섰다·미끄러졌다가 프레임마다 바뀌면 착지·공중 자세가 번갈아 나와 부르르 떨었다(12-15).
            else if (below && wasSliding && slideSettle < SlideSettleSeconds)
            {
                slideSettle += dt;
                sliding = true;
            }
            else sliding = false;
            if (sliding)
            {
                // 내려가야 할 만큼 못 내려가면 걸린 시간을 센다(바깥으로 미는 힘이 그만큼 커짐).
                slideStuck = beforeY - _player.position.y < -motion.y * .3f ? slideStuck + dt : 0;
                // 비탈을 미끄러진 높이는 떨어진 높이로 치지 않는다(면을 떠나 떨어지는 높이부터 잰다). 카메라도 몸을 따라간다.
                // 70°보다 가파른 벽은 떨어지는 것과 같으므로 그대로 잰다(높은 절벽을 벽에 붙어 내려와 낙하 데미지를 피하지 않게).
                if (slideNormal.y > Mathf.Cos(70 * Mathf.Deg2Rad)) fallTop = null;
                jumpBase = null;
            }
            else slideStuck = 0;
            bodyGrounded = below && !sliding;
            if (bodyGrounded && liftSpeed < 0)
            {
                // 내려오다 땅에 닿은 순간: 그 속도만큼 무릎을 굽혀 받는다(SurvivorMotion.Land).
                if (liftSpeed < -LandSoftSpeed) playerMotion?.Land(-liftSpeed);
                liftSpeed = 0;
            }
            if (bodyGrounded) jumpBase = null;
            // 머리가 천장에 막히면 오르던 속도를 버린다(안 그러면 그 속도가 다할 때까지 천장에 붙어 떠 있음).
            // CollisionFlags.Above는 머리 쪽이 울퉁불퉁한 바위 벽에 스치기만 해도 켜져서, 벽 앞에서 뛰면 조금 오르다 떨어졌다(12-15).
            // 그래서 이번 프레임에 오르려던 높이의 30%도 못 올랐을 때만 막힌 것으로 본다. 벽에 스치면 벽을 따라 계속 오른다.
            if (liftSpeed > 0 && motion.y > 0 && _player.position.y - beforeY < motion.y * .3f) liftSpeed = 0;
            // 낙하 데미지: 공중에서 가장 높았던 발 높이에서 내려앉은 높이만큼.
            float footY = _player.position.y;
            if (Airborne) fallTop = fallTop.HasValue ? Mathf.Max(fallTop.Value, footY) : footY;
            else if (fallTop.HasValue)
            {
                LandFrom(fallTop.Value - footY);
                fallTop = null;
            }
        }

        // 발밑(캡슐 아래 반구)이 닿은 면이 서 있을 수 없을 만큼 가파른지. 방금 Move에서 몸이 실제로 닿은 면(BodyContact)을 본다.
        // 예전에는 아래로 쓸어 봤는데, 쓸기 공이 몸보다 가늘어 몸 옆에 붙은 거의 수직인 벽을 못 맞혀 벽에 선 채 다시 뛸 수 있었다(12-15).
        // 기준은 면마다 다르다(StandLimit): 보통은 비탈 한도(SlopeLimit, 50°), 이끼가 덮이는 바위는 초록으로 칠해지는 경사까지.
        // 윗면 가장자리 모서리에 걸치면 닿은 법선이 기울어 나오므로, 발 바로 아래로 쏜 레이가 설 수 있는 면에 닿으면 가파르지 않은 것으로 본다.
        bool SteepUnder(out Vector3 normal, out float standAngle)
        {
            normal = Vector3.up;
            standAngle = SlopeLimit;
            var feet = _player.position;
            Vector3 touched;
            Collider surface;
            if (bodyContact != null && bodyContact.HasGround)
            {
                touched = bodyContact.GroundNormal;
                surface = bodyContact.GroundCollider;
            }
            else
            {
                var origin = feet + Vector3.up * (BodyRadius + BodySkin + .05f);
                if (!Physics.SphereCast(origin, BodyRadius * .9f, Vector3.down, out var hit, .25f, standMask, QueryTriggerInteraction.Ignore))
                    return false;
                touched = hit.normal;
                surface = hit.collider;
            }
            float limit = StandLimitAt(surface, feet);
            if (touched.y >= limit) return false;
            if (Physics.Raycast(feet + Vector3.up * .1f, Vector3.down, out var flat, .35f, standMask, QueryTriggerInteraction.Ignore)
                && flat.normal.y >= StandLimitAt(flat.collider, feet))
                return false;
            // 거의 수직이거나 뒤집힌 면(튀어나온 바위 밑)은 법선이 수평에 가까워 미끄러질 방향이 없으므로 아래로만 떨어진다.
            normal = touched;
            // 늑대 굴 지붕처럼 평평해도 서지 못하는 면은 그대로 두면 미끄러질 방향이 없어 위에 머문다.
            // 구조물 가운데에서 바깥쪽으로 기운 면처럼 다뤄 가장자리로 미끄러져 내려오게 한다.
            if (limit > 1f && GimmickSpots.TryGetNoStand(surface, out var middle, out _))
            {
                var outward = feet - middle;
                outward.y = 0;
                if (outward.sqrMagnitude < 1e-4f) outward = _player.forward;
                normal = (outward.normalized * NoStandTilt.x + Vector3.up * NoStandTilt.y).normalized;
            }
            standAngle = Mathf.Acos(Mathf.Min(1f, limit)) * Mathf.Rad2Deg;
            return true;
        }

        // 이끼 바위 셰이더(BK_StandardLayer)의 값. 돌산 바위(IslandCliff1·2)의 초록 이끼·풀은 텍스처가 아니라 셰이더가 면 기울기로 칠한다:
        // 초록 정도 = _2ndColor.a × saturate(법선.y + _LayerPower)^_LayerThreshold (현재 0.55, 50 → 약 64°보다 완만하면 초록).
        static readonly int LayerPowerId = Shader.PropertyToID("_LayerPower"), LayerThresholdId = Shader.PropertyToID("_LayerThreshold"),
            LayerColorId = Shader.PropertyToID("_2ndColor"), LayerVertexColorId = Shader.PropertyToID("_UseVertexColor");
        // 충돌체마다 설 수 있는 가장 낮은 법선 y값(처음 밟을 때 재질을 보고 정해 둔다).
        readonly Dictionary<Collider, float> standLimits = new Dictionary<Collider, float>();

        // 이 충돌체 위에 서 있을 수 있는 가장 낮은 법선 y값. 이끼 바위는 초록이 절반 넘게 칠해지는 경사까지 서고(12-15 사용자: 색에 맞춤),
        // 그 밖의 면(지형·건축물·다른 바위)은 비탈 한도(50°)다.
        float StandLimit(Collider surface)
        {
            float normal = Mathf.Cos(SlopeLimit * Mathf.Deg2Rad);
            if (surface == null) return normal;
            if (standLimits.TryGetValue(surface, out float known)) return known;
            float limit = normal;
            var renderer = surface.GetComponent<Renderer>();
            if (renderer == null) renderer = surface.GetComponentInParent<Renderer>();
            if (renderer == null) renderer = surface.GetComponentInChildren<Renderer>();
            var material = renderer != null ? renderer.sharedMaterial : null;
            if (material != null && material.HasProperty(LayerPowerId) && material.HasProperty(LayerThresholdId) && material.HasProperty(LayerColorId)
                && !(material.HasProperty(LayerVertexColorId) && material.GetFloat(LayerVertexColorId) > .5f))
            {
                float alpha = material.GetColor(LayerColorId).a;
                // 셰이더는 지수를 0.001 + threshold × 0.999로 쓴다. 초록 = alpha × (y + power)^지수 = 0.5 인 y가 경계.
                float exponent = .001f + material.GetFloat(LayerThresholdId) * .999f;
                // 이끼가 절반도 안 칠해지는 재질(alpha ≤ 0.5)이면 보통 기준을 그대로 쓴다.
                if (alpha > .5f)
                    limit = Mathf.Clamp(Mathf.Pow(.5f / alpha, 1f / exponent) - material.GetFloat(LayerPowerId), .05f, 1f);
            }
            standLimits[surface] = limit;
            return limit;
        }

        // 안전 높이(SurvivalTuning)를 넘은 만큼 HP를 잃고, 골절 높이(7m) 이상이면 골절에 걸린다(12-15). 출혈은 걸지 않는다(맞은 것이 아니므로).
        void LandFrom(float height)
        {
            var t = Vitals.Tuning;
            float over = height - t.SafeFallHeight;
            if (over <= 0 || Health.Fainted) return;
            float damage = over * t.FallDamagePerMeter * (travelWear?.WornTravelGear ?? default).FallDamageMultiplier;
            if (!Health.TakeDamage(damage, _player.position)) return;
            RememberHurt($"떨어짐({height:0.0}m)", damage);
            if (height >= t.FractureFallHeight && footwear != null && footwear.FellHard())
                camp?.Notify("신고 있던 신발이 다 닳아 부서졌어요");
            // 기절할 만큼 다쳤으면 깨어날 때 상태이상이 처음으로 돌아가므로 골절은 걸지 않는다.
            if (Health.Fainted || height < t.FractureFallHeight)
            {
                camp?.Notify("높은 곳에서 떨어져 다쳤어요 (체력 -" + Mathf.CeilToInt(damage) + ")");
                return;
            }
            Effects.Apply(SurvivorStatusEffects.Effect.Fracture);
            camp?.Notify("높은 곳에서 떨어져 다리가 부러졌어요 (체력 -" + Mathf.CeilToInt(damage) + ") · 한동안 절뚝거려요");
        }

        void Advance(Hare h, float dt)
        {
            if (h.state == HareState.Dead)
            {
                Lie(h, dt);
                return;
            }
            var before = h.body.position;
            h.clock += dt;
            h.timer -= dt;
            h.leapWait -= dt;
            h.ledgeWait -= dt;
            h.scare -= dt;
            if (h.state == HareState.Leap) Fly(h, dt);
            else
            {
                Think(h, h.body.position);
                if (h.state != HareState.Leap) Travel(h, dt);
            }
            Animate(h, dt);
            if (dt > 0) h.velocity = (h.body.position - before) / dt;
        }

        void Think(Hare h, Vector3 p)
        {
            h.calm -= Time.deltaTime;
            // A missed arrow that landed nearby is fled from instead of the player for a while.
            // 그 사이에 생존자가 가까이 보이면 화살 자리 대신 생존자에게서 달아난다(12-18 사용자: 화살 쪽에서 달아나다 사람 쪽으로 옴).
            var survivor = NearestPlayer(p);
            if (h.scare > 0 && FlatGap(p, survivor) < HareSafe * HareSafe && Aware(p, .3f, survivor)) h.scare = 0;
            var away = p - (h.scare > 0 ? h.scareFrom : survivor); away.y = 0;
            float distance = away.magnitude;
            // 물체에 가려진 사람에게는 놀라지 않는다. 이미 달아나는 중이면 HareSafe만큼 멀어질 때까지 달아난다(12-23 사용자).
            bool alarmed = h.tame == null && (h.scare > 0 || h.calm <= 0 && distance < HareAlarm && (h.state == HareState.Run || Aware(p, .3f, survivor)));
            if (h.state != HareState.Run && h.state != HareState.Leap) h.corner.Reset();
            // 목책·벽 너머의 사람이거나 갇혀서 더 못 달아나면 그만 뛴다.
            else if (h.state == HareState.Run && (h.corner.Cornered(p, Time.deltaTime) || h.scare <= 0 && Barred(p, survivor)))
            {
                h.scare = 0;
                h.calm = CalmAfter;
                Rest(h);
                return;
            }
            var flee = distance > .03f ? away / distance : Flat(h.body.forward);

            if (h.perched)
            {
                if (h.state == HareState.Turn)
                {
                    if (Vector3.Angle(Flat(h.body.forward), h.heading) < 4) BeginLeap(h, DropLeap, h.leapTo, false);
                    return;
                }
                if (alarmed) h.timer = Mathf.Min(h.timer, .2f);
                if (h.timer > 0) return;
                if (FindWayDown(p, alarmed ? flee : Flat(h.body.forward), h.body.lossyScale.z, out h.heading, out h.leapTo))
                    h.state = HareState.Turn;
                else h.timer = .5f;
                return;
            }

            if (h.state == HareState.Run)
            {
                if (distance > HareSafe && h.scare <= 0) { Rest(h); return; }
                if (h.timer > 0) return;
            }
            else if (alarmed)
            {
                h.state = HareState.Run;
                h.leapWait = Random.Range(.6f, 2.2f);
            }
            else if (h.goal.HasValue)
            {
                HeadFor(h, p, h.goal.Value);
                return;
            }
            else
            {
                if (h.timer > 0) return;
                if (h.state != HareState.Idle && h.state != HareState.Graze) { Rest(h); return; }
                if (h.state == HareState.Idle && Random.value < .75f && GrassAt(p + h.body.forward * HareMouth * h.body.lossyScale.z))
                {
                    // Whole loops only, so the head is up again when the rabbit moves on.
                    h.state = HareState.Graze;
                    h.actionTime = 0;
                    h.timer = GrazeSeconds * Random.Range(1, 3);
                    return;
                }
                h.state = HareState.Walk;
                h.timer = Random.Range(1.2f, 2.8f);
                h.heading = OpenHeading(p, Quaternion.Euler(0, Random.Range(-95f, 95f), 0) * Flat(h.body.forward), false);
                return;
            }
            h.heading = OpenHeading(p, Quaternion.Euler(0, Random.Range(-25f, 25f), 0) * flee, h.ledgeWait <= 0);
            h.timer = Random.Range(.5f, .9f);
        }

        // 작물·미끼·먹이통으로 걸어가 먹는다(IslandField.Livestock).
        void HeadFor(Hare h, Vector3 p, Vector3 goal)
        {
            if (Arrived(h, goal))
            {
                if (h.state == HareState.Graze && h.timer > 0) return;
                h.state = HareState.Graze;
                h.actionTime = 0;
                h.timer = GrazeSeconds;
                return;
            }
            if (h.state == HareState.Walk && h.timer > 0) return;
            h.state = HareState.Walk;
            h.timer = .6f;
            h.heading = OpenHeading(p, Flat(goal - p), false);
        }

        void Travel(Hare h, float dt)
        {
            var p = h.body.position;
            bool running = h.state == HareState.Run;
            bool moving = running || h.state == HareState.Walk;
            float target = running ? HareRunSpeed : moving ? HareWalkSpeed : 0;
            h.speed = h.perched ? 0 : Mathf.MoveTowards(h.speed, target, dt * (running ? 16 : 8));
            if (moving || h.state == HareState.Turn)
                h.body.rotation = Quaternion.RotateTowards(h.body.rotation, Quaternion.LookRotation(h.heading),
                    dt * (h.state == HareState.Walk ? 200 : 720));

            var forward = Flat(h.body.forward);
            float step = h.speed * dt;
            if (step <= .00001f) return;
            step *= DugPace(p, forward);
            if (CanHareMove(p, forward, step, out var ground))
            {
                h.stuck = 0;
                h.body.position = EaseStep(h.body, ground);
                // The clip advances with the distance covered, so planted feet do not slide.
                float stride = Mathf.Lerp(HareWalkStride, HareRunStride, RunBlend(h.speed)) * h.body.lossyScale.z;
                float before = h.phase;
                h.phase = Mathf.Repeat(h.phase + step / stride, 1);
                // Leaps start as the hind feet land in front of the paws, ready to push.
                bool gathered = Mathf.Repeat(HareGather - before, 1) <= step / stride;
                if (running && gathered && h.speed > HareRunSpeed * .7f) TryLeap(h, forward);
            }
            else
            {
                if (running && TryClimb(h, forward)) return;
                // Stop at the shore or scenery and turn to the nearest way that is really open (or climbable).
                h.speed = 0;
                if (!moving) return;
                h.stuck += dt;
                if (h.stuck > StuckSeconds && Unwedge(p, out var free, out _))
                {
                    h.stuck = 0;
                    h.body.position = free;
                    h.heading = OpenHeading(free, h.heading, false);
                    return;
                }
                // Already facing the chosen way and still blocked: a rock corner slipped between the probes, so try elsewhere.
                bool cornered = Vector3.Angle(forward, h.heading) < 5;
                var wish = cornered ? Quaternion.Euler(0, Random.Range(60f, 300f), 0) * h.heading : h.heading;
                h.heading = OpenHeading(p, wish, running && !cornered && h.ledgeWait <= 0);
            }
        }

        void TryLeap(Hare h, Vector3 forward)
        {
            if (TryClimb(h, forward) || h.leapWait > 0) return;
            var p = h.body.position;
            float reach = LongLeap.reach * h.body.lossyScale.z;
            if (!CanMove(p, p + forward * reach, out var landing)) return;
            // 바닥 가장자리는 뛰어넘지 않고 걸어서 오르내린다(뛰는 길이 묶음 옆면을 뚫는다).
            if (StandsOnDeck(p) != StandsOnDeck(landing)) return;
            for (float d = .3f; d < reach + HareNose; d += .15f)
                if (!FootAt(p + forward * d, p.y, out var g) || ObstacleAt(g)) return;
            h.leapWait = Random.Range(2.5f, 5f);
            BeginLeap(h, LongLeap, landing, false);
        }

        bool TryClimb(Hare h, Vector3 forward)
        {
            if (h.ledgeWait > 0 || !FindLedge(h.body.position, forward, out var top)) return false;
            BeginLeap(h, HighLeap, top, true);
            return true;
        }

        void BeginLeap(Hare h, LeapStyle style, Vector3 to, bool ontoLedge)
        {
            bool fromLedge = h.perched;
            h.state = HareState.Leap;
            h.leap = style;
            h.leapFrom = h.body.position;
            h.leapTo = to;
            h.takeoffY = h.leapFrom.y;
            h.touchdownY = to.y;
            if (!fromLedge && FootAt(Vector3.Lerp(h.leapFrom, to, style.lead), h.leapFrom.y, out var g)) h.takeoffY = g.y;
            if (!ontoLedge && FootAt(Vector3.Lerp(h.leapFrom, to, 1 - style.tail), to.y, out g)) h.touchdownY = g.y;
            h.perched = ontoLedge;
            h.actionTime = 0;
            h.heading = Flat(to - h.leapFrom);
            h.body.rotation = Quaternion.LookRotation(h.heading);
        }

        // Push-off on the hind feet, a ballistic arc, then a landing on the fore paws.
        void Fly(Hare h, float dt)
        {
            var s = h.leap;
            float t = h.actionTime;
            float rate = t < s.takeoff ? s.takeoff / s.crouch
                : t < s.touchdown ? (s.touchdown - s.takeoff) / s.air : (1 - s.touchdown) / s.settle;
            t = h.actionTime = Mathf.Min(1, t + dt * rate);
            float air = Mathf.InverseLerp(s.takeoff, s.touchdown, t);
            float along, y;
            if (t < s.takeoff)
            {
                along = s.lead * t / s.takeoff;
                y = Mathf.Lerp(h.leapFrom.y, h.takeoffY, t / s.takeoff);
            }
            else if (t < s.touchdown)
            {
                along = Mathf.Lerp(s.lead, 1 - s.tail, air);
                y = Mathf.Lerp(h.takeoffY, h.touchdownY, air) + s.height * 4 * air * (1 - air);
            }
            else
            {
                float settle = (t - s.touchdown) / (1 - s.touchdown);
                along = Mathf.Lerp(1 - s.tail, 1, settle);
                y = Mathf.Lerp(h.touchdownY, h.leapTo.y, settle);
            }
            var position = Vector3.Lerp(h.leapFrom, h.leapTo, along);
            position.y = y;
            h.body.position = position;
            if (t < 1) return;

            h.ledgeWait = Random.Range(2f, 4f);
            if (h.perched)
            {
                h.speed = 0;
                Rest(h);
                return;
            }
            // LeapLong ends on the running pose, so the run picks up from the same phase.
            h.state = HareState.Run;
            h.speed = HareRunSpeed;
            h.phase = HareGather;
            h.timer = Mathf.Max(h.timer, .2f);
        }

        void Animate(Hare h, float dt)
        {
            bool leaping = h.state == HareState.Leap, grazing = h.state == HareState.Graze;
            if (leaping) h.action = h.leap.clip;
            else if (grazing)
            {
                h.action = GrazeClip;
                h.actionTime = Mathf.Repeat(h.actionTime + dt / GrazeSeconds, 1);
            }
            h.actionWeight = Mathf.MoveTowards(h.actionWeight, leaping || grazing ? 1 : 0, dt * (leaping ? 14 : 8));
            float run = RunBlend(h.speed);
            h.motion.Act(h.action, h.actionTime, h.actionWeight);
            h.motion.Pose(h.clock, h.phase, Mathf.Clamp01(h.speed / HareWalkSpeed) * (1 - run), run);
        }

        static void Rest(Hare h)
        {
            h.state = HareState.Idle;
            h.timer = Random.Range(1.2f, 3.5f);
        }

        static float RunBlend(float speed) => Mathf.InverseLerp(HareWalkSpeed, HareRunSpeed, speed);

        static Vector3 Flat(Vector3 direction)
        {
            direction.y = 0;
            return direction.normalized;
        }

        // Returns the open direction closest to the desired one. A rock counts as open only if the rabbit may climb it.
        Vector3 OpenHeading(Vector3 from, Vector3 desired, bool mayClimb)
        {
            bool Open(Vector3 way) => CanHareMove(from, way, .04f, out _) && CanHareMove(from, way, .4f, out _)
                || mayClimb && CanMove(from, from + way * .6f, out _) && FindLedge(from, way, out _);
            for (int turn = 0; turn <= 180; turn += 30)
            {
                var right = Quaternion.Euler(0, turn, 0) * desired;
                if (Open(right)) return right;
                var left = Quaternion.Euler(0, -turn, 0) * desired;
                if (Open(left)) return left;
            }
            return desired;
        }

        // Rocks below the player's collision ray still stop a rabbit, unless it already overlaps one.
        bool CanHareMove(Vector3 from, Vector3 way, float step, out Vector3 ground)
        {
            if (!CanMove(from, from + way * step, out ground)) return false;
            if (ObstacleAt(from)) return true;
            // Sample the whole way to the nose, so a probe cannot skip over a small rock.
            int samples = 1 + Mathf.CeilToInt(step / .1f);
            for (int i = 0; i <= samples; i++)
                if (FootAt(from + way * (HareNose + step * i / samples), from.y, out var nose) && ObstacleAt(nose)) return false;
            return true;
        }

        bool SceneryAt(Vector3 ground, float above, out RaycastHit hit)
        {
            return world.Obstacle(new Ray(ground + Vector3.up * above, Vector3.down), out hit, above);
        }

        bool ObstacleAt(Vector3 ground) => SceneryAt(ground, .6f, out var hit) && hit.point.y - ground.y > LedgeMin;

        bool FlatTop(Vector3 at, float feet, out Vector3 top)
        {
            at.y = feet;
            bool found = SceneryAt(at, LedgeMax, out var hit) && hit.normal.y > .9f && hit.point.y - feet > LedgeMin;
            top = hit.point;
            return found;
        }

        // Looks ahead for a flat rock top that is low enough to reach and wide enough to stand on.
        bool FindLedge(Vector3 from, Vector3 way, out Vector3 top)
        {
            var side = Vector3.Cross(Vector3.up, way) * LedgeRoom;
            var along = way * LedgeRoom;
            top = default;
            bool found = false;
            for (float d = .4f; d <= 1.4f; d += .06f)
            {
                var q = from + way * d;
                bool stands = FlatTop(q, from.y, out var t) && FlatTop(q + side, from.y, out _) && FlatTop(q - side, from.y, out _)
                    && FlatTop(q + along, from.y, out _) && FlatTop(q - along, from.y, out _);
                if (stands)
                {
                    top = t;
                    if (found) return true;
                    found = true;
                }
                else if (found) return true;
            }
            return found;
        }

        bool FindWayDown(Vector3 from, Vector3 desired, float scale, out Vector3 way, out Vector3 landing)
        {
            float reach = DropLeap.reach * scale;
            for (int turn = 0; turn <= 180; turn += 20)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    way = Quaternion.Euler(0, turn * sign, 0) * desired;
                    if (CanMove(from, from + way * reach, out landing) && !ObstacleAt(landing)
                        && GroundAt(landing + way * HareNose, out var nose) && !ObstacleAt(nose)
                        && GroundAt(landing - way * HareNose, out var tail) && !ObstacleAt(tail)) return true;
                }
            way = desired;
            landing = from;
            return false;
        }

        // Splits the grass blades out of the scenery mesh: their positions feed the rabbits,
        // and the collider keeps only trees and rocks so blades never block a ray.
        Mesh SplitGrass(Transform part, Mesh source)
        {
            var vertices = source.vertices;
            var triangles = source.triangles;
            var solid = new List<int>(triangles.Length);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                var a = part.TransformPoint(vertices[triangles[i]]);
                var b = part.TransformPoint(vertices[triangles[i + 1]]);
                var c = part.TransformPoint(vertices[triangles[i + 2]]);
                float shortest = Mathf.Min((a - b).magnitude, Mathf.Min((b - c).magnitude, (c - a).magnitude));
                if (shortest < GrassBladeWidth)
                {
                    var root = a.y < b.y ? a : b;
                    if (c.y < root.y) root = c;
                    var cell = GrassCell(root);
                    if (!grass.TryGetValue(cell, out var blades)) grass[cell] = blades = new List<Vector3>();
                    blades.Add(root);
                }
                else { solid.Add(triangles[i]); solid.Add(triangles[i + 1]); solid.Add(triangles[i + 2]); }
            }
            var mesh = new Mesh { name = "Solid scenery", indexFormat = source.indexFormat };
            mesh.vertices = vertices;
            mesh.SetTriangles(solid, 0);
            return mesh;
        }

        static Vector2Int GrassCell(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / GrassReach), Mathf.FloorToInt(p.z / GrassReach));

        bool GrassAt(Vector3 point)
        {
            var center = GrassCell(point);
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                {
                    if (!grass.TryGetValue(center + new Vector2Int(x, z), out var blades)) continue;
                    foreach (var blade in blades)
                    {
                        var d = blade - point; d.y = 0;
                        if (d.sqrMagnitude < GrassReach * GrassReach) return true;
                    }
                }
            return false;
        }

        // ---- Picking up rabbits

        Hare NearestBody()
        {
            Hare nearest = null;
            var pick = new InteractPick();
            foreach (var h in hares)
            {
                if (h.state != HareState.Dead) continue;
                var gap = h.ragdoll.Center - _player.position;
                if (Mathf.Abs(gap.y) > PickHeight) continue;
                if (!Facing(h.ragdoll.Center)) continue;
                gap.y = 0;
                if (gap.sqrMagnitude < PickRange * PickRange && pick.Take(h.ragdoll.Center, gap.sqrMagnitude)) nearest = h;
            }
            return nearest;
        }

        // E 대상이 캐릭터 정면에 있는지(12-11). gap은 물건 가장자리까지 거리(m, 모르면 음수).
        bool Facing(Vector3 point, float gap = -1f) => InteractFacing.Faces(_player.position, point, gap);

        // Flat squared distance from the player.
        float Gap(Vector3 point)
        {
            var gap = point - _player.position; gap.y = 0;
            return gap.sqrMagnitude;
        }

        FieldRat NearestRat()
        {
            FieldRat nearest = null;
            var pick = new InteractPick();
            foreach (var r in rats)
            {
                if (!r.Lying || Mathf.Abs(r.TailTip.y - _player.position.y) > PickHeight) continue;
                if (!Facing(r.TailTip)) continue;
                float gap = Gap(r.TailTip);
                if (gap < PickRange * PickRange && pick.Take(r.TailTip, gap)) nearest = r;
            }
            return nearest;
        }

        void BeginPick(Vector3 target)
        {
            pickTime = 0;
            approachTime = 0;
            kneeling = gripped = hung = false;
            var way = target - _player.position; way.y = 0;
            pickFacing = way.sqrMagnitude > .02f ? way.normalized : Flat(_player.forward);
        }

        // The same kneel and reach as for a rabbit, but the hand takes the end of the tail.
        void PickUp(FieldRat r)
        {
            pickedRat = r;
            BeginPick(r.TailTip);
            SpearsBack(PullSpears(r));
            ArrowsBack(ReturnArrows(a => a.rat == r));
            for (int i = arrows.Count - 1; i >= 0; i--)
            {
                if (arrows[i].rat != r) continue;
                if (arrows[i].body) Destroy(arrows[i].body.gameObject);
                arrows.RemoveAt(i);
            }
        }

        // A squirrel is taken by the tip of its tail, a bird by its feet. Arrows in it are pulled out first.
        void PickUp(TreeCritters.Critter c)
        {
            pickedCritter = c;
            BeginPick(TreeCritters.Grip(c));
            SpearsBack(PullSpears(c));
            ArrowsBack(ReturnArrows(a => a.body && a.body.IsChildOf(c.Root)));
            for (int i = arrows.Count - 1; i >= 0; i--)
            {
                if (!arrows[i].body || !arrows[i].body.IsChildOf(c.Root)) continue;
                Destroy(arrows[i].body.gameObject);
                arrows.RemoveAt(i);
            }
        }

        void PickUp(Hare h)
        {
            picked = h;
            BeginPick(h.ragdoll.Ears);
            // The arrows are pulled out first.
            SpearsBack(PullSpears(h));
            ArrowsBack(ReturnArrows(a => a.hare == h));
            for (int i = arrows.Count - 1; i >= 0; i--)
            {
                if (arrows[i].hare != h) continue;
                if (arrows[i].body) Destroy(arrows[i].body.gameObject);
                arrows.RemoveAt(i);
            }
            // It is no longer a body on the ground, so it is neither cleared nor hit by arrows.
            hares.Remove(h);
            carried.Add(h);
            hungOrder.Add(h);
        }

        void UpdatePickUp(float dt)
        {
            // 건설·나무 베기 중에는 줍기·손질을 시작하지 않는다(같은 E·F 키를 쓴다).
            // 치료·휴식·경직 중에도 짐승을 줍거나 손질하지 않는다(무릎을 이미 꿇고 있다).
            waterHere = WaterKind.None;
            campHere = null;
            nearDish = null;
            nearBush = -1;
            aimedBush = -1;
            bushAim = BushAim.None;
            if (!Picking && !butchering && (swimming || MovementLocked || Stunned || treating || Resting || Climbing || allyHeld))
            {
                nearby = null;
                nearbyRat = null;
                nearbyCritter = null;
                carcass = null;
                return;
            }
            if (!Picking)
            {
                UpdateButcher(dt);
                if (butchering)
                {
                    nearby = null;
                    nearbyRat = null;
                    nearbyCritter = null;
                    return;
                }
                nearby = aiming ? null : NearestBody();
                nearbyRat = aiming ? null : NearestRat();
                nearbyCritter = aiming ? null : critters.NearestDead(_player.position, PickRange, PickHeight);
                if (aiming) return;
                // 토끼·쥐·작은 짐승 가운데 하나만 내놓는다.
                var pick = new InteractPick();
                if (nearby != null) pick.Take(nearby.ragdoll.Center, Gap(nearby.ragdoll.Center));
                if (nearbyRat != null)
                {
                    if (pick.Take(nearbyRat.TailTip, Gap(nearbyRat.TailTip))) nearby = null;
                    else nearbyRat = null;
                }
                if (nearbyCritter != null)
                {
                    var middle = TreeCritters.Center(nearbyCritter);
                    if (pick.Take(middle, Gap(middle)))
                    {
                        nearby = null;
                        nearbyRat = null;
                    }
                    else nearbyCritter = null;
                }
                // 허리가 차서 못 주울 때는 후보로 내지 않는다(옆의 다른 것을 막지 않게). 손질을 E로 하는 씬은 쓰러진 짐승도 여기서 겨룬다.
                bool canCarry = nearby != null ? !belt.Full : nearbyRat != null ? carriedRats.Count < RatCapacity
                    : nearbyCritter != null && carriedCritters.Count < CritterCapacity;
                if (canCarry) bodyOffer.Show(nearby != null ? nearby.ragdoll.Center : nearbyRat != null ? nearbyRat.TailTip : TreeCritters.Center(nearbyCritter));
                else if (CarcassTakesE) bodyOffer.Show(CarcassPoint(carcass));
                // 로컬 멀티에서는 먼저 방장에게 "내가 줍는다"를 받아야 줍는다(MayTake, 받으면 TakeGranted가 줍기 시작).
                if (canCarry && bodyOffer.Wins && HuntInput.InteractTapped)
                {
                    if (nearby != null) { if (MayTake(nearby)) PickUp(nearby); }
                    else if (nearbyRat != null) { if (MayTake(nearbyRat)) PickUp(nearbyRat); }
                    else if (MayTake(nearbyCritter)) PickUp(nearbyCritter);
                    return;
                }
                if (hungOrder.Count > 0 && HuntInput.DropPressed)
                {
                    PutDown();
                    dropTimer = DropHold;
                }
                else if (hungOrder.Count > 0 && HuntInput.DropHeld && (dropTimer -= dt) <= 0)
                {
                    PutDown();
                    dropTimer = DropRepeat;
                }
                // At the fire, E takes off roasted meat, puts raw meat on the spit, or adds a log.
                // 퀵슬롯이 있는 씬: E로 다 된 것을 꺼내고, 꺼낼 것이 없으면 손에 든 것(장작·고기·물)을 넣는다(12-11, 예전엔 들고 좌클릭).
                // 꺼내면 모닥불 앞에 쪼그려 앉아 꼬챙이에서 빼는 동작을 한다(효과는 바로).
                if (UseMeal()) return;
                campHere = NearCamp;
                campUsable = campHere != null && CanUseCamp(campHere);
                if (campUsable) campOffer.Show(campHere.Fire);
                if (campUsable && campOffer.Wins && UsePotAt(campHere)) return;
                if (campUsable && campOffer.Wins && HuntInput.InteractTapped && !ActionBusy)
                {
                    var fire = campHere;
                    if (heldItem == null)
                    {
                        if (fire.TakeOutAction() != null) ActAtFire(fire, SurvivorMotion.Activity.CookTake, () => fire.Interact());
                        else fire.Interact();
                    }
                    else if (fire.TakeOutAction() != null) ActAtFire(fire, SurvivorMotion.Activity.CookTake, () => fire.TakeOut());
                    else if (HeldType is ResourceType put) UseAtFire(fire, put);
                }
                if (Airborne) return;
                // E(12-11, 예전엔 맨손 좌클릭): 열매가 열린 덤불이면 열매 따기, 아니면 가지·풀 꺾기.
                bushes ??= NewBushes();
                nearBush = bushes.Find(_player.position, BushReach);
                // 손 닿는 덤불 가운데 캐릭터 정면에 있는 것(12-11, 카메라 기준 아님). 없으면 가장 가까운 덤불(가운데 점 표시용).
                aimedBush = nearBush >= 0 ? bushes.FindAimed(_player.position, BushReach, _player.forward) : -1;
                if (aimedBush >= 0) nearBush = aimedBush;
                bushAim = aimedBush >= 0 ? AimAtBush(aimedBush) : BushAim.None;
                if (bushAim == BushAim.Berries || bushAim == BushAim.Branches && bushes.CanStrip(nearBush)) bushOffer.Show(bushes.Center(nearBush));
                if (bushAim != BushAim.None && bushOffer.Wins && !ActionBusy && HuntInput.InteractTapped)
                {
                    if (bushAim == BushAim.Berries) TryPickBerries(nearBush);
                    else if (bushes.CanStrip(nearBush)) StripBush(nearBush);
                }
                // 물가: E로 손으로 떠 마시고, 빈 그릇을 들고 있으면 E로 그릇에 뜬다(12-11, 예전엔 들고 좌클릭).
                // 퀵슬롯이 없는 씬은 예전처럼 E로 그릇에 뜨고, 그릇이 없으면 마신다.
                waterHere = waterMap != null ? waterMap.WaterNear(_player.position, WaterReach) : WaterKind.None;
                if (waterHere != WaterKind.None && !WaterWithinHand(waterHere)) waterHere = WaterKind.None;
                if (waterHere == WaterKind.None) return;
                OfferWater();
                // 마시는 중·물가로 걸어가는 중에는 다시 마시지 않는다.
                if (waterOffer.Wins && !ActionBusy && HuntInput.InteractTapped)
                {
                    if (heldItem == null) ScoopWater(waterHere);
                    else if (Holding(ResourceType.Bowl)) ScoopWithBowl(waterHere, ResourceType.Bowl);
                    else if (Holding(ResourceType.CoconutShell)) ScoopWithBowl(waterHere, ResourceType.CoconutShell);
                    else if (Holding(ResourceType.Bottle)) ScoopWithBowl(waterHere, ResourceType.Bottle);
                    else DrinkByHand(waterHere);
                }
                return;
            }
            if (!kneeling) return;
            pickTime += dt;
            if (!gripped && pickTime >= KneelSeconds + GripSeconds * .5f)
            {
                gripped = true;
                gripPoint = archer.RightFist;
                if (picked != null) belt.Grip(picked.ragdoll);
                else if (pickedRat != null) pickedRat.Grab(gripPoint);
                else critters.Hold(pickedCritter);
            }
            if (!hung && pickTime >= KneelSeconds + GripSeconds + RiseSeconds)
            {
                hung = true;
                if (picked != null) belt.Hang(picked.ragdoll);
            }
            if (pickTime < KneelSeconds + GripSeconds + RiseSeconds + TieSeconds) return;
            if (picked != null)
            {
                belt.LetGo();
                picked = null;
                return;
            }
            if (pickedCritter != null)
            {
                carriedCritters.Add(pickedCritter);
                hungOrder.Add(pickedCritter);
                pickedCritter = null;
                return;
            }
            pickedRat.Pin(Belt.Layer);
            carriedRats.Add(pickedRat);
            hungOrder.Add(pickedRat);
            pickedRat = null;
        }

        // Walks to the spot from which the right hand reaches the ears. True while still walking.
        bool Approach(float dt)
        {
            if (!Picking || kneeling) return false;
            approachTime += dt;
            _player.rotation = Quaternion.RotateTowards(_player.rotation, Quaternion.LookRotation(pickFacing), dt * 600);
            var right = Vector3.Cross(Vector3.up, pickFacing);
            var gap = PickTarget - pickFacing * EarsAhead - right * EarsAside - _player.position; gap.y = 0;
            float left = gap.magnitude, step = Mathf.Min(left, ApproachSpeed * dt);
            bool arrived = left < .01f, turned = Quaternion.Angle(_player.rotation, Quaternion.LookRotation(pickFacing)) < 1;
            bool moved = false;
            if (!arrived) moved = MovePlayer(gap / left * step) > step * .5f;
            // If something is in the way, it kneels where it is.
            kneeling = turned && (arrived || !moved) || approachTime > ApproachLimit;
            return moved;
        }

        // Kneel, take the ears, stand up with the rabbit in hand, then tie its feet to the belt and let go of the ears.
        void PosePickUp()
        {
            if (!Picking || !kneeling)
            {
                // Butchering kneels the same way, with the right hand sawing to and fro over the body.
                // 쓰러져 있을 때도 같은 자세로 무릎을 꿇는다(손은 뻗지 않음).
                float low = Mathf.Max(butcherKneel, injuryKneel);
                kneelNow = low;
                var cut = butcherPoint + _player.right * (butchering ? .06f * Mathf.Sin(Time.time * 15) : 0);
                cut.y = Mathf.Max(cut.y, _player.position.y + HandClearance);
                // 손질·기절·치료 자세는 이제 클립(SurvivorMotion의 활동)이 하므로 절차 무릎 꿇기·손 뻗기는 끈다.
                // kneelNow는 카메라가 낮아지는 정도로 계속 쓴다.
                // 모닥불 창을 열어 둔 동안은 쪼그려 앉아 있는다(FaceStation).
                motionCrouch = stationKneel;
                archer.PickUp(0, 0, 0, cut);
                return;
            }
            float rise = Mathf.SmoothStep(0, 1, (pickTime - KneelSeconds - GripSeconds) / RiseSeconds);
            float tie = Mathf.SmoothStep(0, 1, (pickTime - KneelSeconds - GripSeconds - RiseSeconds) / (TieSeconds * .5f));
            float kneel = Mathf.SmoothStep(0, 1, pickTime / KneelSeconds) - rise;
            float end = KneelSeconds + GripSeconds + RiseSeconds + TieSeconds;
            float reachOut = Mathf.SmoothStep(0, 1, pickTime / KneelSeconds) * Mathf.SmoothStep(0, 1, (end - pickTime) / (TieSeconds * .4f));
            var hand = gripped ? gripPoint : PickTarget;
            hand.y = Mathf.Max(hand.y, _player.position.y + HandClearance);
            hand = Vector3.Lerp(hand, _player.TransformPoint(CarryAt), rise);
            hand = Vector3.Lerp(hand, _player.TransformPoint(TieAt), tie);
            kneelNow = kneel;
            // 쪼그려 앉는 몸은 클립(Crouch)이, 짐승을 집는 오른손만 Archer가 맞춘다.
            motionCrouch = kneel;
            archer.PickUp(0, reachOut, rise, hand);
        }

        // A rat in the hand hangs by its tail from the fingers and is carried to its place on the belt while the hand ties it on.
        // Only the hold points are set here; the ragdolls follow them in the physics steps. Call after the survivor has been posed.
        void HangRats()
        {
            if (pickedRat != null && gripped)
            {
                var anchor = archer.RightFist;
                if (hung)
                {
                    float tie = Mathf.SmoothStep(0, 1, (pickTime - KneelSeconds - GripSeconds - RiseSeconds) / TieSeconds);
                    anchor = Vector3.Lerp(anchor, belt.Waist(RatPlaces[carriedRats.Count]), tie);
                }
                pickedRat.HoldAt(anchor);
            }
            float dt = Time.deltaTime;
            if (pickedCritter != null && gripped)
            {
                var anchor = archer.RightFist;
                if (hung)
                {
                    float tie = Mathf.SmoothStep(0, 1, (pickTime - KneelSeconds - GripSeconds - RiseSeconds) / TieSeconds);
                    anchor = Vector3.Lerp(anchor, belt.Waist(CritterPlaces[carriedCritters.Count]), tie);
                }
                critters.HoldAt(pickedCritter, anchor, _player.forward, dt);
            }
            for (int i = 0; i < carriedCritters.Count; i++)
            {
                // Belly against the survivor, back facing out from the waist.
                var place = CritterPlaces[i];
                var inward = belt.Facing * -new Vector3(place.x, 0, place.z);
                critters.HoldAt(carriedCritters[i], belt.Waist(place), inward, dt);
            }
            var facing = belt.Facing;
            for (int i = 0; i < carriedRats.Count; i++)
            {
                var place = RatPlaces[i];
                var outward = new Vector3(place.x, 0, place.z).normalized;
                // Tucked under the belt by the rump: head down and a little forward, back facing out from the hip.
                carriedRats[i].PinAt(belt.Waist(place + RatTuck + outward * RatOut),
                    facing * Quaternion.LookRotation(RatHang, outward));
            }
        }

        // Unties the last rabbit or rat hung and returns it, now a body on the ground.
        object PutDown()
        {
            var last = hungOrder[hungOrder.Count - 1];
            hungOrder.RemoveAt(hungOrder.Count - 1);
            if (last is TreeCritters.Critter critter)
            {
                carriedCritters.Remove(critter);
                critters.Release(critter, Flat(_player.forward) * DropPush * .6f);
                return critter;
            }
            if (last is FieldRat rat)
            {
                carriedRats.Remove(rat);
                // Let go of the tail; it drops beside the survivor and settles.
                rat.Drop();
                return rat;
            }
            var h = carried[carried.Count - 1];
            carried.RemoveAt(carried.Count - 1);
            belt.Release(Flat(_player.forward) * DropPush + Vector3.up * DropLift);
            h.deadTime = 0;
            h.settled = false;
            hares.Add(h);
            return h;
        }

        // ---- Butchering

        // 손질은 돌칼을 손에 들고 좌클릭 길게로만 한다(12-15 사용자). 퀵슬롯이 없는 사냥 테스트 씬은 칼을 들 수 없어 예전처럼 E 길게.
        bool ButcherWithE => heldItem == null;

        // 쓰러진 짐승도 E 대상인지. 돌칼로 손질하는 씬에서는 아니다.
        bool CarcassTakesE => ButcherWithE && carcass != null;

        // Held near a shot body: step up to it, kneel, and cut it up while the button stays held. Letting go stops it.
        void UpdateButcher(float dt)
        {
            butcherWalked = false;
            if (!butchering)
            {
                carcass = aiming ? null : NearestCarcass();
                butcherKneel = Mathf.MoveTowards(butcherKneel, 0, dt / ButcherKneelSeconds);
                if (!knifeButcherStarted && !(ButcherWithE && HuntInput.InteractHoldStarted && (carcass != null ? bodyOffer.Wins : NothingToUse))) return;
                // With nothing on the ground nearby (and away from the fire), E held takes the last one off the belt and cuts it up there.
                if (carcass == null && BeltButcher) carcass = PutDown();
                if (carcass == null) return;
                if (WorkTired)
                {
                    camp.Notify(TiredLine);
                    return;
                }
                butchering = true;
                butcherWithKnife = knifeButcherStarted;
                butcherTime = butcherApproach = 0;
                // 손질은 바로 시작하고 방장에게 알린다. 다른 사람이 먼저였으면 몸이 사라져 손질이 멈춘다.
                ClaimForButcher(carcass);
            }
            bool held = butcherWithKnife ? HeldMelee == MeleeWeapon.Knife && HuntInput.FireHeld && Application.isFocused && !PlayerFocus.CursorWanted : HuntInput.InteractHeld;
            if (!held || !Present(carcass))
            {
                butchering = false;
                return;
            }
            butcherPoint = CarcassPoint(carcass);
            var way = butcherPoint - _player.position; way.y = 0;
            float apart = way.magnitude;
            if (apart > .01f) _player.rotation = Quaternion.RotateTowards(_player.rotation, Quaternion.LookRotation(way / apart), dt * 600);
            butcherApproach += dt;
            if (butcherKneel <= 0 && apart > ButcherReach + .03f && butcherApproach < ApproachLimit)
            {
                float step = Mathf.Min(apart - ButcherReach, ApproachSpeed * dt);
                // If something is in the way, it kneels where it is.
                if (MovePlayer(way / apart * step) > step * .5f)
                {
                    butcherWalked = true;
                    return;
                }
            }
            butcherKneel = Mathf.MoveTowards(butcherKneel, 1, dt / ButcherKneelSeconds);
            if (butcherKneel < 1) return;
            butcherTime += dt;
            SpendSteadyWork(dt);
            if (butcherTime < ButcherDuration(carcass))
            {
                if (!WorkTired) return;
                butchering = false;
                camp.Notify(TiredLine);
                return;
            }
            Butcher(carcass);
            butchering = false;
            carcass = null;
        }

        static float ButcherDuration(object body) => body is FieldBoar || body is FieldWolf || body is FieldDeer ? BoarButcherSeconds : ButcherSeconds;

        // E held with no body on the ground in reach: butcher the last one on the belt. At the fire, E is for the spit instead.
        bool BeltButcher => ButcherWithE && _butcherFromBelt && !aiming && hungOrder.Count > 0 && NearCamp == null;

        // The nearest rabbit, rat, squirrel or bird lying dead on the ground within reach. Bodies on the belt are not offered.
        object NearestCarcass()
        {
            object best = null;
            float bestGap = PickRange * PickRange;
            foreach (var h in hares)
            {
                if (h.state != HareState.Dead || Mathf.Abs(h.ragdoll.Center.y - _player.position.y) > PickHeight) continue;
                if (!Facing(h.ragdoll.Center)) continue;
                float gap = Gap(h.ragdoll.Center);
                if (gap >= bestGap) continue;
                bestGap = gap;
                best = h;
            }
            foreach (var r in rats)
            {
                if (!r.Lying || Mathf.Abs(r.Center.y - _player.position.y) > PickHeight) continue;
                if (!Facing(r.Center)) continue;
                float gap = Gap(r.Center);
                if (gap >= bestGap) continue;
                bestGap = gap;
                best = r;
            }
            var c = critters.NearestDead(_player.position, PickRange, PickHeight);
            if (c != null && Gap(TreeCritters.Center(c)) < bestGap)
            {
                bestGap = Gap(TreeCritters.Center(c));
                best = c;
            }
            // 멧돼지는 몸이 커서 몸통 중심이 조금 멀어도 손이 닿는다.
            foreach (var b in boars)
            {
                if (!b.Lying || Mathf.Abs(b.Center.y - _player.position.y) > PickHeight) continue;
                float reach = Mathf.Max(0, Mathf.Sqrt(Gap(b.Center)) - BoarReachBonus), gap = reach * reach;
                if (!Facing(b.Center, reach)) continue;
                if (gap >= bestGap) continue;
                bestGap = gap;
                best = b;
            }
            NearestWolfCarcass(ref best, ref bestGap);
            NearestDeerCarcass(ref best, ref bestGap);
            NearestPupCarcass(ref best, ref bestGap);
            return best;
        }

        const float BoarReachBonus = .5f;

        Vector3 CarcassPoint(object body) =>
            body is Hare h ? h.ragdoll.Center : body is FieldRat r ? r.Center : body is FieldBoar b ? b.Center : body is FieldWolf w ? w.Center : body is FieldDeer d ? d.Center : body is FieldWolfPup pp ? pp.Center
            : TreeCritters.Center((TreeCritters.Critter)body);

        bool Present(object body) =>
            body is Hare h ? h.state == HareState.Dead && hares.Contains(h)
            : body is FieldRat r ? r.Lying && rats.Contains(r)
            : body is FieldBoar b ? b.Lying && boars.Contains(b)
            : body is FieldWolf w ? w.Lying && wolves.Contains(w)
            : body is FieldDeer d ? d.Lying && deer.Contains(d)
            : body is FieldWolfPup pp ? pp.Lying && pups.Contains(pp)
            : body is PackCritters.Critter shark ? shark.Dead && packCritters != null && packCritters.Has(shark)
            : body is TreeCritters.Critter c && !c.carried && critters.Has(c);

        // 손질 안내. 돌칼을 들지 않았으면 무엇이 필요한지 알려 준다.
        string ButcherHint()
        {
            string name = RotName(carcass);
            if (ButcherWithE) return "[E 길게] " + name + " 손질";
            if (HeldMelee == MeleeWeapon.Knife) return "[좌클릭 길게] " + name + " 손질";
            if (supplies != null && supplies.Get(ResourceType.SwissKnife) > 0) return "맥가이버 칼을 들어야 손질할 수 있어요";
            return supplies != null && supplies.Get(ResourceType.StoneKnife) > 0 ? "돌칼을 들어야 손질할 수 있어요" : "손질하려면 돌칼을 만들어야 해요";
        }

        static string CarcassName(object body) =>
            body is Hare ? "토끼" : body is FieldRat ? "쥐" : body is FieldBoar ? "멧돼지" : body is FieldWolf ? "늑대" : body is FieldDeer ? "사슴" : body is FieldWolfPup ? "새끼 늑대" : ((TreeCritters.Critter)body).chicken ? "닭" : ((TreeCritters.Critter)body).bird ? "새" : "다람쥐";

        // The body is taken away, with the arrows in it, and what it gives goes into the pack.
        void Butcher(object body)
        {
            var gained = new System.Text.StringBuilder();
            // 고기·가죽은 가방이 아니라 바닥에 나온다(12-23 사용자). 가방이 가득 차도 사라지지 않고 남는다.
            var toBody = Vector3.ProjectOnPlane(CarcassPoint(body) - _player.position, Vector3.up);
            var dropWay = toBody.sqrMagnitude > 1e-4f ? toBody.normalized : _player.forward;
            foreach (var (item, amount) in YieldNow(body))
            {
                if (supplies != null) DropFromBush(item, amount, dropWay);
                else camp.Add(Camp.ItemOf(item), amount);
                gained.Append(gained.Length > 0 ? ", " : "").Append(ResourceTypeNames.Korean(item)).Append(' ').Append(amount);
            }
            // 몸에 박혀 있던 내 화살은 뽑아 가방에 넣는다.
            int arrowsBack = ReturnArrows(a => InBody(a, body));
            if (arrowsBack > 0) gained.Append(", 화살 ").Append(arrowsBack);
            // 몸에 꽂혀 있던 내 창도 뽑아 가방에 넣는다(12-11).
            int spearsBack = PullSpears(body);
            if (spearsBack > 0) gained.Append(", 창 ").Append(spearsBack);
            if (spearsBroken > 0) gained.Append(", 창은 부서졌어요");
            string bodyName = RotName(body);
            LeaveRemains(CarcassPoint(body), RemainsSize(body), RemainsKind(body));
            RemoveCarcass(body);
            camp.Notify(bodyName + " 손질: " + gained);
        }

        // 신선한 몸을 손질해서 나오는 것(썩으면 IslandField.Rot의 RottedYield가 줄인다). 방장 장부(IslandField.Net TryGetButcherYield)도 같은 표를 쓴다.
        static (ResourceType Item, int Amount)[] ButcherYield(object body)
        {
            if (body is Hare) return new[] { (ResourceType.RabbitMeat, 2), (ResourceType.Hide, 1) };
            // 쥐는 섬에 나오지 않는다(12-29 사용자). 사냥 테스트 씬에만 있어 종류별 고기를 두지 않는다.
            if (body is FieldRat) return new[] { (ResourceType.SmallMeat, 1) };
            if (body is FieldBoar) return new[] { (ResourceType.BoarMeat, 4), (ResourceType.Hide, 2) };
            // 늑대는 새끼·우두머리까지 같은 고기이고 개수만 다르다(12-29 사용자, 개수는 GDD 6-3).
            if (body is FieldWolf w) return new[] { (ResourceType.WolfMeat, w.Alpha ? 4 : 2), (ResourceType.Hide, w.Alpha ? 3 : 2) };
            // 임시 값. 기획 표(Animal 3102)가 정해지면 바꾼다.
            if (body is FieldDeer) return new[] { (ResourceType.Venison, 4), (ResourceType.Hide, 2) };
            if (body is FieldWolfPup) return new[] { (ResourceType.WolfMeat, 1) };
            // 죽은 상어: 손질 없이 E로 고기만 얻는다(IslandField.Pack TakeShark). 방장 장부도 이 표를 쓴다.
            if (body is PackCritters.Critter) return new[] { (ResourceType.SharkMeat, SharkMeat) };
            return body is TreeCritters.Critter c && c.bird
                ? new[] { (c.chicken ? ResourceType.ChickenMeat : ResourceType.BirdMeat, 1), (ResourceType.Feather, 2) }
                : new[] { (ResourceType.Meat, 1), (ResourceType.Hide, 1) };
        }

        static bool InBody(Arrow a, object body) =>
            a.hare == body || a.rat == body || a.boar == body || a.wolf == body || a.deer == body || a.pup == body
            || body is TreeCritters.Critter c && a.body && a.body.IsChildOf(c.Root);

        void ArrowsBack(int count)
        {
            if (count > 0) camp.Notify("박힌 화살 " + count + "개를 뽑아 챙겼어요");
        }

        void SpearsBack(int count)
        {
            if (count > 0) camp.Notify("박힌 창을 뽑아 챙겼어요");
        }

        // 남는 뼈 무더기 크기(늑대 = 1).
        static CarcassRemains.Kind RemainsKind(object body) => body switch
        {
            FieldDeer _ => CarcassRemains.Kind.Deer,
            FieldWolf _ => CarcassRemains.Kind.Wolf,
            FieldBoar _ => CarcassRemains.Kind.Boar,
            Hare _ => CarcassRemains.Kind.Rabbit,
            _ => CarcassRemains.Kind.Generic,
        };

        static float RemainsSize(object body) =>
            body is Hare ? .5f : body is FieldRat ? .3f : body is FieldBoar ? 1.1f : body is FieldWolf ? 1f : body is FieldDeer ? 1.15f : body is FieldWolfPup ? .45f : .3f;

        // 사체를 박힌 화살과 함께 장면에서 없앤다(손질했거나, 기절해서 허리에 매단 것을 잃었을 때).
        void RemoveCarcass(object body)
        {
            if (body is Hare h) RemoveHare(h);
            else if (body is FieldRat r)
            {
                for (int i = arrows.Count - 1; i >= 0; i--)
                    if (arrows[i].rat == r) arrows.RemoveAt(i);
                rats.Remove(r);
                Forget(r.NetId);
                r.Dispose();
                // Arrows stuck in the ragdoll are children of its bones and go with it.
                Destroy(r.Body.gameObject);
            }
            else if (body is FieldBoar b) RemoveBoar(b);
            else if (body is FieldWolf w) RemoveWolf(w);
            else if (body is FieldDeer d) RemoveDeer(d);
            else if (body is FieldWolfPup pp) RemovePup(pp);
            else if (body is PackCritters.Critter shark) packCritters?.RemoveShark(shark);
            else
            {
                var c = (TreeCritters.Critter)body;
                for (int i = arrows.Count - 1; i >= 0; i--)
                    if (arrows[i].body && arrows[i].body.IsChildOf(c.Root)) arrows.RemoveAt(i);
                critters.Remove(c);
                Forget(c.netId);
            }
        }

        void FixedUpdate()
        {
            belt?.Step(Time.fixedDeltaTime);
            foreach (var rat in rats) rat.Step(Time.fixedDeltaTime);
        }

        void DrawHints()
        {
            float unit = Mathf.Max(1, Screen.height / 720f);
            var middle = new Rect(0, Screen.height * .72f, Screen.width, 32 * unit);
            string line = null, fireLine = null;
            string work = WorkLine(out float workProgress);
            DrawDozeDark();
            DrawSightLimit();
            DrawInjuryOverlay();
            DrawPinOverlay(unit);
            // 기절은 가운데 상자(FaintScreen)가 보여 주므로 아래 안내 줄은 비운다. 상자가 없는 씬에서만 글로 보인다.
            if (Health.Fainted)
                line = FaintScreen.Source != null && FaintScreen.Drawn ? null : FaintLine();
            else if (Resting)
                line = (rest == RestPose.Sit ? "앉아서 쉬는 중   [Z] 일어나기" : (asleep ? "자는 중" : "누워서 쉬는 중") + "   [Z] 일어나기") + "   이동 키: 일어나기";
            else if (!PlayerFocus.CursorWanted && !MovementLocked && !Stunned && swimming)
                line = !Stamina.Usable
                    ? "[WASD] 수영   [Space] 떠오르기   ·   " + (Stamina.Locked ? "다리가 부러져 잠수할 수 없어요" : "지쳐서 잠수할 수 없어요")
                    : "[WASD] 수영   [왼쪽 Ctrl] 잠수   [Space] 떠오르기";
            else if (!PlayerFocus.CursorWanted && !MovementLocked && !Stunned && !Picking && !aiming && !swimming)
            {
                // E 안내는 E 대상으로 골라진 것 하나만 낸다. 아무것도 없으면 왜 못 하는지·모닥불 상태를 알려 준다.
                bool idle = NothingToUse;
                if (nearby != null && (belt.Full ? idle : bodyOffer.Wins)) line = belt.Full ? "허리에 더 매달 수 없어요" : "[E] 토끼 줍기";
                else if (nearbyRat != null && (carriedRats.Count >= RatCapacity ? idle : bodyOffer.Wins))
                    line = carriedRats.Count >= RatCapacity ? "쥐를 더 매달 수 없어요" : "[E] 쥐 줍기";
                else if (nearbyCritter != null && (carriedCritters.Count >= CritterCapacity ? idle : bodyOffer.Wins))
                    line = carriedCritters.Count >= CritterCapacity ? "작은 짐승을 더 매달 수 없어요"
                        : nearbyCritter.chicken ? "[E] 닭 줍기" : nearbyCritter.bird ? "[E] 새 줍기" : "[E] 다람쥐 줍기";
                else if (potOffer.Wins && nearDish != null) line = Camp.MealHint(nearDish.Meal);
                else if (campOffer.Wins && campHere != null) line = fireLine = heldItem == null ? campHere.FireHint() : campHere.FireHint(true, HeldType);
                else if (bushOffer.Wins && bushAim != BushAim.None) line = BushHint(nearBush);
                else if (waterOffer.Wins && waterHere != WaterKind.None) line = WaterHint();
                line = GearHint() ?? line;
                line = BedHint() ?? line;
                line = LadderHint() ?? line;
                line = PackHint() ?? line;
                line = RaftHint() ?? line;
                if (line == null && idle && BeltButcher) line = "[E 길게] 허리의 " + RotName(hungOrder[hungOrder.Count - 1]) + " 손질";
                // 넣거나 꺼낼 것이 없어도 불 앞이면 남은 연료를 보여 준다(그때 E는 모닥불 창이다).
                if (line == null && campHere != null && !campUsable) line = fireLine = campHere.FireHint(true, HeldType);
                if (line == null && idle && bushAim != BushAim.None) line = BushHint(nearBush);
                // 돌칼 손질·사다리 회수·횃불 뽑기는 마우스라 E 안내와 겹치지 않으므로 옆에 덧붙인다.
                if (carcass != null && (!ButcherWithE || bodyOffer.Wins)) line = Beside(line, ButcherHint());
                line = Beside(line, LadderSideHint());
                line = Beside(line, TorchHint());
            }
            // 물에 떨어진 창은 헤엄치면서도 줍는다.
            if (swimming && !PlayerFocus.CursorWanted) line = GearHint() ?? line;
            // 죽은 상어는 헤엄치면서 고기를 얻는다.
            if (swimming && packCatch == PackCritters.Catch.Shark) line = PackHint() ?? line;
            if (line == null && !PlayerFocus.CursorWanted && !MovementLocked && !Stunned && !Picking && !swimming && !archer.Switching)
            {
                if (aimBlocked && HuntInput.AimHeld) line = "막혀서 조준이 풀렸어요. [우클릭] 다시 조준";
                else if (aiming) line = "[좌클릭] 활 쏘기";
                else if (BowHeld || (heldItem == null && archer.Stowed)) line = "[우클릭 길게] 활 조준";
                else if (SpearHeld) line = SpearHint();
            }
            if (line == null && !PlayerFocus.CursorWanted && archer.Switching) line = archer.Stowing ? "활을 등에 메는 중" : "활 꺼내는 중";
            if (RodHeld && !PlayerFocus.CursorWanted && !swimming) line = WithRodHint(line);
            if (!Health.Fainted && !PlayerFocus.CursorWanted) line = RescueHint() ?? line;
            // 다른 안내에 밀려나지 않고 실제로 보이는 것만 막대를 그린다.
            if (work == null && line != null) DrawMeters(middle.center, fireLine != null && line.StartsWith(fireLine, System.StringComparison.Ordinal), nearTorch != null && line.Contains(TorchHint()));
            // 12-21 피드백: E로 하는 일은 글자 대신 그 물체 옆에 동그란 E만 띄운다(물체를 모르면 예전처럼 글자).
            if (work == null && line != null && !PlayerFocus.CursorWanted) line = KeyBesideTarget(line);
            // 진행 중인 일이 있으면 그것만 보인다(알약 + 막대).
            if (work != null) ProjectCE.Shared.UI.GameUi.WorkProgress(middle.center, work, workProgress);
            else if (line != null)
                Hint("hunt", middle, line);
            DrawLadderSpot();
            if (!PlayerFocus.CursorWanted && !swimming && hungOrder.Count > 0 && !ProjectCE.Shared.UI.GameUi.WorkShown)
            {
                string count = carried.Count > 0 ? "토끼 " + carried.Count + "/" + Belt.Capacity : "";
                if (carriedRats.Count > 0) count += (count.Length > 0 ? "   " : "") + "쥐 " + carriedRats.Count + "/" + RatCapacity;
                if (carriedCritters.Count > 0) count += (count.Length > 0 ? "   " : "") + "다람쥐·새·닭 " + carriedCritters.Count + "/" + CritterCapacity;
                // 화면 맨 아래 가운데는 퀵슬롯 자리라 그 위에 쓴다.
                Hint("carry", new Rect(0, Screen.height - 140 * unit, Screen.width, 32 * unit), count + "   [G] 내려놓기 (길게: 전부)");
            }
            camp.Draw(unit);
        }

        // 지금 하는 일(누르고 있는 동안 차오르는 것)과 진행도(0~1). 없으면 null. 퍼센트는 막대 가운데에 나오므로 글자에 넣지 않는다.
        // 0.5초면 끝나는 챙기기(사다리·횃불)는 막대를 띄우지 않고 안내만 그대로 둔다(12-23 사용자: 꼭 필요한 곳에만).
        string WorkLine(out float progress)
        {
            progress = 0;
            if (Health.Fainted) return null;
            if (dozing)
            {
                progress = dozeTime / Vitals.Tuning.DozeSeconds;
                return "너무 지쳐서 잠들었어요";
            }
            if (reviving && !PlayerFocus.CursorWanted)
            {
                progress = reviveTime / Vitals.Tuning.AllyReviveSeconds;
                return RevivingLine;
            }
            if (Resting) return null;
            if (treating)
            {
                progress = treatTime / TreatSeconds;
                return treatSplint ? "다리에 부목을 대는 중" : treatByWash ? "소금물로 상처를 씻는 중" : "붕대로 상처를 감는 중";
            }
            if (Eating)
            {
                progress = upperTime / (SurvivorMotion.UpperSeconds(upperAct) * SwallowShare);
                return EatingLine();
            }
            if (butchering)
            {
                progress = butcherTime / ButcherDuration(carcass);
                return CarcassName(carcass) + " 손질 중";
            }
            return null;
        }

        static string Beside(string line, string more) => line == null ? more : more == null ? line : line + "   " + more;

        // 시안 톤의 안내 알약([E] 같은 키는 키 모양으로). 모양은 Shared GameUi 한 곳에서 그리고, 채집·회수 안내와 겹치면 비켜 그린다.
        void Hint(string owner, Rect rect, string text) => ProjectCE.Shared.UI.GameUi.HintPrompt(owner, rect.center, text);

        // 안내 줄이 "[E] …"나 "[E 길게] …"로 시작하면 대상 물체 옆에 동그란 E와 짧은 설명(첫 동작)을 그리고 줄에서 그 부분을 뺀다(12-21 피드백: E 안내는 전부 동그란 E).
        // 남은 안내(예: "[우클릭 길게] 회수", 횃불)는 그대로 돌려준다. 대상 자리를 그릴 수 없으면(화면 밖) 줄을 그대로 둔다.
        string KeyBesideTarget(string line)
        {
            bool hold = line.StartsWith("[E 길게]");
            if (!hold && !line.StartsWith("[E]")) return line;
            bool drawn = false;
            var target = KeyTarget(out var point, out bool wholeLine);
            // 쓰러진 동료만 E 하나에 동작이 두 가지라 둘 다 적는다.
            string label = wholeLine && hold ? "길게 깨우기 · 짧게 업기" : ProjectCE.Shared.UI.GameUi.KeyLabel(line);
            if (target != null) drawn = ProjectCE.Shared.UI.GameUi.WorldKey(target, "E", hold, label);
            else if (point.HasValue) drawn = ProjectCE.Shared.UI.GameUi.WorldKey(point.Value + Vector3.up * .4f, "E", hold, label);
            // 대상 자리를 모르면 글자로 돌아가지 말고 내 어깨 옆에 띄운다(E 안내는 동그란 E로만).
            if (!drawn && _player != null) drawn = ProjectCE.Shared.UI.GameUi.WorldKey(_player.position + Vector3.up * 1.2f, "E", hold, label);
            if (!drawn) return line;
            // 한 대상에 E가 두 가지인 안내(동료 깨우기·업기, 물 마시기·뜨기)는 줄 전체를 동그란 E 하나로 바꾼다.
            // 마우스로 하는 일의 안내(짐승 손질, 횃불 뽑기)가 덧붙어 있으면 그것은 남긴다.
            if (wholeLine)
            {
                string mouse = null;
                foreach (string part in line.Split(new[] { "   " }, System.StringSplitOptions.RemoveEmptyEntries))
                    if (part.StartsWith("[") && !part.StartsWith("[E")) mouse = Beside(mouse, part);
                return mouse;
            }
            // 첫 안내 한 칸(다음 칸과는 세 칸 띄어 씀)만 뺀다.
            int cut = line.IndexOf("   ", System.StringComparison.Ordinal);
            if (cut < 0) return null;
            string rest = line.Substring(cut).Trim().TrimStart('·').Trim();
            return rest.Length > 0 ? rest : null;
        }

        // 지금 안내 줄의 E 대상(물체가 있으면 Transform, 자리만 있으면 point). 실제로 E를 받는 것(InteractArbiter가 고른 것)과 같아야 한다.
        Transform KeyTarget(out Vector3? point, out bool wholeLine)
        {
            point = null;
            wholeLine = false;
            Vector3 me = _player != null ? _player.position : transform.position;
            if (RescueHint() != null)
            {
                wholeLine = true;
                // 업은 동료는 내 등에 있으니 내 머리 위, 쓰러진 동료는 그 사람 옆.
                if (allyHeld) point = me + Vector3.up * 1.4f;
                else if (nearAlly.HasValue) point = nearAlly.Value.Position + Vector3.up * .5f;
                else if (nearSleeper.HasValue) point = nearSleeper.Value.Position + Vector3.up * .5f;
                return null;
            }
            if (Climbing) return null;
            if (raftOffer.Wins && nearRaft != null) return nearRaft.transform;
            if (packOffer.Wins)
            {
                point = packCritters?.NearestPoint(me);
                return null;
            }
            if (ladderOffer.Wins && nearLadder != null) return nearLadder.transform;
            if (bedOffer.Wins && nearBed != null)
            {
                point = nearBed.transform.position + Vector3.up * .7f;
                return null;
            }
            if (gearOffer.Wins) return nearSpear != null ? nearSpear.body : nearArrow != null ? nearArrow.body : null;
            if (bodyOffer.Wins)
            {
                if (nearby != null) return nearby.body;
                if (nearbyRat != null) point = nearbyRat.Center;
                else if (nearbyCritter != null) return nearbyCritter.root;
                else if (carcass != null) point = CarcassPoint(carcass);
                return null;
            }
            if (potOffer.Wins && nearDish != null)
            {
                point = nearDish.Spot;
                return null;
            }
            if (campOffer.Wins && campHere != null)
            {
                point = campHere.Fire;
                return null;
            }
            if (bushOffer.Wins && nearBush >= 0)
            {
                point = bushes.Center(nearBush);
                return null;
            }
            // 허리에 맨 짐승을 내려서 손질(다른 E 대상이 없을 때만): 내 허리 옆.
            if (NothingToUse && BeltButcher)
            {
                point = me + Vector3.up * .6f;
                return null;
            }
            // 물가: 발 앞 물 쪽.
            if (waterOffer.Wins && waterHere != WaterKind.None)
            {
                wholeLine = true;
                var ahead = _player != null ? _player.forward : Vector3.forward;
                point = me + ahead * 1.1f;
                return null;
            }
            return null;
        }

        // ---- Bow

        // 우클릭을 누르고 있으면 어깨 너머로 조준한다. V로 쿼터뷰와 3인칭을 바꾼다(조작은 FollowCamera 설명 참고).
        void Look()
        {
            bool held = HuntInput.AimHeld && !ladderGrip && ridingRaft == null;
            if (!held) aimBlocked = false;
            // 퀵슬롯이 없는 테스트 씬에서는 우클릭으로 활을 먼저 꺼냅니다.
            bool free = Application.isFocused && !Picking && !butchering && !treating && !MovementLocked && !Stunned && !Climbing && oneShot != SurvivorMotion.Activity.GetUp && ridingRaft == null;
            if (heldItem == null)
            {
                if (free && !aiming && archer.Stowed && HuntInput.AimPressed && !ladderGrip) archer.Toggle();
            }
            else
            {
                // 퀵슬롯에서 활을 들면 꺼내고, 다른 것을 들거나 맨손이면 등에 멘다. 활이 없으면 등에도 보이지 않는다.
                if (free && !aiming && !archer.Switching && archer.Stowed == BowHeld) archer.Toggle();
                archer.Visible = BowVisible && !(pack != null && pack.Hidden && archer.Stowed);
            }
            bool thirdPerson = cam != null && cam.ThirdPerson;
            // 쿼터뷰에서 Alt로 카메라를 돌리는 동안은 조준하지 않는다(기획서 7-2). 3인칭의 Alt는 둘러보기라 조준과 상관없다.
            // 가방 창·건설 모드처럼 커서를 쓰는 UI가 떠 있으면 커서를 풀고 시점 회전·조준을 멈춘다(Alt 없이 바로 클릭).
            bool windowOpen = PlayerFocus.CursorWanted;
            // 누워서는 쏘지 않는다. 앉아서는 앉은 방향 ± SeatAimArc 안에서만 겨눈다(12-17 플레이테스트: 뒤로 겨누면 앉은 몸과 허리·팔이 꼬여 동작이 뭉개짐).
            bool aim = !swimming && free && held && !aimBlocked && archer.Armed && !windowOpen && (heldItem == null || BowHeld) && (thirdPerson || !HuntInput.RotateHeld)
                && rest != RestPose.Lie;
            cam?.LimitAim(rest == RestPose.Sit, seatYaw, SeatAimArc);
            if (aim != aiming) SetAiming(aim);
            // 3인칭, 조준, Alt 회전처럼 마우스 움직임을 쓰는 동안은 커서를 잠근다(화면 끝에서 멈추지 않게).
            // 쿼터뷰 평소에는 커서가 보이고, 몸이 커서 쪽을 보며 건축 배치도 커서 위치를 겨눈다(3인칭은 화면 가운데).
            // 3인칭 건설 모드(B): 커서를 잠그고 평소처럼 마우스로 시점을 돌리며, 화면 가운데 조준점으로 자리를 고른다
            // (부품은 숫자키). Alt를 누르는 동안은 거꾸로 커서를 풀어 아래 칸·탭을 클릭할 수 있다.
            bool buildLook = thirdPerson && PlayerFocus.BuildMenuOpen && !PlayerFocus.CursorNeeded && !PlayerFocus.Placing && !HuntInput.RotateHeld;
            // 그 밖에 커서를 쓰는 UI(가방 창 등)가 열려 있으면 Alt를 누르는 동안만 커서를 잠그고 시점을 돌린다.
            bool altTurn = windowOpen && !buildLook && HuntInput.RotateHeld && !(thirdPerson && PlayerFocus.BuildMenuOpen);
            LockCursor(Application.isFocused && (buildLook || altTurn || !windowOpen && (thirdPerson || aiming || SpearAimView || HuntInput.RotateHeld)));
            if (Application.isFocused) cam?.Turn(aiming || SpearAimView, Time.deltaTime, !windowOpen || buildLook || altTurn);
        }

        bool BowHeld => heldItem != null && heldItem.TryGetHeld(out var type) && type == ResourceType.Bow;
        bool SpearHeld => heldItem != null && heldItem.TryGetHeld(out var type) && type == ResourceType.Spear;

        // 활은 손에 있거나 넣고 꺼내는 중이거나, 배낭 뒷면에 걸 차례일 때만 보인다. 곡괭이가 걸려 있으면 배낭 안에 든 것으로 본다(12-23).
        bool BowVisible => BowOwned && (!archer.Stowed || archer.Switching || BowHeld || hungTools == null || hungTools.Hangs(ResourceType.Bow));

        /// <summary>손에 보이는 것. 배낭의 도구를 넣고 꺼내는 동안은 손이 등에 닿을 때 바뀐다.</summary>
        public ResourceType? ShownTool => HoldingStew ? stewVessel : toolSwap.Shown;

        // 팔을 다른 일에 쓰면 넣고 꺼내는 동작을 건너뛴다.
        bool CanSwapTools => !aiming && archer.Aim <= 0 && spearRaise <= 0 && spearThrow < 0 && SwingPhase < 0 && !swimming && !Climbing
            && !Health.Fainted && !Pinned && !Picking && motionActivity == SurvivorMotion.Activity.None && upperAct == SurvivorMotion.Activity.None;

        bool KeepsTool(ResourceType type) => hungTools == null || hungTools.InQuickbar(type);

        // ---- 근접 전투 (12-10: 도끼·곡괭이 추가)
        // 돌 창: 좌클릭 = 앞으로 찌르기(우클릭으로 겨누는 중에는 던지기, UpdateSpearThrow).
        // 돌도끼 = 옆으로 크게, 돌곡괭이 = 위에서 내려찍기, 삽 = 양손으로 휘두르기(동작·시간·맞는 순간은 SurvivorMotion.Attack). 조준점이 벨 나무·캘 바위·팔 땅을 가리키면
        // 짧게 = 공격, 길게 = 작업(12-11, PlayerFocus.ChopTargeted·DigTargeted·ToolTapRequested).
        // 무기는 짐승에게 주는 힘의 크기로 구분된다: 방장 판정(HostAuthority HuntRule)이 이 크기로 무기를 알아보고 가방에 그 무기가 있는지 본다.
        // 찌르기 15m/s 이하 안에서 창 6.3, 도끼 9, 곡괭이 11, 삽 13. 받은 쪽(ApplyHitLocal)도 이 크기로 데미지를 정한다(MeleeDamage).
        enum MeleeWeapon { None, Spear, Axe, Pickaxe, Shovel, Knife }

        sealed class MeleeStats
        {
            // 무기가 지나간 선에서 이만큼(m) 떨어진 몸까지 맞은 것으로 본다. 닿는 거리는 무기 모델 길이와 동작이 정한다(IslandField.Melee).
            public float width;
            // 데미지(체력: 사슴 40 · 늑대 60 · 멧돼지 90)는 시트 Weapon 표의 이 줄(x100)에서 읽는다. 줄이 없으면 15.
            public int row;
            public float damage => WeaponDamage(row, 15);
            // 짐승에게 주는 힘: 앞으로(m/s), 위로(m/s).
            public float push, lift;
            // 맞힌 순간 동작이 멈칫하는 시간(초)과 화면이 흔들리는 각도(도), 효과 크기(1이 보통).
            public float stop, shake, burst;
        }

        // 창은 좁게 찌르므로 조금 더 너그럽게 본다. 곡괭이는 느리지만 세게 찍는다(모두 임시값).
        // 12-18 기획 수치(100 단위): 돌칼 10 · 도끼·곡괭이·삽 15 · 창 찌르기 20. 화살 20 · 던진 창 25(MeleeDamage), 머리는 짐승 쪽에서 두 배.
        // (동물 체력도 같은 날 100 단위로: 사슴 40 · 늑대 60 · 멧돼지 90)
        static readonly MeleeStats KnifeMelee = new MeleeStats { width = .15f, row = 9209, push = 4, lift = 1, stop = .04f, shake = .25f, burst = .75f };
        static readonly MeleeStats SpearMelee = new MeleeStats { width = .2f, row = 9202, push = 6, lift = 2, stop = .06f, shake = .4f, burst = .9f };
        static readonly MeleeStats AxeMelee = new MeleeStats { width = .15f, row = 9206, push = 8.5f, lift = 3, stop = .07f, shake = .5f, burst = 1.1f };
        static readonly MeleeStats PickaxeMelee = new MeleeStats { width = .15f, row = 9207, push = 10.4f, lift = 3.6f, stop = .08f, shake = .6f, burst = 1.2f };
        // 삽(12-11): 힘의 크기(약 13m/s)로 방장이 삽으로 알아본다.
        static readonly MeleeStats ShovelMelee = new MeleeStats { width = .15f, row = 9210, push = 12.4f, lift = 4, stop = .07f, shake = .5f, burst = 1.1f };
        // 힘의 크기 → 무기 경계(m/s). HuntRule과 같은 값.
        const float KnifeBlowTop = 5f, SpearBlowTop = 7.5f, AxeBlowTop = 10f, PickaxeBlowTop = 12f, MeleeBlowTop = 15f;
        // 던진 창은 근접보다 세고 화살(가장 약한 것 33m/s)보다 약하다.
        const float ThrownSpearBlowTop = 32f;
        // 화살·던진 창 데미지(12-18).
        static float ArrowDamage => WeaponDamage(9204, 20);
        static float ThrownSpearDamage => WeaponDamage(9203, 25);

        // 시트 Weapon 표의 데미지(x100). 표에 줄이 없으면 fallback.
        static float WeaponDamage(int id, float fallback) => Tables.Weapon.TryGet(id, out var row) ? row.DamageValue : fallback;

        MeleeWeapon HeldMelee
        {
            get
            {
                if (heldItem == null || !heldItem.TryGetHeld(out var type)) return MeleeWeapon.None;
                return ResourceTypeNames.IsKnife(type) ? MeleeWeapon.Knife : type == ResourceType.Spear ? MeleeWeapon.Spear : ResourceTypeNames.IsAxe(type) ? MeleeWeapon.Axe
                    : type == ResourceType.StonePickaxe ? MeleeWeapon.Pickaxe : type == ResourceType.Shovel ? MeleeWeapon.Shovel : MeleeWeapon.None;
            }
        }

        static MeleeStats StatsOf(MeleeWeapon weapon) => weapon == MeleeWeapon.Axe ? AxeMelee : weapon == MeleeWeapon.Pickaxe ? PickaxeMelee
            : weapon == MeleeWeapon.Shovel ? ShovelMelee : weapon == MeleeWeapon.Knife ? KnifeMelee : SpearMelee;

        /// <summary>맞힌 힘의 크기로 정하는 데미지. 근접 무기는 무기마다, 던진 창 25·화살 20(머리면 짐승 쪽에서 두 배).</summary>
        static float MeleeDamage(Vector3 blow)
        {
            float speed = blow.magnitude;
            if (speed > MeleeBlowTop) return speed <= ThrownSpearBlowTop ? ThrownSpearDamage : ArrowDamage;
            return speed <= KnifeBlowTop ? KnifeMelee.damage : speed <= SpearBlowTop ? SpearMelee.damage : speed <= AxeBlowTop ? AxeMelee.damage
                : speed <= PickaxeBlowTop ? PickaxeMelee.damage : ShovelMelee.damage;
        }

        // 지금 휘두르는 무기(휘두르기 시작할 때 정함).
        MeleeWeapon swingWeapon;
        MeleeStats swingStats = SpearMelee;

        SurvivorMotion.AttackMove swingMove;
        // 맞힌 순간 멈칫하는 남은 시간.
        float hitStop;
        // 휘두르는 끝 무렵(이 진행도부터) 누른 클릭은 기억했다가 끝나자마자 다음 공격으로 잇는다.
        const float QueueFrom = .3f;
        bool swingQueued;
        // 휘두르기 시작할 때부터 좌클릭을 계속 누르고 있다. 그동안은 이어서 공격한다.
        bool swingHeld;
        // 돌칼: 지난 베기가 끝나고 이 시간(초) 안에 이으면 두 번째 베기, 늦으면 첫 번째부터.
        const float ComboSeconds = .35f;
        float swingEndedAt = -10;
        HitBurst hitBurst;

        float SwingPhase => swingTime >= 0 ? swingTime / SurvivorMotion.AttackSeconds(swingMove) : -1;

        // 도구(돌칼 포함, 창 말고)를 휘두르는 중. 손에 든 도구 모델(HeldItemView)이 손을 그대로 따라간다.
        internal bool SwingingTool => playerMotion != null && playerMotion.SwingingTool;
        internal float ToolSlide => playerMotion != null ? playerMotion.ToolSlide : 0;

        bool knifePending, knifeButcherStarted, butcherWithKnife;
        float knifeHeldSeconds;

        // 시체 앞에서는 손질과 짧은 공격을 뗄 때까지 구분한다.
        bool UpdateKnifeInput(float dt, bool canStart)
        {
            knifeButcherStarted = false;
            if (!canStart)
            {
                knifePending = false;
                return false;
            }
            if (HuntInput.FirePressed)
            {
                knifePending = !aiming && NearestCarcass() != null;
                knifeHeldSeconds = 0;
                if (!knifePending) return true;
            }
            if (!knifePending) return false;
            if (HuntInput.FireReleased)
            {
                knifePending = false;
                return knifeHeldSeconds < HuntInput.HoldSeconds;
            }
            if (!HuntInput.FireHeld)
            {
                knifePending = false;
                return false;
            }
            knifeHeldSeconds += dt;
            if (knifeHeldSeconds >= HuntInput.HoldSeconds)
            {
                knifePending = false;
                knifeButcherStarted = !aiming && NearestCarcass() != null;
            }
            return false;
        }

        void StopSwing()
        {
            swingTime = -1;
            hitStop = 0;
            swingQueued = swingHeld = false;
        }

        void UpdateMelee(float dt)
        {
            var weapon = HeldMelee;
            bool free = Application.isFocused && !Picking && !butchering && !treating && !MovementLocked && !Stunned && !Climbing;
            bool windowOpen = PlayerFocus.CursorWanted;
            // 돌칼도 바닥의 코코넛 앞에서는 도끼처럼 짧게 = 공격, 길게 = 깨기로 가른다(12-21).
            bool knifeWork = weapon == MeleeWeapon.Knife && (PlayerFocus.ChopTargeted || PlayerFocus.ToolTapRequested);
            bool knifeAttack = UpdateKnifeInput(dt, weapon == MeleeWeapon.Knife && !knifeWork && !swimming && !Health.Fainted
                && free && !windowOpen && !PlayerFocus.LeftClickTaken && !PlayerFocus.HandsFull && !ActionBusy && swingTime < 0);
            // 휘두르다 나무 베기 같은 작업을 시작하면(MovementLocked) 공격은 그만둔다.
            if (swimming || weapon == MeleeWeapon.None || swingTime >= 0 && (weapon != swingWeapon || MovementLocked) || Health.Fainted
                || weapon == MeleeWeapon.Spear && (SpearAimView || SpearFlying))
            {
                StopSwing();
                return;
            }
            // 도구(도끼·곡괭이·삽)로 작업할 대상 앞에서는 누른 순간 휘두르지 않는다: 길게 누르면 작업, 짧게 떼면
            // 채집·삽 쪽이 알려 준다(PlayerFocus.ToolTapRequested, 12-11 마인크래프트처럼).
            bool blade = weapon == MeleeWeapon.Knife && !knifeWork;
            bool tool = weapon != MeleeWeapon.Spear && !blade;
            bool tap = tool && PlayerFocus.ToolTapRequested;
            bool work = tool && (PlayerFocus.ChopTargeted || PlayerFocus.DigTargeted);
            bool blocked = !free || windowOpen || PlayerFocus.LeftClickTaken || tool && ActionBusy || blade && (ActionBusy || PlayerFocus.HandsFull);
            // 휘두르는 중의 돌칼 클릭은 시체 앞이면 손질일 수 있으므로 공격으로 기억하지 않는다.
            bool press = blade ? knifeAttack || swingTime >= 0 && HuntInput.FirePressed && NearestCarcass() == null
                : tap || HuntInput.FirePressed && !work;
            if (!HuntInput.FireHeld || blocked) swingHeld = false;
            if (swingTime >= 0)
            {
                if (hitStop > 0) hitStop -= dt;
                else swingTime += dt;
                if (tap) PlayerFocus.ConsumeToolTap();
                if (press && !blocked && SwingPhase >= QueueFrom) swingQueued = true;
                AimSwing();
                SweepWeapon();
                if (SwingPhase < 1) return;
                swingTime = -1;
                swingEndedAt = Time.time;
                press = false;
            }
            bool again = swingQueued;
            swingQueued = false;
            if (blocked) return;
            // 누르고 있으면 이어서 공격한다. 작업 대상·시체 앞에서는 길게 누르기가 작업·손질이므로 멈춘다.
            if (!press && !again && !(swingHeld && !work && !(blade && NearestCarcass() != null))) return;
            if (tap) PlayerFocus.ConsumeToolTap();
            if (!Stamina.Usable)
            {
                swingHeld = false;
                camp.Notify(Stamina.Locked ? "다리가 부러져 휘두를 수 없어요" : "지쳐서 휘두를 수 없어요");
                return;
            }
            swingWeapon = weapon;
            swingStats = StatsOf(weapon);
            // 12-21: 근접 공격은 무기와 상관없이 한 번에 MeleeStamina(3).
            Stamina.Spend(Vitals.Tuning.MeleeStamina);
            swingTime = 0;
            BeginSweep();
            AimSwing();
            swingHeld = HuntInput.FireHeld;
            // 돌칼은 짝수가 첫 번째 베기다. 이어서 휘두르지 않았으면 다음 짝수로 맞춘다(다른 사람 화면도 이 수로 같은 동작을 고름).
            swings += Time.time - swingEndedAt > ComboSeconds && (swings & 1) == 0 ? 2 : 1;
            heldItem.TryGetHeld(out var held);
            swingMove = SurvivorMotion.MoveFor(held, swings);
        }

        // ---- 창 던지기 (12-10, 물가에서만 찌르던 창 낚시를 대신함)
        // 돌 창을 들고 우클릭을 누르고 있으면 활처럼 어깨 너머로 조준하고(십자선), 창을 오른 어깨 위로 젖혀 든다(Archer.Javelin).
        // 좌클릭으로 내던지면 창이 손을 떠나 날아가 짐승·나무·땅에 박힌다. 물에 들어가면 그 둘레 물고기를 잡는다. 어디서든 던질 수 있다.
        // 던진 창은 박히는 순간 가방에서 빠지고(날아가는 동안은 다시 들 수 없음), 박힌 곳 가까이 가서 E로 회수한다(가방에 다시 들어감).
        // 물고기를 꿴 창은 회수할 때 물고기도 가방에 들어간다(12-11, 맞히기만 해서는 들어오지 않음).
        // 짐승을 맞힌 창은 화살처럼 몸에 꽂혀 따라간다(12-11). 쓰러진 짐승에 꽂힌 창은 E로 뽑고, 줍거나 손질하면 같이 돌려받는다.
        // 짐승이 멀어져 치워지는 등 창과 함께 사라지면 가방에 돌려준다(창을 잃지 않게).

        // 창이 나가는 빠르기(m/s), 젖혀 드는 시간, 던지는 동작 시간(초), 한 번 던지는 데 드는 기력(모두 임시값).
        // 젖혀 드는 시간과 던지는 동작 시간은 다른 사람 아바타(SurvivorGear)도 같은 값으로 보인다.
        const float SpearSpeed = 24, SpearThrowStamina = 10;
        internal const float SpearRaiseSeconds = .3f, SpearThrowSeconds = .55f;
        // 십자선이 이보다 먼 곳(또는 하늘)을 가리키면 이 거리의 십자선 위 점에 영점을 맞춰 던진다(그 너머는 떨어짐).
        const float SpearZero = 12;
        // 던진 창이 날아가는 가장 먼 수평 거리(m, GDD 6-4). 끝 SpearFade m에서 앞으로 가는 힘이 빠져 아래로 떨어진다.
        const float SpearRange = 20, SpearFade = 2;
        // 짐승에게 주는 힘(m/s). 방장 판정(HostAuthority HuntRule.ThrownBlow)이 이 힘(찌르기 15 초과, 화살 33 미만)으로 던진 창을 알아본다.
        const float SpearBlow = 20;
        // 물에 들어가면 이만큼으로 느려진다. 물에 들어간 자리 둘레 이 안의 물고기를 잡고, 빗나가면 이 둘레가 놀란다.
        const float SpearWaterSlow = .3f, SpearFishRadius = .6f, SpearScareRadius = 2.5f;
        // 땅·나무에 박히는 깊이, 짐승에게 맞고 떨어진 창이 땅 위에 뜨는 높이(m).
        const float SpearDepth = .22f, SpearLieHeight = .04f;
        // 이 높이 아래로 떨어지면(섬 밖 깊은 바다) 잃어버린 것으로 본다.
        const float SpearLostHeight = -40;
        // 박힌 창·화살을 E로 회수할 수 있는 거리(수평, 높이 차, m).
        const float GearReach = 1.6f, GearHeight = 1.5f;
        static readonly ResourceCost[] SpearCost = { new ResourceCost(ResourceType.Spear, 1) };

        sealed class ThrownSpear
        {
            public Transform body;
            public Vector3 tip, velocity;
            // 손을 떠난 자리. 여기서 SpearRange 넘게 날아가지 않는다.
            public Vector3 start;
            public bool stuck, wet;
            // 박힌 짐승(12-11: 맞힌 짐승 몸에 꽂힌 채 따라간다). 화살처럼 Hare·FieldRat·FieldBoar·FieldWolf·FieldDeer·Critter 중 하나.
            // lastAt: 짐승과 함께 사라졌을 때(멀어져 치워짐 등) 창을 돌려주거나 내려놓을 자리.
            public object host;
            public Vector3 lastAt;
            // 가방에서 창을 뺐는지. 날아가는 동안은 아직 가방에 있다(방장이 물고기·짐승 맞히기를 "가방에 창이 있는지"로 판정하므로).
            public bool paid;
            // 내 창 번호(다른 사람에게 박힌 자리·회수를 알릴 때). 다른 사람 창(ghost)은 보이기만 하고 key로 찾는다.
            public int id;
            public bool ghost;
            public long key;
            // 물에 들어가며 물고기를 잡아 창끝에 꽂혀 있다. 물고기는 창을 회수할 때 가방에 들어간다(12-11).
            public bool fish;
            public ResourceType fishType;
            // fishOk: 회수하면 가방에 넣을 물고기(혼자·방장은 바로, 참가자는 방장이 허락한 뒤). fishPending: 참가자가 방장 답을 기다리는 중.
            public bool fishOk, fishPending;
            // 던진 창의 남은 내구도(0: 닳지 않음). 회수하면 이 값 그대로 가방에 돌아온다.
            // broken: 박히면서 다 닳았다. 꿴 물고기를 잃지 않게 박힌 채로 두고, 회수할 때 부서진다.
            public int durability;
            public bool broken;
            // 나무·바위·땅에 박힌 자리(IslandField.StuckGear). 짐승에 꽂혔거나 다른 사람 창이면 null.
            public Perch perch;
        }
        readonly List<ThrownSpear> spears = new List<ThrownSpear>();
        // 방금 몸에서 뽑다가 부서진 창 수(PullSpears). 손질 안내에 같이 쓴다.
        int spearsBroken;

        // 아직 박히지 않고 날아가는 창이 있다. 그동안은 가방에 창이 남아 있어도 다시 들거나 던지지 않는다.
        bool SpearFlying
        {
            get
            {
                foreach (var s in spears)
                    if (!s.paid) return true;
                return false;
            }
        }

        // 날아간 창이 멈췄다(박힘·떨어짐·잃어버림): 이제 가방에서 뺀다. 그사이 창을 버리거나 넘겨 가방에 없으면 false.
        bool PaySpear(ThrownSpear s)
        {
            if (s.paid) return true;
            s.paid = true;
            if (supplies == null) return true;
            if (heldWear == null) return supplies.TrySpend(SpearCost, null);
            // 날아가는 사이 칸을 옮기거나 다른 것을 들었어도 던진 그 창이 빠지게 내구도로 찾는다.
            if (!heldWear.TryTake(ResourceType.Spear, s.durability, out int left)) return false;
            s.durability = left;
            return true;
        }

        // 던진 창을 가방에 돌려준다. 다 닳은 창은 여기서 부서진다(broken). 가방이 가득 차 못 넣었으면 false.
        bool GiveBackSpear(ThrownSpear s) =>
            s.broken || supplies == null || supplies.Add(ResourceType.Spear, 1, s.durability) > 0;

        // 박힌 창을 가방에서 뺀다. 가방에 창이 없으면(날아가는 사이 버림) 박힌 창도 없앤다(창이 둘이 되지 않게).
        void Settle(ThrownSpear s)
        {
            s.stuck = true;
            if (s.ghost) return;
            if (!PaySpear(s))
            {
                // 짐승에 꽂힌 창이어도 돌려주지 않는다(가방에 창이 없었음).
                s.host = null;
                if (s.body) Destroy(s.body.gameObject);
                NotifySpearGone(s);
                return;
            }
            if (s.durability > 0)
            {
                s.durability -= Mathf.RoundToInt(ItemDurability.WeaponHit);
                s.broken = s.durability <= 0;
            }
            NotifySpearSettled(s);
        }

        bool spearAiming;
        // 창을 젖혀 든 정도(0~1), 던지는 중이면 지난 시간(초, 아니면 음수), 창이 손을 떠났는지.
        float spearRaise, spearThrow = -1;
        bool spearReleased;
        // 조준점. 다른 사람 화면에서 창 끝이 이쪽을 향한다(SurvivorGear).
        Vector3 spearTarget;
        // E로 회수할 수 있는 가장 가까운 창, 화살.
        ThrownSpear nearSpear;
        Arrow nearArrow;

        // 창을 겨누거나 던지는 중: 어깨 너머 조준 시점을 쓴다.
        bool SpearAimView => spearAiming || spearThrow >= 0;

        // Look보다 먼저 부른다(조준을 시작하는 프레임에 카메라 조준 방향을 먼저 맞춰야 시점이 튀지 않음).
        void UpdateSpearThrow(float dt)
        {
            bool free = Application.isFocused && !Picking && !butchering && !treating && !MovementLocked && !Stunned && !Resting && !spotActive && !Climbing;
            if (spearThrow >= 0)
            {
                spearThrow += dt;
                if (spearThrow >= SpearThrowSeconds || swimming || Health.Fainted)
                {
                    spearThrow = -1;
                    spearReleased = false;
                }
            }
            bool canAim = SpearHeld && !swimming && !Health.Fainted && free && !PlayerFocus.CursorWanted && !ActionBusy && !SpearFlying;
            bool wasAiming = spearAiming;
            spearAiming = spearThrow < 0 && canAim && HuntInput.AimHeld && !ladderGrip;
            if (spearAiming && !wasAiming) cam?.StartAim(_player.eulerAngles.y);
            spearRaise = Mathf.MoveTowards(spearRaise, SpearAimView ? 1 : 0, dt / SpearRaiseSeconds);
            // 다 젖혀 든 뒤에만 던진다(누르자마자 던지면 팔이 젖혀지지 않은 채 나간다).
            if (!spearAiming || spearRaise < 1 || !HuntInput.FirePressed || PlayerFocus.LeftClickTaken) return;
            if (!Stamina.Usable)
            {
                camp.Notify(Stamina.Locked ? "다리가 부러져 던질 수 없어요" : "지쳐서 던질 수 없어요");
                return;
            }
            Stamina.Spend(SpearThrowStamina);
            spearThrow = 0;
            spearReleased = false;
            spearAiming = false;
        }

        // 창 모양을 지금 동작에 맞춰 놓고, 던지는 동작이 놓는 순간에 오면 창을 날린다. archer.Pose 뒤에 부른다.
        void TickSpear(bool armed, Vector3 target, bool solid)
        {
            if (blade == null) return;
            spearTarget = target;
            if (spearThrow >= 0 && !spearReleased && spearThrow / SpearThrowSeconds >= Archer.JavelinReleaseAt)
            {
                spearReleased = true;
                if (armed) ReleaseSpear(target, solid);
            }
            if (!armed || spearReleased || SpearFlying)
            {
                blade.Hide();
                return;
            }
            if (spearRaise > 0)
            {
                // 평소 들기(촉을 위로 세움)에서 겨누는 쪽으로 돌린다.
                var flat = Flat(_player.forward);
                var carry = Quaternion.AngleAxis(-60, Vector3.Cross(Vector3.up, flat)) * flat;
                float raise = Mathf.SmoothStep(0, 1, spearRaise);
                var grip = Vector3.Lerp(archer.RightFist, archer.RightGrip, raise);
                var toward = Ahead(target) - grip;
                blade.Aim(grip, Vector3.Slerp(carry, toward.normalized, raise));
                return;
            }
            blade.Tick(true, archer.SpearGrip, _player.forward, playerMotion.AttackShown == SurvivorMotion.AttackMove.Stab ? playerMotion.AttackWeight : 0, archer.LeanTurn);
            SetWeaponLine(archer.SpearGrip, blade.Tip);
        }

        // 창이 손을 떠나 십자선 쪽으로 날아간다(활처럼 SpearZero m에 영점). 가방에서는 멈출 때 뺀다(Settle).
        void ReleaseSpear(Vector3 target, bool solid)
        {
            if (supplies != null && supplies.Get(ResourceType.Spear) <= 0) return;
            var tip = blade.Tip;
            var eye = cam.AimRay;
            if (!solid || Vector3.Dot(target - eye.origin, eye.direction) > SpearZero) target = eye.GetPoint(SpearZero);
            var delta = target - tip;
            Vector3 velocity;
            if (Vector3.Dot(delta, eye.direction) < ShotNear) velocity = eye.direction * SpearSpeed;
            else
            {
                float time = delta.magnitude / SpearSpeed;
                velocity = delta / time - Physics.gravity * (time * .5f);
            }
            var spear = new ThrownSpear
            {
                body = blade.CreateThrown(), tip = tip, start = tip, velocity = velocity, id = ++nextSpearId,
                durability = heldWear != null ? heldWear.HeldDurability(ResourceType.Spear) : 0,
            };
            spears.Add(spear);
            blade.Hide();
            NotifySpearThrown(spear);
            // 어깨에서 창끝 사이에 있는 것은 바로 맞힌다.
            if (!StrikeSpear(spear, archer.Shoulders, tip)) PlaceSpear(spear);
            TrailSpear(spear);
        }

        void FlySpears(float dt)
        {
            for (int i = spears.Count - 1; i >= 0; i--)
            {
                var s = spears[i];
                if (!s.body)
                {
                    spears.RemoveAt(i);
                    // 짐승 몸과 함께 사라진 내 창은 돌려받는다.
                    if (s.host != null && !s.ghost) SpearLostWithHost(s);
                    continue;
                }
                if (s.host != null) s.lastAt = s.body.position;
                if (s.stuck) continue;
                var next = s.tip;
                FadeSpear(s, dt);
                StepArrow(ref next, ref s.velocity, dt);
                SpearInWater(s, s.tip, next);
                if (StrikeSpear(s, s.tip, next)) continue;
                s.tip = next;
                PlaceSpear(s);
                if (next.y > SpearLostHeight) continue;
                Destroy(s.body.gameObject);
                spears.RemoveAt(i);
                if (s.ghost) continue;
                PaySpear(s);
                NotifySpearGone(s);
                camp.Notify("창이 깊은 물속으로 사라졌어요");
            }
        }

        // SpearRange에 가까워지면 수평 속도를 줄인다. 남은 거리에 맞춰 줄이므로 던진 힘과 상관없이 SpearRange를 넘지 않는다.
        static void FadeSpear(ThrownSpear s, float dt)
        {
            var gone = new Vector3(s.tip.x - s.start.x, 0, s.tip.z - s.start.z);
            float left = SpearRange - gone.magnitude;
            if (left >= SpearFade) return;
            var flat = new Vector3(s.velocity.x, 0, s.velocity.z);
            float most = SpearSpeed * Mathf.Max(0, left) / SpearFade;
            if (dt > 0) most = Mathf.Min(most, Mathf.Max(0, left) / dt);
            flat = Vector3.ClampMagnitude(flat, most);
            s.velocity = new Vector3(flat.x, s.velocity.y, flat.z);
        }

        static void TrailSpear(ThrownSpear s) => ShotTrail.Follow(s.body, () => !s.stuck, .5f, .09f);

        static void TrailArrow(Arrow a) => ShotTrail.Follow(a.body, () => !a.stuck, .35f, .06f);

        static void PlaceSpear(ThrownSpear s)
        {
            if (s.velocity.sqrMagnitude < 1e-6f) return;
            var way = s.velocity.normalized;
            s.body.SetPositionAndRotation(s.tip - way * SurvivorBlade.Length, Quaternion.LookRotation(way));
        }

        // 창끝이 물에 들어가는 순간: 느려지고, 둘레 물고기를 잡거나 놀라게 한다. 잡은 물고기는 바로 가방에 넣고 창끝에 보인다.
        void SpearInWater(ThrownSpear s, Vector3 from, Vector3 to)
        {
            if (s.wet || waterMap == null || !waterMap.TryGetWaterColumn(to, out float surface, out _) || to.y > surface) return;
            s.wet = true;
            float t = from.y - to.y > 1e-4f ? Mathf.Clamp01((from.y - surface) / (from.y - to.y)) : 1;
            var at = Vector3.Lerp(from, to, t);
            s.velocity *= SpearWaterSlow;
            // 다른 사람 창은 보이기만 한다(물고기는 던진 사람 PC가 잡고, 박힌 자리 소식에 물고기가 같이 온다).
            if (s.ghost || fishSchool == null) return;
            caughtFishId = 0;
            if (fishSchool.TryCatch(at, SpearFishRadius, out s.fishType))
            {
                // 물고기는 창끝에 꿰여 보이기만 하고, 창을 회수할 때 가방에 넣는다.
                s.fish = true;
                SurvivorBlade.ShowFish(s.body, true, s.fishType);
                if (RemoteWildlife)
                {
                    // 참가자: 방장 물속의 그 물고기를 지금 없애고 판정받아야 하므로 바로 묻는다. 허락이 오면 회수할 때 넣는다(ApplyFishLanded).
                    s.fishPending = true;
                    LandFish(at, false, s.fishType);
                }
                else s.fishOk = true;
            }
            else fishSchool.Scare(at, SpearScareRadius);
        }

        /// <summary>참가자: 창으로 잡은 물고기에 방장이 답했다. 기다리는 창이 있으면 회수할 때 넣고, 이미 회수했으면 지금 넣는다. 그 창이면 true.</summary>
        bool SpearFishAnswered(bool ok, ResourceType type)
        {
            foreach (var s in spears)
            {
                if (s.ghost || !s.fishPending) continue;
                s.fishPending = false;
                s.fishOk = ok;
                if (ok) s.fishType = type;
                if (!ok)
                {
                    s.fish = false;
                    if (s.body) SurvivorBlade.ShowFish(s.body, false);
                    camp.Notify("물고기를 놓쳤어요");
                    if (s.stuck) NotifySpearSettled(s);
                }
                return true;
            }
            return false;
        }

        // 짐승에 박힌 창이 짐승과 함께 없어졌다(치워짐): 가방에 돌려주고, 가방이 가득이면 그 자리 땅에 내려놓는다.
        void SpearLostWithHost(ThrownSpear s)
        {
            s.host = null;
            if (GiveBackSpear(s))
            {
                NotifySpearGone(s);
                camp.Notify(s.broken ? "짐승에 박혀 있던 창이 부서졌어요" : "짐승에 박혀 있던 창을 챙겼어요");
                return;
            }
            if (blade == null)
            {
                NotifySpearGone(s);
                return;
            }
            s.body = blade.CreateThrown();
            LaySpear(s, s.lastAt);
            spears.Add(s);
            NotifySpearSettled(s);
        }

        // 창을 point 땅 위에 눕힌다(짐승에서 빠진 창).
        void LaySpear(ThrownSpear s, Vector3 point)
        {
            var down = new Ray(point + Vector3.up, Vector3.down);
            if (world.Ground(down, out var hit, 4)) point = hit.point;
            var flat = Flat(s.body.forward);
            if (flat.sqrMagnitude < .5f) flat = Flat(_player.forward);
            flat.Normalize();
            s.body.SetParent(null, true);
            s.body.SetPositionAndRotation(point + Vector3.up * SpearLieHeight - flat * (SurvivorBlade.Length * .5f), Quaternion.LookRotation(flat));
            s.tip = s.body.position + flat * SurvivorBlade.Length;
            s.velocity = Vector3.zero;
            s.stuck = true;
            s.perch = new Perch { at = point };
        }

        // 쓰러진 짐승에서만 창을 뽑을 수 있다(살아 있는 짐승에 박힌 창은 따라다닌다).
        static bool HostDown(object host) =>
            host is Hare h ? h.state == HareState.Dead
            : host is FieldRat r ? r.Dead
            : host is FieldBoar b ? b.Dead
            : host is FieldWolf w ? w.Dead
            : host is FieldDeer d ? d.Dead
            : host is FieldWolfPup pp ? pp.Dead
            : host is TreeCritters.Critter c ? c.Dead
            : true;

        static bool SpearInBody(ThrownSpear s, object body) =>
            s.host != null && (s.host == body || body is TreeCritters.Critter c && s.body && s.body.IsChildOf(c.Root));

        /// <summary>짐승을 줍거나 손질할 때: 몸에 박힌 내 창을 뽑아 가방에 넣는다(가득이면 발밑에 내려놓음). 넣은 개수.
        /// 다른 사람 창은 몸에서 빼 그 자리에 둔다(주인이 회수함).</summary>
        int PullSpears(object body)
        {
            int got = 0;
            spearsBroken = 0;
            for (int i = spears.Count - 1; i >= 0; i--)
            {
                var s = spears[i];
                if (!s.body || !SpearInBody(s, body)) continue;
                s.host = null;
                if (s.ghost)
                {
                    s.body.SetParent(null, true);
                    continue;
                }
                if (GiveBackSpear(s))
                {
                    if (s.broken)
                    {
                        spearsBroken++;
                        camp.Notify("박혀 있던 창이 부서졌어요");
                    }
                    else got++;
                    Destroy(s.body.gameObject);
                    spears.RemoveAt(i);
                    NotifySpearGone(s);
                    continue;
                }
                LaySpear(s, _player.position);
                NotifySpearSettled(s);
            }
            return got;
        }

        // 창이 무언가에 닿았으면 true. 짐승이면 상처를 주고 그 몸에 꽂히고, 땅·나무면 박힌다.
        bool StrikeSpear(ThrownSpear s, Vector3 from, Vector3 to)
        {
            // 게·상어(PackCritters, 이 PC에서만 움직임): 창은 몸에 꽂지 않고 맞은 자리에 남긴다(상어가 끌고 가지 않게).
            if (!s.ghost && PackStrike(from, to, 2, s.velocity.normalized * SpearBlow, out var packPoint, out _))
            {
                s.tip = packPoint + s.velocity.normalized * SpearDepth;
                PlaceSpear(s);
                Startle(packPoint);
                Settle(s);
                return true;
            }
            if (!HitAlong(from, to, out var point, out var hare, out var rat, out var critter, out var boar, out var wolf, out var deerHit, out var pupHit)) return false;
            var way = s.velocity.normalized;
            object animal = null;
            Transform bone = null;
            if (hare != null) { animal = hare; bone = hare.ragdoll.Nearest(point); }
            else if (rat != null) { animal = rat; bone = rat.Nearest(point); }
            else if (critter != null) { animal = critter; bone = critter.Root; }
            else if (boar != null) { animal = boar; bone = boar.Nearest(point); }
            else if (wolf != null) { animal = wolf; bone = wolf.Nearest(point); }
            else if (deerHit != null) { animal = deerHit; bone = deerHit.Nearest(point); }
            else if (pupHit != null) { animal = pupHit; bone = pupHit.Nearest(point); }
            s.tip = point + way * SpearDepth;
            PlaceSpear(s);
            // 다른 사람 창은 보이기만 한다: 맞히기·놀라게 하기는 던진 사람 PC가 하고, 이 PC 짐승에도 꽂혀 보이게만 한다.
            if (s.ghost)
            {
                if (bone != null)
                {
                    s.host = animal;
                    s.body.SetParent(bone, true);
                }
                s.stuck = true;
                return true;
            }
            if (animal != null)
            {
                // 화살처럼 맞힌 뼈에 꽂혀 짐승과 함께 움직인다(살아서 달아나면 따라가고, 쓰러지면 몸에 꽂힌 채 남는다).
                if (hare == null || hare.state != HareState.Dead) HitAnimal(animal, way * SpearBlow, point);
                if (bone != null)
                {
                    s.host = animal;
                    s.lastAt = s.body.position;
                    s.body.SetParent(bone, true);
                }
            }
            else s.perch = new Perch { at = point };
            Startle(point);
            Settle(s);
            return true;
        }

        // ---- 박힌 창·화살 회수 (12-10)
        // 땅·나무에 박힌 내 창과 화살 가까이에서 E를 누르면 줍는 동작을 하고 가방에 넣는다. 화살은 손 닿는 것을 한 번에 모두 줍는다.
        // 짐승 몸에 박힌 화살은 그 짐승을 줍거나 손질할 때 같이 돌려받는다(ReturnArrows). 다른 사람이 쏜 화살(ghost)은 줍지 않는다.
        // 헤엄치면서도 줍는다.
        void UpdateRetrieve()
        {
            nearSpear = null;
            nearArrow = null;
            if (Picking || butchering || treating || MovementLocked || Stunned || Resting || Climbing
                || aiming || SpearAimView || Health.Fainted || PlayerFocus.CursorWanted) return;
            var pick = new InteractPick();
            var front = Vector3.zero;
            foreach (var s in spears)
            {
                if (!s.stuck || s.ghost || !s.body || s.host != null && !HostDown(s.host)) continue;
                var middle = s.body.position + s.body.forward * (SurvivorBlade.Length * .5f);
                float gap = GearGap(middle);
                if (gap == float.MaxValue || !Facing(middle, Mathf.Sqrt(gap) - SurvivorBlade.Length * .5f) || !pick.Take(middle, gap)) continue;
                nearSpear = s;
                front = middle;
            }
            // 퀵슬롯이 없는 씬(HuntingTest)은 화살이 끝없으므로 줍지 않는다.
            if (supplies != null)
                foreach (var a in arrows)
                {
                    if (!FreeArrow(a)) continue;
                    float gap = GearGap(a.body.position);
                    if (gap == float.MaxValue || !Facing(a.body.position) || !pick.Take(a.body.position, gap)) continue;
                    nearSpear = null;
                    nearArrow = a;
                    front = a.body.position;
                }
            if (nearSpear == null && nearArrow == null) return;
            gearOffer.Show(front);
            if (!gearOffer.Wins || ActionBusy || !HuntInput.InteractTapped) return;
            HuntInput.ConsumeInteract();
            if (nearSpear != null) RetrieveSpear(nearSpear);
            else RetrieveArrows();
            PlayOnce(SurvivorMotion.Activity.Gather);
        }

        // 땅·나무에 박힌 내 화살(짐승 몸에 박힌 것은 뼈의 자식이라 빠짐).
        static bool FreeArrow(Arrow a) => a.stuck && !a.ghost && a.body && a.body.parent == null;

        // 손이 닿으면 수평 거리의 제곱, 아니면 MaxValue.
        float GearGap(Vector3 point)
        {
            var gap = point - _player.position;
            if (gap.y < -GearHeight * .5f || gap.y > GearHeight) return float.MaxValue;
            gap.y = 0;
            float distance = gap.sqrMagnitude;
            return distance <= GearReach * GearReach ? distance : float.MaxValue;
        }

        void RetrieveSpear(ThrownSpear s)
        {
            if (!GiveBackSpear(s))
            {
                camp.Notify("가방이 가득 차 창을 챙길 수 없어요");
                return;
            }
            s.host = null;
            Destroy(s.body.gameObject);
            spears.Remove(s);
            NotifySpearGone(s);
            // 창끝에 꿴 물고기는 이제 가방에 넣는다. 참가자가 아직 방장 답을 기다리면 답이 올 때 넣는다(SpearFishAnswered).
            string retrieved = s.broken ? "창이 부서졌어요" : "창을 챙겼어요";
            if (!s.fish || s.fishPending)
            {
                camp.Notify(retrieved);
                return;
            }
            int fish = supplies != null ? supplies.Add(s.fishType, 1) : 1;
            camp.Notify(retrieved + (fish > 0 ? " +" + ResourceTypeNames.Korean(s.fishType) + " 1" : " (가방이 가득 차 물고기를 놓쳤어요)"));
        }

        // 손 닿는 곳의 내 화살을 가방에 들어가는 만큼 모두 줍는다.
        void RetrieveArrows()
        {
            int got = 0;
            for (int i = arrows.Count - 1; i >= 0; i--)
            {
                var a = arrows[i];
                if (!FreeArrow(a) || GearGap(a.body.position) == float.MaxValue) continue;
                if (supplies.Add(ResourceType.Arrow, 1) <= 0) break;
                Destroy(a.body.gameObject);
                arrows.RemoveAt(i);
                got++;
            }
            camp.Notify(got > 0 ? "화살 " + got + "개를 챙겼어요" : "가방이 가득 차 화살을 챙길 수 없어요");
        }

        // 짐승 몸에 박혀 있던 내 화살을 가방에 돌려준다(줍거나 손질할 때). 돌려준 개수.
        int ReturnArrows(System.Predicate<Arrow> inBody)
        {
            if (supplies == null) return 0;
            int count = 0;
            foreach (var a in arrows)
                if (!a.ghost && inBody(a)) count++;
            return count > 0 ? supplies.Add(ResourceType.Arrow, count) : 0;
        }

        string GearHint()
        {
            if (!gearOffer.Wins) return null;
            if (nearSpear != null) return "[E] 창 챙기기";
            if (nearArrow == null) return null;
            int count = 0;
            foreach (var a in arrows)
                if (FreeArrow(a) && GearGap(a.body.position) != float.MaxValue) count++;
            return count > 1 ? "[E] 화살 " + count + "개 챙기기" : "[E] 화살 챙기기";
        }

        string SpearHint()
        {
            if (spearAiming) return spearRaise < 1 ? "창을 드는 중" : "[좌클릭] 창 던지기   우클릭 떼기: 그만";
            if (spearThrow >= 0) return null;
            return "[우클릭 길게] 창 조준   [좌클릭] 창 찌르기";
        }

        bool BowOwned => supplies == null || supplies.Get(ResourceType.Bow) > 0;

        void SetAiming(bool aim)
        {
            aiming = aim;
            shotWanted = 0;
            if (aim) cam?.StartAim(_player.eulerAngles.y);
        }

        void LockCursor(bool locked)
        {
            // 에디터에서 Esc로 커서가 풀린 뒤 Game 뷰를 다시 누르면 Unity가 잠금을 되살리므로, 바뀔 때만 설정한다.
            if (locked == cursorLocked) return;
            cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void OnDisable()
        {
            if (aiming) SetAiming(false);
            LockCursor(false);
        }

        // What the crosshair points at. Things between the camera and the player do not count.
        Vector3 AimPoint(out bool solid)
        {
            var eye = cam.AimRay;
            var from = eye.origin;
            var to = eye.GetPoint(AimRange);
            solid = HitAlong(from, to, out var point, out _, out _, out _, out _, out _, out _, out _);
            return solid ? point : to;
        }

        // 화살이 나가는 속도. 십자선이 ZeroRange 안의 물체에 닿으면 그 점을 바로 맞히고(활과 눈 높이 차이만 보정),
        // 그 밖은 십자선 위 ZeroRange 지점에 높이 영점을 맞춰 쏜다. 그래서 먼 곳은 낙차만큼 아래에 떨어지고, 낙차 보정선을 보고 위를 겨눠야 한다.
        // 좌우는 화살이 실제로 닿을 거리에서 십자선과 만나게 한다. 활이 시선(AimShoulder)보다 왼쪽에 있어, 좌우까지 ZeroRange에
        // 맞추면 그 뒤로 화살이 계속 오른쪽으로 벌어졌다(12-29 사용자: 화살이 오른쪽으로 휨).
        // 덜 당긴 활은 느리게 나가 더 많이 떨어진다.
        Vector3 LaunchVelocity(Vector3 nock, Vector3 tip, Vector3 target, bool solid)
        {
            var eye = cam.AimRay;
            var origin = eye.origin;
            if (!solid || Vector3.Dot(target - origin, eye.direction) > ZeroRange)
            {
                var lined = SightLaunch(tip, out var start);
                var right = cam.AimRotation * Vector3.right;
                // 공기 저항은 나아가는 쪽 그대로 줄이므로 좌우 : 앞 비율이 끝까지 같다. 곧게 날아 그 거리에서 십자선 아래에 온다.
                var flat = new Vector3(lined.x, 0, lined.z);
                return lined + right * (Vector3.Dot(start - tip, right) * flat.magnitude / FlightRange(start, lined));
            }
            var delta = target - tip;
            var along = (tip - nock).normalized;
            float power = ArrowSpeed * Mathf.Lerp(WeakShot, 1, archer.Draw);
            if (Vector3.Dot(delta, along) < ShotNear) return along * power;
            // 영점 거리에서 중력으로 떨어질 만큼만 살짝 위로 쏜다.
            float time = delta.magnitude / power;
            return delta / time - Physics.gravity * (time * .5f);
        }

        // 활이 시선 바로 아래(좌우 차이 없음)에 있다고 보고 ZeroRange에 높이 영점을 맞춘 발사. start: 그때의 화살촉 자리.
        Vector3 SightLaunch(Vector3 tip, out Vector3 start)
        {
            var eye = cam.AimRay;
            var right = cam.AimRotation * Vector3.right;
            start = tip + right * Vector3.Dot(eye.origin - tip, right);
            var delta = eye.GetPoint(ZeroRange) - start;
            float power = ArrowSpeed * Mathf.Lerp(WeakShot, 1, archer.Draw);
            float time = delta.magnitude / power;
            return delta / time - Physics.gravity * (time * .5f);
        }

        // start에서 velocity로 쏜 화살이 처음 닿는 곳까지의 수평 거리(m). 멀리 있는 표적은 십자선을 위로 올려 쏘므로
        // 십자선이 가리키는 곳이 아니라 화살 길을 따라가며 잰다.
        float FlightRange(Vector3 start, Vector3 velocity)
        {
            const float Step = 1 / 30f;
            var p = start;
            for (float t = 0; t < 6; t += Step)
            {
                var from = p;
                StepArrow(ref p, ref velocity, Step);
                if (HitAlong(from, p, out var point, out _, out _, out _, out _, out _, out _, out _))
                {
                    p = point;
                    break;
                }
                if (p.y <= SeaLevel || (p - _player.position).sqrMagnitude > MaxArrowRange * MaxArrowRange) break;
            }
            return Mathf.Max(ZeroRange, Mathf.Sqrt(FlatGap(p, start)));
        }

        // 화살 한 걸음: 중력과 공기 저항. 비행(FlyArrows)과 낙차 보정선 계산(UpdateDropMarks)이 같이 쓴다.
        static void StepArrow(ref Vector3 tip, ref Vector3 velocity, float dt)
        {
            var accel = Physics.gravity - velocity * (ArrowDrag * velocity.magnitude);
            tip += velocity * dt + accel * (.5f * dt * dt);
            velocity += accel * dt;
        }

        // 지금 쏘면 화살이 지나갈 길을 미리 따라가, 시선 방향으로 25·50·100m가 되는 곳을 화면 위 점으로 기억한다.
        // 그 거리에 표적이 있을 때의 높이라 십자선 바로 아래에 선다(좌우는 LaunchVelocity가 맞춤). 흩어짐은 넣지 않는다. 닿기 전에 사라지는 거리는 그리지 않는다.
        void UpdateDropMarks()
        {
            for (int i = 0; i < dropMarkShown.Length; i++) dropMarkShown[i] = false;
            if (!aiming || archer.Aim < .5f) return;
            archer.ArrowLine(out _, out var tip);
            var eye = cam.AimRay;
            var origin = eye.origin;
            var v = SightLaunch(tip, out var p);
            const float Step = 1 / 60f;
            int next = 0;
            for (float t = 0; t < 6 && next < DropMarks.Length; t += Step)
            {
                StepArrow(ref p, ref v, Step);
                if ((p - _player.position).sqrMagnitude > MaxArrowRange * MaxArrowRange) break;
                while (next < DropMarks.Length && Vector3.Dot(p - origin, eye.direction) >= DropMarks[next])
                {
                    var screen = view.WorldToScreenPoint(p);
                    if (screen.z > 0)
                    {
                        dropMarkAt[next] = new Vector2(screen.x, Screen.height - screen.y);
                        dropMarkShown[next] = true;
                    }
                    next++;
                }
            }
        }

        void Shoot(Vector3 target, bool solid)
        {
            archer.ArrowLine(out var nock, out var tip);
            var velocity = Scatter(LaunchVelocity(nock, tip, target, solid), archer.Spread);
            var arrow = new Arrow { body = archer.CreateArrow(), tip = tip, velocity = velocity };
            arrows.Add(arrow);
            if (arrows.Count > MaxArrows)
            {
                if (arrows[0].body) Destroy(arrows[0].body.gameObject);
                arrows.RemoveAt(0);
            }
            archer.Release();
            Stamina.Spend(Vitals.Tuning.BowStamina);
            if (wildlifeRole != WildlifeRole.Solo) ArrowShot?.Invoke(tip, velocity);
            // Something closer than the arrow is long is hit at once.
            if (!Strike(arrow, archer.Shoulders, tip)) Place(arrow);
            TrailArrow(arrow);
        }

        // Turns a shot by a random angle inside the spread. Small errors are more likely than large ones.
        static Vector3 Scatter(Vector3 velocity, float spread)
        {
            var turn = Quaternion.LookRotation(velocity);
            var off = Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.forward) * Quaternion.AngleAxis(spread * Random.value, Vector3.right);
            return turn * off * Vector3.forward * velocity.magnitude;
        }

        void FlyArrows(float dt)
        {
            for (int i = arrows.Count - 1; i >= 0; i--)
            {
                var arrow = arrows[i];
                if (arrow.stuck)
                {
                    if (!arrow.ghost || (arrow.life -= dt) > 0) continue;
                    if (arrow.body) Destroy(arrow.body.gameObject);
                    arrows.RemoveAt(i);
                    continue;
                }
                var next = arrow.tip;
                StepArrow(ref next, ref arrow.velocity, dt);
                if (Strike(arrow, arrow.tip, next)) continue;
                arrow.tip = next;
                Place(arrow);
                if (next.y > SeaLevel && (next - _player.position).sqrMagnitude < MaxArrowRange * MaxArrowRange) continue;
                Destroy(arrow.body.gameObject);
                arrows.RemoveAt(i);
            }
        }

        static void Place(Arrow arrow)
        {
            var way = arrow.velocity.normalized;
            arrow.body.SetPositionAndRotation(arrow.tip - way * Archer.ArrowLength, Quaternion.LookRotation(way));
        }

        bool Strike(Arrow arrow, Vector3 from, Vector3 to)
        {
            // 게·상어(PackCritters, 이 PC에서만 움직임). 다른 사람 화살은 지나간다.
            if (!arrow.ghost && PackStrike(from, to, 1, arrow.velocity, out var packPoint, out var packBone))
            {
                arrow.stuck = true;
                arrow.tip = packPoint + arrow.velocity.normalized * RatPierce;
                Place(arrow);
                arrow.body.SetParent(packBone, true);
                Startle(packPoint);
                return true;
            }
            if (!HitAlong(from, to, out var point, out var hare, out var rat, out var critter, out var boar, out var wolf, out var deerHit, out var pupHit)) return false;
            arrow.stuck = true;
            arrow.tip = point + arrow.velocity.normalized * (hare != null || boar != null || wolf != null || deerHit != null || pupHit != null ? .16f : rat != null || critter != null ? RatPierce : .07f);
            Place(arrow);
            if (hare != null)
            {
                if (!arrow.ghost && hare.state != HareState.Dead) HitAnimal(hare, arrow.velocity, point);
                arrow.body.SetParent(hare.ragdoll.Nearest(point), true);
                arrow.hare = hare;
            }
            else if (rat != null)
            {
                if (!arrow.ghost && !rat.Dead) HitAnimal(rat, arrow.velocity, point);
                // The arrow goes with the trunk or head of the ragdoll.
                arrow.body.SetParent(rat.Nearest(point), true);
                arrow.rat = rat;
            }
            else if (critter != null)
            {
                arrow.body.SetParent(critter.Root, true);
                if (!arrow.ghost) HitAnimal(critter, arrow.velocity, point);
            }
            else if (boar != null)
            {
                // 살아 있을 때는 애니메이션 뼈에, 죽은 뒤에는 랙돌 뼈에 박힌 채 따라간다.
                arrow.body.SetParent(boar.Nearest(point), true);
                arrow.boar = boar;
                if (!arrow.ghost) HitAnimal(boar, arrow.velocity, point);
            }
            else if (wolf != null)
            {
                arrow.body.SetParent(wolf.Nearest(point), true);
                arrow.wolf = wolf;
                if (!arrow.ghost) HitAnimal(wolf, arrow.velocity, point);
            }
            else if (deerHit != null)
            {
                arrow.body.SetParent(deerHit.Nearest(point), true);
                arrow.deer = deerHit;
                if (!arrow.ghost) HitAnimal(deerHit, arrow.velocity, point);
            }
            else if (pupHit != null)
            {
                arrow.body.SetParent(pupHit.Nearest(point), true);
                arrow.pup = pupHit;
                if (!arrow.ghost) HitAnimal(pupHit, arrow.velocity, point);
            }
            else if (critter == null) arrow.perch = new Perch { at = point };
            // 다른 사람이 쏜 화살(ghost)은 보이기만 한다. 맞히기·놀라게 하기는 쏜 사람 PC가 이미 했다.
            if (!arrow.ghost) Startle(point);
            return true;
        }

        // An arrow that lands near living rabbits or rats sends them running away from where it struck.
        // least: 놀라는 거리를 적어도 이만큼(m)으로(큰 나무가 쓰러지는 소리).
        void Startle(Vector3 point, float least = 0)
        {
            float near = Mathf.Max(ScareRadius, least), deerNear = Mathf.Max(DeerScareRadius, least);
            // 참가자 화면의 동물은 따라가기만 하므로 방장 쪽 동물도 놀라게 한다.
            if (RemoteWildlife) StartleRequested?.Invoke(point);
            foreach (var h in hares)
            {
                if (h.state == HareState.Dead) continue;
                var gap = h.body.position - point; gap.y = 0;
                if (gap.sqrMagnitude > near * near) continue;
                h.scare = HareScareSeconds;
                h.scareFrom = point;
                h.timer = 0;
            }
            foreach (var r in rats)
            {
                var gap = r.Body.position - point; gap.y = 0;
                if (gap.sqrMagnitude <= near * near) r.Scare(point);
            }
            foreach (var b in boars)
                if (FlatGap(b.Body.position, point) <= near * near) b.Scare();
            foreach (var w in wolves)
                if (FlatGap(w.Body.position, point) <= near * near) w.Scare();
            foreach (var d in deer)
                if (FlatGap(d.Body.position, point) <= deerNear * deerNear) d.Scare(point);
            foreach (var p in pups)
                if (FlatGap(p.Body.position, point) <= near * near) p.Scare(point);
            critters.Startle(point);
        }

        // 큰 나무(기믹)가 쓰러지는 소리에 주변 동물이 경계한다(GDD 4-1). 동물을 움직이는 PC(방장·혼자)에서만.
        const float TreeFallHeard = 60;

        void OnLandmarkFelled(GameObject tree, float yaw, bool animate)
        {
            if (animate && tree != null && !RemoteWildlife) Startle(tree.transform.position, TreeFallHeard);
        }

        // While aiming, the arrow and bow must stay clear of trees and rocks.
        bool BowTouches()
        {
            if (archer.Aim < .5f) return false;
            archer.ArrowLine(out _, out var tip);
            archer.BowTips(out var top, out var bottom);
            var chest = archer.Shoulders;
            return Crosses(chest, tip) || Crosses(chest, top) || Crosses(chest, bottom) || Crosses(top, bottom);
        }

        // Checked both ways, because a ray that starts inside a trunk or the foliage does not see it.
        bool Crosses(Vector3 a, Vector3 b)
        {
            var way = b - a;
            float length = way.magnitude;
            if (length < 1e-4f) return false;
            return world.Obstacle(new Ray(a, way), length) || world.Obstacle(new Ray(b, -way), length);
        }

        // Nearest tree, rock, ground, player-built thing, rabbit or living rat on the way from one point to another.
        bool HitAlong(Vector3 from, Vector3 to, out Vector3 point, out Hare struck, out FieldRat struckRat, out TreeCritters.Critter struckCritter,
            out FieldBoar struckBoar, out FieldWolf struckWolf, out FieldDeer struckDeer, out FieldWolfPup struckPup)
        {
            struckPup = null;
            struckBoar = null;
            struckWolf = null;
            struckDeer = null;
            var way = to - from;
            float nearest = way.magnitude;
            var ray = new Ray(from, way);
            bool found = false;
            point = to;
            struck = null;
            struckRat = null;
            struckCritter = null;
            if (nearest < .0001f) return false;
            if (world.Obstacle(ray, out var hit, nearest)) { found = true; nearest = hit.distance; point = hit.point; }
            if (world.Ground(ray, out hit, nearest)) { found = true; nearest = hit.distance; point = hit.point; }
            if (BuiltOnWay(ray, out hit, nearest)) { found = true; nearest = hit.distance; point = hit.point; }
            foreach (var h in hares)
            {
                float s = h.body.lossyScale.z;
                bool dead = h.state == HareState.Dead;
                var tail = dead ? h.ragdoll.Tail : h.body.TransformPoint(0, .10f, -.10f);
                var nose = dead ? h.ragdoll.Nose : h.body.TransformPoint(0, .12f, .15f);
                if (!CapsuleHit(ray, tail, nose, (dead ? .06f : .10f) * s, nearest, out float at)) continue;
                found = true;
                nearest = at;
                point = ray.GetPoint(at);
                struck = h;
            }
            // Dead rats are left out, so they do not stop arrows the way rabbit bodies do.
            foreach (var r in rats)
            {
                if (r.Dead || !CapsuleHit(ray, r.Tail, r.Nose, r.Radius, nearest, out float at)) continue;
                found = true;
                nearest = at;
                point = ray.GetPoint(at);
                struck = null;
                struckRat = r;
            }
            // Squirrels and birds on the bare trees.
            if (critters != null && critters.Hit(ray, ref nearest, out var critter))
            {
                found = true;
                point = ray.GetPoint(nearest);
                struck = null;
                struckRat = null;
                struckCritter = critter;
            }
            // 살아 있는 멧돼지. 죽은 몸은 쥐처럼 화살을 막지 않는다.
            foreach (var b in boars)
            {
                if (b.Dead || !CapsuleHit(ray, b.Tail, b.Nose, b.Radius, nearest, out float at)) continue;
                found = true;
                nearest = at;
                point = ray.GetPoint(at);
                struck = null;
                struckRat = null;
                struckCritter = null;
                struckBoar = b;
            }
            // 살아 있는 늑대. 죽은 몸은 화살을 막지 않는다.
            foreach (var w in wolves)
            {
                if (w.Dead || !CapsuleHit(ray, w.HitTail, w.HitNose, w.Radius, nearest, out float at)) continue;
                found = true;
                nearest = at;
                point = ray.GetPoint(at);
                struck = null;
                struckRat = null;
                struckCritter = null;
                struckBoar = null;
                struckWolf = w;
            }
            // 살아 있는 사슴. 죽은 몸은 화살을 막지 않는다.
            foreach (var d in deer)
            {
                if (d.Dead || !CapsuleHit(ray, d.Tail, d.Nose, d.Radius, nearest, out float at)) continue;
                found = true;
                nearest = at;
                point = ray.GetPoint(at);
                struck = null;
                struckRat = null;
                struckCritter = null;
                struckBoar = null;
                struckWolf = null;
                struckDeer = d;
            }
            // 살아 있는 새끼 늑대(늑대 굴). 죽은 몸은 화살을 막지 않는다.
            foreach (var p in pups)
            {
                if (p.Dead || !CapsuleHit(ray, p.Tail, p.Nose, p.Radius, nearest, out float at)) continue;
                found = true;
                nearest = at;
                point = ray.GetPoint(at);
                struck = null;
                struckRat = null;
                struckCritter = null;
                struckBoar = null;
                struckWolf = null;
                struckDeer = null;
                struckPup = p;
            }
            return found;
        }

        // A rabbit is a row of spheres along its body, which is close enough for an arrow.
        static bool CapsuleHit(Ray ray, Vector3 a, Vector3 b, float radius, float length, out float at)
        {
            at = length;
            bool hit = false;
            const int spheres = 5;
            for (int i = 0; i < spheres; i++)
            {
                var toCenter = Vector3.Lerp(a, b, i / (spheres - 1f)) - ray.origin;
                float along = Vector3.Dot(toCenter, ray.direction);
                float gap = radius * radius - (toCenter.sqrMagnitude - along * along);
                if (gap < 0) continue;
                float half = Mathf.Sqrt(gap);
                if (along + half < 0) continue;
                float enter = Mathf.Max(0, along - half);
                if (enter > at) continue;
                at = enter;
                hit = true;
            }
            return hit;
        }

        // From here on the rabbit is a physics ragdoll: it keeps its own speed, takes the blow of the arrow and hangs loose.
        void Kill(Hare h, Vector3 blow, Vector3 point)
        {
            var way = blow.normalized;
            h.state = HareState.Dead;
            h.speed = 0;
            h.deadTime = 0;
            h.settled = false;
            h.perched = false;
            h.motion.Stop();
            // It rolls away from the arrow, or to either side when hit from the front or back.
            float across = Vector3.Dot(way, h.body.right);
            // A hit from the side already tips it, so it needs less help.
            float side = Mathf.Abs(across) > .3f ? -Mathf.Sign(across) * (1 - .85f * Mathf.Abs(across)) : Random.value < .5f ? -1 : 1;
            h.ragdoll.Drop(h.velocity * KeptSpeed + Flat(way) * KnockSpeed + Vector3.up * KnockHop,
                h.body.forward * (side * RollSpin), point, way * KnockImpulse);
            // 서식지 모드에서는 WildlifeSpawner가 수를 맞춘다.
            if (wildlife == null && !RemoteWildlife) spawns.Add(new Spawn { wait = SpawnSeconds });
        }

        void Lie(Hare h, float dt)
        {
            h.deadTime += dt;
            // A body at rest is frozen and costs no physics. One that slid into the sea stops under the surface.
            if (h.settled || !h.ragdoll.AtRest(dt) && h.ragdoll.Center.y > SeaLevel - .6f) return;
            h.settled = true;
            h.ragdoll.Freeze();
        }

        // Bodies stay where they fall. Each kill books one new rabbit, so the number of living rabbits stays the same.
        void Repopulate(float dt)
        {
            for (int i = spawns.Count - 1; i >= 0; i--)
            {
                var spawn = spawns[i];
                spawn.wait -= dt;
                if (spawn.wait > 0) continue;
                // Prefer a place the player cannot see; if there is none for a while, take any open place.
                if (FindSpawnPoint(spawn.tries < HiddenTries, out var spot))
                {
                    spawns.RemoveAt(i);
                    SpawnHare(spot);
                }
                else
                {
                    spawn.tries++;
                    spawn.wait = SpawnRetry;
                }
            }
        }

        void SpawnHare(Vector3 spot) => SpawnHareAt(spot, Quaternion.Euler(0, Random.Range(0f, 360f), 0));

        Hare SpawnHareAt(Vector3 spot, Quaternion rotation)
        {
            var body = new GameObject("Rabbit").transform;
            body.SetParent(warren, false);
            body.localScale = hareScale;
            body.SetPositionAndRotation(spot, rotation);
            EnsureModel(body, "FieldRabbit");
            foreach (var renderer in body.GetComponentsInChildren<Renderer>()) renderer.sharedMaterial = paint;
            var hare = AddHare(body, Random.Range(0f, 2.5f));
            Rest(hare);
            Animate(hare, 0);
            return hare;
        }

        Hare AddHare(Transform body, float clock)
        {
            // The ragdoll is built before the first clip poses the skeleton.
            var ragdoll = new Ragdoll(body, fur);
            var hare = new Hare { body = body, ragdoll = ragdoll, heading = Flat(body.forward), clock = clock,
                motion = new FieldMotion(body.GetChild(0).gameObject, "FieldRabbit", "Idle", "Walk", "Run",
                    "LeapLong", "LeapHigh", "Graze") };
            hares.Add(hare);
            hare.netId = Announce(WildlifeKind.Rabbit, hare, body);
            return hare;
        }

        // Once there are too many bodies, the oldest one out of view is cleared. Past the hard limit, the oldest goes anyway.
        void ClearBodies()
        {
            int bodies = 0;
            foreach (var h in hares) if (h.state == HareState.Dead) bodies++;
            while (bodies > MaxBodies)
            {
                Hare oldest = null;
                foreach (var h in hares)
                    if (h.state == HareState.Dead && (bodies > MaxBodiesHard || !InView(h.ragdoll.Center))
                        && (oldest == null || h.deadTime > oldest.deadTime)) oldest = h;
                if (oldest == null) return;
                RemoveHare(oldest);
                bodies--;
            }
        }

        void RemoveHare(Hare h)
        {
            for (int i = arrows.Count - 1; i >= 0; i--)
                if (arrows[i].hare == h) arrows.RemoveAt(i);
            h.motion.Dispose();
            hares.Remove(h);
            Forget(h.netId);
            // Arrows stuck in the body are its children and go with it.
            Destroy(h.body.gameObject);
        }

        // The best of many random spots: open ground, far from the player and apart from other rabbits.
        bool FindSpawnPoint(bool hidden, out Vector3 spot)
        {
            spot = default;
            float best = float.MinValue;
            // Inside the rabbit spots placed in the scene, or anywhere on the ground when there are none.
            var areas = Spots(HuntSpot.Kind.Rabbits);
            for (int i = 0; i < SpawnSamples; i++)
            {
                var bounds = world.Area;
                var at = new Vector3(Random.Range(bounds.min.x, bounds.max.x), 0, Random.Range(bounds.min.z, bounds.max.z));
                if (areas.Count > 0)
                {
                    var (centre, radius) = areas[Random.Range(0, areas.Count)];
                    var offset = Random.insideUnitCircle * radius;
                    at = centre + new Vector3(offset.x, 0, offset.y);
                }
                if (!GroundAt(at, out var ground) || ground.y < SpawnMinHeight || !OpenAround(ground)) continue;
                var gap = ground - _player.position; gap.y = 0;
                if (gap.magnitude < HareSafe || hidden && InView(ground)) continue;
                float score = Mathf.Min(gap.magnitude, SpawnDistance) + Random.value;
                foreach (var other in hares)
                    if ((other.ragdoll.Center - ground).sqrMagnitude < 1) score -= SpawnDistance;
                if (score <= best) continue;
                best = score;
                spot = ground;
            }
            return best > float.MinValue;
        }

        bool OpenAround(Vector3 ground)
        {
            for (int turn = 0; turn < 360; turn += 90)
                if (!GroundAt(ground + Quaternion.Euler(0, turn, 0) * Vector3.forward * .35f, out var side) || ObstacleAt(side)) return false;
            return !ObstacleAt(ground) && !Enclosed(ground);
        }

        // Trunks are open underneath and taller than ObstacleAt looks, so a point inside one seems clear from above.
        // From outside, the trunk's sides block every way in, while a gap between trees always leaves one way open.
        bool Enclosed(Vector3 ground)
        {
            var center = ground + Vector3.up * EncloseHeight;
            for (int turn = 0; turn < 360; turn += 45)
            {
                var way = Quaternion.Euler(0, turn, 0) * Vector3.forward;
                if (!world.Obstacle(new Ray(center + way * EncloseReach, -way), EncloseReach)) return false;
            }
            return true;
        }

        // 방장이면 다른 참가자의 화면도 본다: 참가자 눈앞에서 동물이 갑자기 생기거나 사라지지 않게(12-28 사용자).
        internal bool InView(Vector3 point)
        {
            point += Vector3.up * .2f;
            foreach (var p in peers)
                if (p.Sees(point)) return true;
            if (!view) return false;
            var v = view.WorldToViewportPoint(point);
            return v.z > 0 && v.x > -.1f && v.x < 1.1f && v.y > -.1f && v.y < 1.1f;
        }

        // ---- 멧돼지와 생존자 체력

#if UNITY_EDITOR
        // 테스트용 HP 감소(에디터에서만 F11). 짐승에게 맞은 것과 같아서 깜빡이고, 쉬던 것이 풀리고, 출혈 확률도 굴린다.
        // 무적 시간(1초) 안에 다시 누르면 깎이지 않는다.
        const float DebugHurtAmount = 20;

        void DebugHurt()
        {
            if (!HuntInput.DebugHurtPressed || Health.Fainted) return;
            bool wasBleeding = Vitals.Bleeding;
            if (!Vitals.TakeDamage(DebugHurtAmount, _player.position)) return;
            RememberHurt("테스트 키(F11)", DebugHurtAmount);
            camp.Notify("[테스트] HP -" + DebugHurtAmount + (!wasBleeding && Vitals.Bleeding ? " · 출혈!" : ""));
        }

        // 테스트용 날씨 바꾸기(에디터에서만 F12): 비 → 폭풍우 → 흐림 → 맑음 → 원래 날씨. 내 화면만 바뀐다.
        void DebugWeather()
        {
            if (!HuntInput.DebugWeatherPressed) return;
            WorldWeather.Override = WorldWeather.Override switch
            {
                null => WeatherKind.Rain,
                WeatherKind.Rain => WeatherKind.Storm,
                WeatherKind.Storm => WeatherKind.Cloudy,
                WeatherKind.Cloudy => WeatherKind.Clear,
                _ => null,
            };
            camp.Notify("[테스트] 날씨: " + WorldWeather.Korean(WorldWeather.Today) + (WorldWeather.Override.HasValue ? "" : " (원래 날씨)")
                + " · 지금 자리: " + (cover == CoverKind.Shelter ? "쉼터" : cover == CoverKind.Roof ? "지붕 아래" : "트인 곳"));
        }
#endif

        // 맞아서 밀려나는 중이거나 기절했거나 지쳐 잠들었거나 동료를 깨우는 중이면 걷기·조준·점프·줍기·손질을 하지 않는다.
        bool Stunned => stunned > 0 || Health.Fainted || Pinned || reviving || dozing;

        /// <summary>출혈을 치료하거나 동료를 깨우거나 업고 있으면 true. 그동안 재료 줍기·건설을 하지 않는다.</summary>
        internal bool Treating => treating || reviving || allyHeld;

        /// <summary>기절해서 깨어나기를 기다리는 중이면 true.</summary>
        internal bool IsFainted => Health.Fainted;

        // ---- 생존자 클립(SurvivorMotion) 고르기. 로컬 멀티에서 다른 사람 화면에도 같은 동작을 보이려고 공개한다.

        /// <summary>지금 하고 있는 활동(앉기·잠·수영·치료·손질·작업·기절).</summary>
        public SurvivorMotion.Activity MotionState => motionActivity != SurvivorMotion.Activity.None || swimming || Climbing ? motionActivity : upperAct;
        /// <summary>지금 걸음 종류(보통·추위·부상).</summary>
        public SurvivorMotion.Style MotionMoodState => motionMood;
        /// <summary>줍기 중 쪼그린 정도(0~1).</summary>
        public float MotionCrouch => motionCrouch;
        /// <summary>피를 흘리는 중인지(바닥에 핏자국이 떨어지는지). 수영·공중이면 떨어지지 않는다.</summary>
        public bool DrippingBlood => Vitals.Bleeding && !swimming && !Airborne;

        /// <summary>작업 기능(HuntingWorker)이 알려 주는 지금 작업 동작(벌목·건설·제작·채집). 없으면 None.</summary>
        internal SurvivorMotion.Activity WorkMotion { get; set; }
        /// <summary>나무·바위를 찍을 기운이 있는지(근접 공격과 같은 규칙: 지쳤거나 골절이면 못 함).</summary>
        internal bool CanStrike(out string reason)
        {
            reason = Stamina.Usable ? null : Stamina.Locked ? "다리가 부러져 캘 수 없어요" : "지쳐서 캘 수 없어요. 잠시 쉬세요";
            return reason == null;
        }
        internal void SpendStrike(bool light) => Stamina.Spend(light ? Vitals.Tuning.LightStrikeStamina : Vitals.Tuning.ChopStamina);
        /// <summary>사다리를 잡고 있어 손에 든 것을 보이지 않을 때(횃불은 그대로 든다).</summary>
        internal bool HandsOnLadder => Climbing;
        /// <summary>두 손으로 나뭇가지를 비비는 중(KindlingProps). 손에 든 것을 보이지 않는다.</summary>
        internal bool RubbingSticks => playerMotion?.Shown == SurvivorMotion.Activity.FireStick;
        internal bool HasMotion(SurvivorMotion.Activity activity) => playerMotion != null && playerMotion.Has(activity);
        internal bool IsPlayingChop => playerMotion?.Shown == SurvivorMotion.Activity.Chop;
        /// <summary>도끼질하며 날이 닿은 횟수(12-15). 도끼질 클립이 없으면 -1(채집 쪽이 시간으로 센다).</summary>
        internal int ChopStrikes => playerMotion != null && playerMotion.Has(SurvivorMotion.Activity.Chop) ? playerMotion.ChopStrikes : -1;

        // 여러 상태가 겹치면 앞의 것을 보인다: 기절 > 수영 > 지쳐 잠듦 > 사다리 > 한 번 동작(마시기·먹기 등) > 휴식 > 치료 > 손질 > 작업.
        SurvivorMotion.Activity MotionActivity()
        {
            // 늑대에게 깔려 있을 때도 쓰러진 자세(누움)를 쓴다.
            if (Health.Fainted || Pinned) return SurvivorMotion.Activity.Faint;
            if (swimming) return SurvivorMotion.Activity.Swim;
            if (dozing) return SurvivorMotion.Activity.Sleep;
            var ladderMotion = LadderMotion;
            if (ladderMotion != SurvivorMotion.Activity.None) return ladderMotion;
            if (oneShot != SurvivorMotion.Activity.None) return oneShot;
            var rodMotion = RodMotion();
            if (rodMotion.HasValue) return rodMotion.Value;
            if (rest == RestPose.Lie) return SurvivorMotion.Activity.Sleep;
            if (rest == RestPose.Sit) return SurvivorMotion.Activity.Sit;
            if (treating || reviving) return SurvivorMotion.Activity.Treat;
            if (butchering && butcherKneel > 0) return SurvivorMotion.Activity.Butcher;
            // 작업 자리로 걸어가는 동안은 작업 클립 대신 걷는다. 모닥불 세트 설치(제작)는 나무 비비기로 보인다.
            if (!MovementLocked || spotActive) return SurvivorMotion.Activity.None;
            // 불 피우기 클립을 아직 변환하지 않았으면 망치질(제작) 대신 가만히 선다.
            if (kindling && WorkMotion == SurvivorMotion.Activity.Craft)
                return playerMotion != null && playerMotion.Has(SurvivorMotion.Activity.FireStick) ? SurvivorMotion.Activity.FireStick : SurvivorMotion.Activity.None;
            return WorkMotion;
        }

        // 다리가 부러졌으면 절뚝이는 걸음(팔은 보통대로).
        // 체력이 낮을 때의 다친 걸음(Style.Hurt)은 배를 움켜쥐는 동작이라 12-23 사용자 요청으로 뺐다(클립 표는 SurvivorMotion에 남아 있음).
        // 저체온의 추운 걸음·덜덜 떠는 서기(Style.Cold)는 12-17 플레이테스트 뒤 사용자 요청으로 뺐다(클립 표는 SurvivorMotion에 남겨 둠).
        SurvivorMotion.Style MotionMood()
        {
            if (Effects.Fracture) return SurvivorMotion.Style.Limp;
            return SurvivorMotion.Style.Normal;
        }

        /// <summary>기절해 쓰러져 있는지. 로컬 멀티에서 다른 사람 화면에 쓰러진 모습을 보이려고 읽는다.</summary>
        public bool Fainted => Health.Fainted;

        /// <summary>생존자가 딛고 서는 레이어(지면·장애물·건축물). 다른 사람 핏자국을 바닥에 붙일 때 같은 판정을 쓴다.</summary>
        public int StandMask => standMask;

        // HP 0이 되는 순간 하던 일을 멈추고, 기절 화면이 끝나면 거점에서 깨운다(통합기획서 6-3).
        // 수영·잠수는 스태미나를 쓴다. 수면에 가만히 떠 있으면 소모가 없어 Stamina.Tick이 회복시킨다.
        // 물속에서 스태미나가 바닥나면 숨이 막혀 HP가 줄고, HP 0이면 기절(익사)해 거점에서 깨어난다(사망 없음, 기절 규칙과 같음).
        bool breathWarned, drownWarned;

        void UpdateBreath(float dt, bool moving)
        {
            if (Health.Fainted) return;
            var t = Vitals.Tuning;
            if (underwater) Stamina.Spend(t.DiveCost * dt);
            else if (moving) Stamina.Spend(t.SwimCost * dt);
            bool drowning = underwater && Stamina.Current <= 0;
            if (drowning)
            {
                Health.Drain(t.DrownDamage * dt);
                drownedAt = Time.time;
            }
            // 알림은 한 번만: 숨이 30% 아래로 떨어질 때, 숨이 막히기 시작할 때. 수면으로 나오면 다시 알릴 수 있다.
            if (underwater && !breathWarned && Stamina.Current < SurvivorStamina.Max * .3f)
            {
                breathWarned = true;
                camp.Notify("숨이 차요. [Space] 키로 올라가세요");
            }
            if (drowning && !drownWarned)
            {
                drownWarned = true;
                camp.Notify("숨이 막혀요! 물 밖으로 나가세요");
            }
            if (!underwater) breathWarned = drownWarned = false;
        }

        void UpdateFaint()
        {
            if (Health.Fainted && !wasFainted)
            {
                LogFaint();
                if (aiming) SetAiming(false);
                butchering = false;
                treating = false;
                rest = RestPose.None;
            }
            wasFainted = Health.Fainted;
            UpdateFaintWait();
            // 물에서 쓰러지면(헤엄치던 중·동료가 업은 채 물에 들어가 내려놓음) 구조를 기다리지 않고 혼자 기절한 것처럼 끝난다(12-17).
            // 업혀 있는 동안은 업은 사람이 물에 들어가면 먼저 내려놓으므로 여기서는 보지 않는다.
            if (Health.Fainted && (swimming || underwater) && !Carried && !drownedOut && Health.FaintLeft > 0)
            {
                drownedOut = true;
                EndRescueWait();
            }
            // 12-22: 저절로 깨어나지 않고 부활 버튼을 눌러야 한다. 모두 쓰러졌으면 방장이 다 같이 아침으로 되돌린다(MorningRollback).
            // 줍던 짐승은 동작이 끝나야 허리띠에 정리되므로 그 뒤에 깨운다.
            if (ReviveAsked && !EveryoneDown && !Picking) WakeAtBase();
        }

        // 솔로 기절(H-05): 거점(짓기 전에는 처음 자리)에서 깨어나고, 들고 있던 재료(음식 포함)는 쓰러진 자리에 쏟고 장비는 유지한다.
        // 장비 = 한 칸에 하나 들어가는 도구·무기·방패(ResourceTypeNames.IsTool). 허리에 매단 짐승과 횃불도 잃는다.
        // 서 있는 동료가 있으면 구조 제한 시간이 다 됐을 때만 온다(H-03, IslandField.Rescue). 전원 기절 롤백(H-04)이 생기면 여기서 갈라진다.
        // 무엇을 잃는지는 사망 화면이 미리 보여 주므로 깨어난 뒤에는 알리지 않는다(12-22).
        void WakeAtBase()
        {
            awaitingRescue = false;
            reviveAsked = false;
            // 업혀 있다 깨어나도 업은 사람 자리로 되돌아가지 않게 한다.
            wasCarried = false;
            while (hungOrder.Count > 0) RemoveCarcass(PutDown());
            carcass = null;
            butchering = false;
            treating = false;
            camp.Clear();
            SpillAndKeepEquipment();
            torch?.Lose();
            hungerStage = 0;
            rest = RestPose.None;
            knock = Vector3.zero;
            stunned = 0;
            ClearPin();
            TeleportPlayer(WakePoint());
            // HP는 SoloWakeHealth 비율, 포만감·수분은 조금 비운 채로, 체온·상태이상은 처음으로.
            Vitals.WakeUp();
            wasFainted = false;
            StandUp();
            snapCamera = true;
        }

        // 장비만 남기고 나머지는 쓰러진 자리에 쏟는다(12-28 사용자). 5분 안에 다시 가면 주울 수 있다. 장비는 제자리라 남은 내구도도 그대로다.
        void SpillAndKeepEquipment()
        {
            if (supplies is IDeathDrop bag) bag.DropExcept(_player.position, ResourceTypeNames.IsTool, (Tables.Config.FaintDropLifetime ?? 30000) / 100f);
            else supplies?.KeepOnly(ResourceTypeNames.IsTool);
        }

        // ---- 치료: 출혈은 붕대·소금물, 골절은 부목(12-23 사용자)을 들고 좌클릭 길게

        bool HasSplint => supplies != null && supplies.Get(ResourceType.Splint) > 0;
        float TreatSeconds => treatSplint ? SplintSeconds : treatByWash ? WashSeconds : BandageSeconds;
        ResourceType TreatItem => treatSplint ? ResourceType.Splint : treatByWash ? washItem : ResourceType.Bandage;

        bool HasBandage => supplies != null && supplies.Get(ResourceType.Bandage) > 0;
        bool HasSaline => supplies != null && supplies.Get(ResourceType.MedicalSaline) + supplies.Get(ResourceType.ShellMedicalSaline) + supplies.Get(ResourceType.BottleMedicalSaline) > 0;

        void UpdateTreat(float dt)
        {
            if (swimming) { treating = false; return; }
            if (treating)
            {
                // 좌클릭을 떼거나, 든 것을 바꾸거나, 맞아서 밀려나거나, 그새 출혈·골절이 나았으면 그만둔다(재료는 끝까지 해야 쓴다).
                bool released = !treatFromBag && (!HuntInput.FireHeld || !Holding(TreatItem));
                if (released || Stunned || !(treatSplint ? Effects.Fracture : Vitals.Bleeding))
                {
                    treating = false;
                    return;
                }
                treatTime += dt;
                if (treatTime < TreatSeconds) return;
                treating = false;
                if (treatSplint)
                {
                    if (!supplies.TrySpend(SplintCosts, null)) return;
                    Vitals.Splint();
                    camp.Notify("부목을 대서 부러진 다리가 나았어요 (부목 -1)");
                }
                else if (!treatByWash && supplies.TrySpend(BandageCosts, null))
                {
                    Vitals.Bandage();
                    camp.Notify("붕대로 상처를 감아 피를 멈췄어요 (붕대 -1)");
                }
                else if (treatByWash && Vitals.CanWashWound && supplies.TrySpend(new[] { new ResourceCost(washItem, 1) }, null))
                {
                    supplies.Add(WaterVessels.Empty(washItem), 1);
                    Vitals.WashWound();
                    camp.Notify("소금물로 상처를 씻었어요. 출혈이 빨리 멎어요 (소금물 -1)");
                }
                return;
            }
            // 시작은 퀵슬롯에서 붕대·소금물을 들고 좌클릭(UseHeld). 퀵슬롯이 없는 씬은 치료가 없다.
        }

        // 상태 태그에 붙이는 출혈 치료 안내.
        string TreatHint()
        {
            if (treating) return "";
            if (HasBandage) return "   붕대를 들고 [좌클릭 길게] 감으세요";
            if (HasSaline && Vitals.CanWashWound) return "   소금물을 들고 [좌클릭 길게] 씻으세요";
            return "   쉬면 빨리 멎어요";
        }

        // 출혈 중이면 화면 전체가 붉게 맥박 치고, 기절하면 어두워진다.
        // 시야 제한(통합기획서 9-2, V-03): 생존자 둘레 일정 거리 밖을 어둡게 덮는다. 밤에는 좁고, 횃불을 들면 넓어진다.
        // 거리(m)를 화면 크기로 바꿔서 그리므로 휠로 카메라를 멀리 빼도 보이는 땅 넓이는 같다.
        // 지금은 IMGUI 덮개다. 어둠 속 짐승을 실제로 안 보이게 하는 것(서버 판정)은 아니다.
        static Texture2D sightHole;
        float sightNow;

        void DrawSightLimit()
        {
            if (_sightDarkness <= 0 || cam == null || aiming) return;
            bool night = WorldClock.Running && WorldClock.IsNight;
            float target = (night ? _nightSightRadius : _sightRadius) + (torch != null && torch.Lit || NearPlacedTorch(SurvivorTorch.LightRadius) ? _torchSight : 0);
            // 낮밤·횃불이 바뀔 때 시야가 한 번에 튀지 않게 천천히 따라간다.
            sightNow = sightNow <= 0 ? target : Mathf.MoveTowards(sightNow, target, 6 * Time.unscaledDeltaTime);
            var camView = cam.View;
            var centre = _player.position + Vector3.up;
            var screen = camView.WorldToScreenPoint(centre);
            var edge = camView.WorldToScreenPoint(centre + camView.transform.right * sightNow);
            if (screen.z <= 0 || edge.z <= 0) return;
            // 바깥 테두리 반지름(px). 안쪽 60%는 투명하고 바깥으로 갈수록 어두워진다(텍스처).
            float radius = Vector2.Distance(screen, edge) / .8f;
            var centreGui = new Vector2(screen.x, Screen.height - screen.y);
            var hole = new Rect(centreGui.x - radius, centreGui.y - radius, radius * 2, radius * 2);
            if (sightHole == null) sightHole = MakeSightHole(128);
            var before = GUI.color;
            GUI.color = new Color(.02f, .03f, .05f, _sightDarkness);
            GUI.DrawTexture(hole, sightHole);
            // 구멍 텍스처 바깥은 꽉 채운다.
            var tex = Texture2D.whiteTexture;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Mathf.Max(0, hole.yMin)), tex);
            GUI.DrawTexture(new Rect(0, hole.yMax, Screen.width, Mathf.Max(0, Screen.height - hole.yMax)), tex);
            GUI.DrawTexture(new Rect(0, hole.yMin, Mathf.Max(0, hole.xMin), hole.height), tex);
            GUI.DrawTexture(new Rect(hole.xMax, hole.yMin, Mathf.Max(0, Screen.width - hole.xMax), hole.height), tex);
            GUI.color = before;
        }

        // 가운데가 뚫린 흰 원 텍스처: 반지름 60%까지 투명, 100%에서 불투명(색은 GUI.color로 입힌다).
        static Texture2D MakeSightHole(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + .5f) / size * 2 - 1, dy = (y + .5f) / size * 2 - 1;
                    float a = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.6f, 1, Mathf.Sqrt(dx * dx + dy * dy)));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        // 가장자리를 어둡게 덮는 텍스처(핀 화면에서 쓴다). 수분 부족 시야 흐림은 12-21에 없어졌다.
        static Texture2D blurEdge;

        // 가운데는 투명하고 가장자리로 갈수록 진해지는 흰 텍스처(색은 GUI.color로 입힌다).
        static Texture2D MakeEdgeTexture(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + .5f) / size * 2 - 1, dy = (y + .5f) / size * 2 - 1;
                    float a = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.35f, 1.25f, Mathf.Sqrt(dx * dx + dy * dy)));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        void DrawInjuryOverlay()
        {
            var before = GUI.color;
            // 기절 화면(FaintHud)이 스스로 어둡게 하므로 겹쳐서 캄캄해지지 않게 여기서는 그 화면이 없을 때만 덮는다.
            if (Health.Fainted) GUI.color = new Color(0, 0, 0, FaintScreen.Drawn ? 0f : .55f);
            else if (Vitals.Bleeding) GUI.color = new Color(.6f, 0, 0, .10f + .08f * Mathf.Sin(Time.time * 4));
            else
            {
                GUI.color = before;
                return;
            }
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = before;
        }

        // preview/animal(12-15): Animal pack 멧돼지(자기 텍스처 머티리얼). 예전 코드 모델은 "Hunting/Models/FieldBoar"(팔레트 머티리얼).
        const string BoarModel = "Hunting/Models/Pack/Boar/WildBoar_Rig";
        // 박치기 바위 서식지의 대머리 멧돼지(CastEmber 대머리 멧돼지 R2, 12-17).
        const string BaldBoarModel = "Hunting/Models/BaldBoar/CastEmber_BaldBoar_1p8x_R2";

        // 장면에 둔 멧돼지 자리(HuntSpot Boar)마다 한 마리. 서식지 모드에서는 WildlifeSpawner가 가끔 내보낸다.
        void SpawnBoars()
        {
            if (!Resources.Load<GameObject>(BoarModel)) throw new System.InvalidOperationException("Boar model missing");
            boarRoot = new GameObject("Field boars").transform;
            boarRoot.SetParent(transform, false);
            if (RemoteWildlife) return;
            foreach (var (centre, radius) in Spots(HuntSpot.Kind.Boar))
            {
                var offset = Random.insideUnitCircle * radius;
                if (OpenGround(centre + new Vector3(offset.x, 0, offset.y), out var ground, out var normal))
                    AddBoar(ground, normal, Random.Range(0f, 360f));
            }
        }

        void AddBoar(Vector3 point, Vector3 normal, float yaw)
        {
            var forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            AddBoarAt(point, Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, Vector3.up), Vector3.up));
        }

        FieldBoar AddBoarAt(Vector3 point, Quaternion rotation, bool bald = false)
        {
            var body = new GameObject("Boar " + (++boarCount)).transform;
            body.SetParent(boarRoot, false);
            body.SetPositionAndRotation(point, rotation);
            var baldPrefab = bald ? Resources.Load<GameObject>(BaldBoarModel) : null;
            if (bald && !baldPrefab) Debug.LogWarning("[Boar] 대머리 멧돼지 모델(" + BaldBoarModel + ")이 없어 보통 멧돼지로 둡니다.");
            bald = baldPrefab != null;
            var model = Instantiate(bald ? baldPrefab : Resources.Load<GameObject>(BoarModel), body, false);
            var boar = new FieldBoar(this, body, model, fur, bald);
            boars.Add(boar);
            boar.NetId = Announce(bald ? WildlifeKind.BaldBoar : WildlifeKind.Boar, boar, body);
            return boar;
        }

        void RemoveBoar(FieldBoar b)
        {
            for (int i = arrows.Count - 1; i >= 0; i--)
                if (arrows[i].boar == b) arrows.RemoveAt(i);
            boars.Remove(b);
            Forget(b.NetId);
            b.Dispose();
            // 박힌 화살은 뼈의 자식이라 같이 사라진다.
            Destroy(b.Body.gameObject);
        }

        // 파거나 쌓은 자리의 비탈은 짐승이 더 가팔라도(약 65도) 걸어 오르내린다. 구덩이에 갇히거나 쌓은 흙에 막혀 서 있지 않게(12-22 사용자).
        // 보통 비탈에서 막혔을 때만 묻는다(판 자리 목록을 훑으므로).
        const float DugClimb = 2.2f;
        static bool DugSlope(RaycastHit hit) => hit.normal.y > .42f && TerrainDig.DugNear(hit.point, TerrainDig.ChangeReach - TerrainDig.Radius);

        // ---- 판 자리 비탈을 부드럽게 (12-22 사용자: 멧돼지·늑대가 구덩이에서 튀어나오듯 나옴)
        // 걸음은 수평 거리로 재고 높이는 몸 가운데 한 점의 땅에 바로 붙여서, 가파른 흙 비탈에서는 실제로 1.5배 넘게 빨라지고 꺾이는 곳마다 튀었다.
        // 보통 땅은 완만하므로 판 자리 둘레에서만 바꾼다(보통 비탈의 쫓는 속도는 그대로).
        const float SlopeLook = 1f, SlopeUphillDrag = .25f;

        static bool OnDugGround(Vector3 p) => TerrainDig.DugNear(p, TerrainDig.ChangeReach);

        /// <summary>판 자리 비탈에서 수평 걸음에 곱할 값. 비탈을 따라 잰 빠르기가 평지와 같게 하고, 오를 때는 조금 더 늦춘다.</summary>
        internal float DugPace(Vector3 from, Vector3 way)
        {
            if (!OnDugGround(from) || !GroundAt(from, out var here) || !GroundAt(from + Flat(way) * SlopeLook, out var ahead)) return 1f;
            float slope = Mathf.Clamp((ahead.y - here.y) / SlopeLook, -2f, 2f);
            return (1f - SlopeUphillDrag * Mathf.Clamp01(slope)) / Mathf.Sqrt(1f + slope * slope);
        }

        /// <summary>판 자리에서는 앞발·뒷발 자리(가운데에서 half m)의 땅 높이를 같이 봐서 몸 높이와 기울기를 정한다. 비탈이 꺾여도 몸이 이어서 움직인다.</summary>
        internal void DugContour(ref Vector3 point, ref Vector3 normal, Vector3 way, float half = .7f)
        {
            if (!OnDugGround(point) || StandsOnDeck(point)) return;
            way = Flat(way);
            if (!GroundAt(point, out var here) || !GroundAt(point + way * half, out var front) || !GroundAt(point - way * half, out var back)) return;
            float most = half * 1.5f;
            float rise = Mathf.Clamp(front.y - here.y, -most, most), fall = Mathf.Clamp(back.y - here.y, -most, most);
            point.y = here.y + (rise + fall) * .25f;
            normal = Vector3.Cross(way * (2f * half) + Vector3.up * (rise - fall), Vector3.Cross(Vector3.up, way)).normalized;
        }

        // RatStep과 같지만 멧돼지는 키가 크고 몸이 길어서, 낮은 돌은 넘고 몸 앞쪽(BoarFront)까지 막힘을 본다.
        // 급한 턱(BoarClimb보다 높음)과 물가는 못 간다.
        const float BoarFront = .8f, BoarClimb = .35f, BoarRock = .3f;
        internal bool BoarStep(Vector3 from, Vector3 direction, float distance, out Vector3 next, out Vector3 up)
        {
            next = from;
            up = Vector3.up;
            var end = from + direction * distance;
            if (!StepHit(from, end, out var hit)) return false;
            // 깔아 둔 묶음 바닥은 땅으로 보고 올라선다(IslandField.Walls).
            var foot = hit.point;
            bool deck = OntoDeck(ref foot, from.y);
            if (deck)
            {
                hit.point = foot;
                hit.normal = Vector3.up;
            }
            else if ((hit.normal.y < .7f || hit.point.y - from.y > BoarClimb)
                && (hit.point.y - from.y > BoarClimb + distance * DugClimb || !DugSlope(hit))) return false;
            // 나무 줄기 메시(갈래·받침뿌리)는 바위로 보지 않는다(짐승은 가운데 기둥만 막힘, TreeRing).
            if (AnimalSceneryBelow(hit.point + Vector3.up * .8f, .8f, out var rock) && rock.point.y - hit.point.y > BoarRock) return false;
            if (AnimalRockOver(hit.point, BoarRock)) return false;
            var delta = hit.point - from;
            var feet = from;
            if (deck || StandsOnDeck(from))
            {
                // 단을 오르내리는 걸음은 높은 쪽 높이에서 수평으로 앞을 본다. 비스듬히 보면 하늘이나 바닥만 훑어 앞의 벽을 놓친다.
                feet.y = Mathf.Max(from.y, hit.point.y);
                delta.y = 0;
            }
            if (delta.sqrMagnitude > 1e-6f)
            {
                var ray = delta.normalized;
                float reach = delta.magnitude + BoarFront;
                // (12-17) 예전에는 몸 한가운데로 레이 두 줄(.3m·.65m)만 쏴서, 줄기가 중심선에서 조금만 비켜 있어도 못 보고
                // 몸통이 나무 속으로 들어갔다(몸보다 좁은 나무 사이도 지나가려 함). 이제 몸 폭(AnimalBody)만 한 구로 쓸어 본다.
                // 구는 .3~.7m 높이를 덮어 예전 두 레이 높이와 같다(그보다 낮은 돌은 지금처럼 넘는다).
                var center = feet + Vector3.up * AnimalBodyLift;
                if (BodyBlocked(center, ray, reach)) return false;
                if (!BodyLeaves(center, hit.point + Vector3.up * AnimalBodyLift)) return false;
                if (!ForkClear(from, hit.point)) return false;
                if (WallAhead(feet, ray, reach) || !LeavesWall(feet, hit.point)) return false;
            }
            next = hit.point;
            up = hit.normal;
            return true;
        }

        // 몸통 구를 걸음 방향으로 reach만큼 쓸어 막는 것이 있으면 true.
        // 벨 수 있는 나무의 줄기 메시(뿌리·갈래까지 그대로, TreeRing이 있는 것)는 보지 않는다: 짐승은 가운데 기둥(TreeRing)만 막힌다.
        static readonly RaycastHit[] bodyHits = new RaycastHit[16];

        bool BodyBlocked(Vector3 center, Vector3 ray, float reach)
        {
            int n = Physics.SphereCastNonAlloc(center, AnimalBody, ray, bodyHits, reach, world.ObstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = bodyHits[i];
                // 처음부터 겹쳐 있던 것(거리 0)은 SphereCast처럼 보지 않는다. 겹쳐 있는 몸은 BodyLeaves가 다룬다.
                if (h.distance <= 0 && h.point == Vector3.zero) continue;
                if (RingOf(h.collider).Radius > 0) continue;
                return true;
            }
            return false;
        }

        // 짐승용 SceneryAt·RockOver: from에서 아래로 distance만큼 본 가장 위의 장애물. 나무 줄기 메시는 빼고 본다
        // (갈래·받침뿌리를 바위로 보고 그 밑·그 위로 못 가게 막았다).
        static readonly RaycastHit[] downHits = new RaycastHit[16];

        bool AnimalSceneryBelow(Vector3 from, float distance, out RaycastHit hit)
        {
            hit = default;
            bool found = false;
            int n = Physics.RaycastNonAlloc(new Ray(from, Vector3.down), downHits, distance, world.ObstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = downHits[i];
                if (RingOf(h.collider).Radius > 0) continue;
                if (found && h.distance >= hit.distance) continue;
                hit = h;
                found = true;
            }
            return found;
        }

        bool AnimalRockOver(Vector3 ground, float clearance)
        {
            float top = Mathf.Max(world.Area.max.y, ground.y) + 60f;
            return AnimalSceneryBelow(new Vector3(ground.x, top, ground.z), top - ground.y, out var hit) && hit.point.y - ground.y > clearance;
        }

        // 짐승 몸통을 나타내는 구: 반지름(m)과 땅에서 띄운 중심 높이(m). 늑대(배율 1.5)·멧돼지·사슴의 몸통 반폭 정도.
        const float AnimalBody = .2f, AnimalBodyLift = .5f;
        static readonly Collider[] bodyOverlaps = new Collider[8];

        // SphereCast는 처음부터 겹쳐 있는 충돌체를 못 본다. 이미 줄기에 몸이 걸쳐 있으면 그 줄기에서 멀어지거나
        // 나란히 가는 걸음만 허락한다(더 파고들지 않고 빠져나오게). 모양이 오목한 메시(바위)는 가까운 점을 못 재므로
        // 예전처럼 SceneryAt·RockOver에 맡긴다.
        bool BodyLeaves(Vector3 at, Vector3 to)
        {
            int n = Physics.OverlapSphereNonAlloc(at, AnimalBody, bodyOverlaps, world.ObstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = bodyOverlaps[i];
                if (c is MeshCollider mesh && !mesh.convex) continue;
                float now = (c.ClosestPoint(at) - at).sqrMagnitude, then = (c.ClosestPoint(to) - to).sqrMagnitude;
                if (then < now - 1e-5f) return false;
            }
            return true;
        }

        // 이 땅에 짐승 몸통이 들어갈 자리가 있으면 true(나무·바위와 겹치지 않음).
        bool AnimalFits(Vector3 ground) =>
            !Physics.CheckSphere(ground + Vector3.up * AnimalBodyLift, AnimalBody, world.ObstacleMask, QueryTriggerInteraction.Ignore)
            // 어느 쪽을 보고 서도 몸·머리가 나무 둘레(TreeRing) 안에 들지 않는 자리만 고른다(생겨난 뒤 방향은 아무렇게나 정해진다).
            && !ForkAway(ground, Vector3.zero, out _)
            && !InWall(ground);

        // ---- 나무 가운데 기둥: 짐승은 기둥만 막히고 뿌리·갈래는 지나간다 (12-17 처음, 12-18 다시)
        // 벨 수 있는 나무는 ResourceNode가 보이는 줄기·가지 모양 그대로의 메시 충돌체(TrunkCollider, 오목함)를 쓴다(12-14, 화살용).
        // 판다누스는 받침뿌리와 갈래 사이가 오목해서, 짐승이 그 틈에 몸을 걸치면 어느 쪽으로 가도 안쪽 면에 막혀 덜덜 떨었고(12-18 영상),
        // 생존자가 뿌리 사이에 서 있으면 다가오지 못했다. 사슴·멧돼지·늑대·새끼 늑대 모두 이 걸음 판정(BoarStep)을 쓴다.
        // (12-17·12-18 오전의 갈래 판정은 밑동 세운 캡슐만 나무로 알아봤는데, 그 캡슐은 ResourceNode가 지워 한 번도 돌지 않았다.)
        // 뿌리·가지까지 덮는 큰 원(12-18 낮)은 기운 판다누스에서 원이 커져 늑대가 기둥에 붙은 생존자를 물지 못했다.
        // 그래서 짐승 걸음에서는 줄기 메시를 아예 보지 않고(BodyBlocked·AnimalSceneryBelow), 짐승 몸통 높이의
        // 기둥 굵기만 원기둥으로 막는다(사용자 12-18: "짐승은 중심 기둥만 인지하고 나머지는 통과"). 다리가 뿌리를, 머리가 갈래를
        // 조금 지나가 보일 수 있다. 물리 충돌체가 아니라 계산이라 화살·도끼·생존자는 그대로 실제 줄기 모양에 막힌다.
        const string TrunkHolderName = "TrunkCollider";
        // 기둥 굵기를 잴 높이: 나무 원점(땅)에서 RingLow~RingHigh(m). 짐승 몸통 구(0.3~0.7m)가 부딪히는 높이.
        // 받침뿌리는 대부분 이보다 낮고 갈래는 대부분 이보다 높아, 이 높이의 줄기만 짐승을 막는다.
        const float RingLow = .15f, RingHigh = .65f;
        // 기둥 원이 짐승 판정에 쓰이는 높이: 원점 0.5m 아래부터 원점 위 이만큼(m)까지. 바위 위처럼 이보다 높이 선 짐승은 상관없다.
        const float RingBand = 2f;
        // 기둥을 찾을 범위(m): 줄기 메시 충돌체가 이 안에 걸리면 본다(기운 줄기·넓은 뿌리 메시 경계까지 넉넉히).
        const float RingSearch = 3f;
        // 생겨나는 자리처럼 보는 쪽을 모를 때 둘레에 더 둘 여유(m): 머리가 어느 쪽을 봐도 원 밖이게(주둥이가 0.6~0.7m 앞).
        const float RingHead = .65f;
        // 걷는 짐승이 "바깥으로 빠져나오기"를 시작할 깊이(m). 둘레를 따라 미끄러지는 걸음은 원 가장자리에서 아주 조금 안으로
        // 들 수 있는데, 조금만 들어도 빠져나오기를 켜면 "바깥으로 ↔ 가려던 쪽"이 매 프레임 바뀌어 버벅거렸다(12-18 영상).
        const float RingEscape = .12f;
        static readonly Collider[] ringOverlaps = new Collider[64];
        // 줄기 충돌체마다 둘레. 나무 줄기가 아니면 반지름 0.
        readonly Dictionary<Collider, TreeRing> treeRings = new Dictionary<Collider, TreeRing>();

        struct TreeRing
        {
            internal Vector3 Axis;
            internal float Radius, Bottom, Top;
        }

        // to(땅)에 선 짐승 몸통이 나무 둘레 안에 들지 않으면 true. 이미 들어 있으면(밀려 들어감 등) 더 깊이 들어가지 않는 걸음은
        // 허락한다(둘레를 따라 미끄러지며 빠져나오게).
        // 몸통만 본다: 12-18 오전에는 머리(앞 0.65m)도 원 밖에 두게 해서, 기둥에 붙은 생존자에게 늑대 주둥이가 닿지 못해 물지 못했다.
        bool ForkClear(Vector3 from, Vector3 to)
        {
            float there = RingDepth(to, 0, out _);
            if (there <= 0) return true;
            return there <= RingDepth(from, 0, out _) + 1e-4f;
        }

        /// <summary>
        /// ground에 선 짐승이 나무 둘레 안에 들어 있으면 true와 빠져나갈 수평 방향(나무 축에서 바깥쪽).
        /// facing이 있으면(걷는 짐승) 몸통이 RingEscape보다 깊이 들었을 때만 true(가장자리에서 버벅거리지 않게).
        /// facing이 zero면 머리가 어느 쪽을 봐도 원 밖인지 본다(생겨나는 자리·무리 자리처럼 방향이 정해지지 않은 곳).
        /// </summary>
        internal bool ForkAway(Vector3 ground, Vector3 facing, out Vector3 away)
        {
            facing.y = 0;
            bool walking = facing.sqrMagnitude > 1e-6f;
            float depth = RingDepth(ground, walking ? -RingEscape : RingHead, out away);
            if (depth <= 0 || away.sqrMagnitude < 1e-6f) return false;
            away.Normalize();
            return true;
        }

        // 몸통이 나무 둘레(반지름 + margin) 안으로 가장 깊이 든 정도(m, 안 들면 0 이하)와 빠져나갈 수평 방향(든 만큼 더한 것).
        float RingDepth(Vector3 ground, float margin, out Vector3 push)
        {
            push = Vector3.zero;
            float deepest = -1;
            int n = Physics.OverlapSphereNonAlloc(ground + Vector3.up * AnimalBodyLift, RingSearch, ringOverlaps, world.ObstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var ring = RingOf(ringOverlaps[i]);
                if (ring.Radius <= 0) continue;
                // 원 높이 범위 밖(바위 위·아래 비탈)에 선 짐승은 이 나무 둘레와 상관없다.
                if (ground.y + 1.2f < ring.Bottom || ground.y > ring.Top) continue;
                var outward = ground - ring.Axis;
                outward.y = 0;
                float distance = outward.magnitude;
                float depth = ring.Radius + AnimalBody + margin - distance;
                if (depth <= 0) continue;
                deepest = Mathf.Max(deepest, depth);
                push += (distance > 1e-3f ? outward / distance : Vector3.forward) * depth;
            }
            return deepest;
        }

        // 나무 줄기 메시 충돌체(TrunkColliders가 만든 것)의 둘레. 처음 볼 때 한 번 재 둔다.
        TreeRing RingOf(Collider c)
        {
            if (treeRings.TryGetValue(c, out var known)) return known;
            var ring = default(TreeRing);
            if (c is MeshCollider mesh && !mesh.convex && c.name == TrunkHolderName && mesh.sharedMesh != null && mesh.sharedMesh.isReadable)
                ring = MeasureRing(mesh);
            treeRings[c] = ring;
            return ring;
        }

        static readonly List<Vector3> ringVertices = new List<Vector3>();

        // 기둥 반지름의 최소값(m)과, 몸통 높이에 줄기 정점이 하나도 없을 때 쓸 반지름(m).
        const float RingMinRadius = .12f, RingFallbackRadius = .25f;

        // 축: 나무 모델 원점(판다누스·코코넛·참나무 모두 원점이 밑동 한가운데, 높이는 땅 — Blender로 확인, 12-18).
        // 반지름: 원점 높이에서 RingLow~RingHigh(짐승 몸통 높이)에 있는 줄기 정점이 축에서 가장 멀리 떨어진 거리.
        // 12-18 낮에는 높이를 얇은 칸으로 잘라 칸마다 정점 가운데를 축으로 잡았는데, 코코넛 LOD0 줄기는 정점이 145개뿐이라
        // 한 칸에 둘레 고리의 반쪽만 걸려 축이 한쪽으로 비껴나고 반지름도 작게 재졌다(실제 기둥과 원이 어긋남).
        static TreeRing MeasureRing(MeshCollider mesh)
        {
            ringVertices.Clear();
            mesh.sharedMesh.GetVertices(ringVertices);
            if (ringVertices.Count == 0) return default;
            var toWorld = mesh.transform.localToWorldMatrix;
            var axis = mesh.transform.position;
            float radius = 0;
            bool found = false;
            foreach (var local in ringVertices)
            {
                var v = toWorld.MultiplyPoint3x4(local);
                if (v.y < axis.y + RingLow || v.y > axis.y + RingHigh) continue;
                radius = Mathf.Max(radius, Mathf.Sqrt((v.x - axis.x) * (v.x - axis.x) + (v.z - axis.z) * (v.z - axis.z)));
                found = true;
            }
            ringVertices.Clear();
            if (!found) radius = RingFallbackRadius;
            radius = Mathf.Max(radius, RingMinRadius);
            float bottom = axis.y - .5f, top = axis.y + RingBand;
#if UNITY_EDITOR
            // 기둥을 잰 나무 확인용(같은 모델은 한 번). Gizmos를 켜면 기둥이 초록 원으로 보인다(OnDrawGizmos).
            if (ringLogged.Add(mesh.sharedMesh.name))
                Debug.Log($"[IslandField] 짐승용 나무 기둥: {mesh.sharedMesh.name} 반지름 {radius:0.00}m (축 {axis}{(found ? "" : ", 몸통 높이에 줄기 없음")})");
#endif
            return new TreeRing { Axis = axis, Radius = radius, Bottom = bottom, Top = top };
        }

#if UNITY_EDITOR
        static readonly HashSet<string> ringLogged = new HashSet<string>();

        // 짐승이 한 번이라도 곁에서 판정한 나무의 둘레를 그린다.
        void OnDrawGizmos()
        {
            if (treeRings.Count == 0) return;
            Gizmos.color = new Color(.2f, 1f, .3f, .9f);
            foreach (var pair in treeRings)
            {
                var ring = pair.Value;
                if (pair.Key == null || ring.Radius <= 0) continue;
                const int Segments = 32;
                for (int k = 0; k < Segments; k++)
                {
                    float a = k * Mathf.PI * 2 / Segments, b = (k + 1) * Mathf.PI * 2 / Segments;
                    for (float y = ring.Bottom + .3f; y <= ring.Top; y += .6f)
                        Gizmos.DrawLine(ring.Axis + new Vector3(Mathf.Cos(a) * ring.Radius, y - ring.Axis.y, Mathf.Sin(a) * ring.Radius),
                            ring.Axis + new Vector3(Mathf.Cos(b) * ring.Radius, y - ring.Axis.y, Mathf.Sin(b) * ring.Radius));
                }
            }
        }
#endif

        // ---- 짐승 제자리걸음 감지 (12-17)
        // 끼임 시간(StuckSeconds)은 한 걸음도 못 갈 때만 센다. 나무와 바위 사이 같은 오목한 곳에서는 SteerStep이
        // 매번 조금씩 비껴 걸어 왔다 갔다만 하므로 끼임으로 세지지 않아 계속 제자리걸음을 했다.
        // 이제 걷고 있는데 StallSeconds 동안 StallDistance만큼도 못 나아가면 반대쪽으로 돌아가 보고, 그래도 안 되면 빼낸다.
        const float StallSeconds = 2, StallDistance = .3f;

        internal struct StallWatch
        {
            internal Vector3 anchor;
            internal float clock;
            internal int strikes;
        }

        /// <summary>걸음을 옮긴 뒤 at(새 자리)으로 부른다. 제자리걸음이면 side를 뒤집고, 두 번째면 true(빼내야 함).</summary>
        internal bool Stalled(ref StallWatch watch, Vector3 at, ref float side)
        {
            if ((at - watch.anchor).sqrMagnitude > StallDistance * StallDistance)
            {
                watch.anchor = at;
                watch.clock = 0;
                watch.strikes = 0;
                return false;
            }
            watch.clock += Time.deltaTime;
            if (watch.clock < StallSeconds) return false;
            watch.clock = 0;
            side = side < 0 ? 1 : -1;
            if (++watch.strikes < 2) return false;
            watch.strikes = 0;
            return true;
        }

        // ---- 큰 짐승(멧돼지·사슴·늑대) 우회 (12-11)
        // 예전에는 가려는 쪽이 바위·물가에 막히면 그 자리에서 같은 쪽으로만 계속 밀어 끼어 있었다(도망·추격이 멈춤).
        // 이제 가려는 쪽 SteerLook m 앞이 막혔으면 좌우로 SteerAngle씩 벌려 가며 트인 쪽을 찾아 그쪽으로 한 걸음 간다.
        // 한 번 고른 쪽(side)을 기억해 바위 둘레를 한 방향으로 돌아가게 한다(좌우로 번갈아 흔들리지 않게).
        // 앞이 다 막혀 있으면(가파른 비탈에서 멀리 보면 막히는 경우 등) 바로 한 걸음만 되는 쪽이라도 간다.
        // 멀리 보는 거리는 짧게 둔다(물가에 선 생존자를 쫓을 때 그 너머 물을 보고 옆으로 새지 않게).
        const float SteerLook = .8f, SteerAngle = 25f;
        const int SteerTries = 6;

        /// <summary>
        /// way로 distance만큼 가되 막혔으면 비껴 간다. used: 실제로 간 방향. side: 지난번 비낀 쪽(+1 오른쪽, -1 왼쪽, 짐승마다 기억).
        /// avoidFire면 불 곁으로는 들어가지 않는다(늑대).
        /// </summary>
        internal bool SteerStep(Vector3 from, Vector3 way, float distance, ref float side, bool avoidFire,
            out Vector3 next, out Vector3 up, out Vector3 used)
        {
            way.y = 0;
            used = way.sqrMagnitude > 1e-6f ? way.normalized : Vector3.forward;
            if (side == 0) side = Random.value < .5f ? 1 : -1;
            var wanted = used;
            // 1) 멀리 봐도 트인 쪽(가려는 쪽 먼저, 그다음 기억한 쪽부터 좌우로 벌려 감).
            for (int i = 0; i <= SteerTries * 2; i++)
            {
                var dir = SteerWay(wanted, i, side);
                if (!BoarStep(from, dir, Mathf.Max(distance, SteerLook), out _, out _)) continue;
                if (!SteerOk(from, dir, distance, avoidFire, out next, out up)) continue;
                if (i > 0) side = (i % 2 == 1) ? side : -side;
                used = dir;
                return true;
            }
            // 2) 한 걸음만이라도 되는 쪽.
            for (int i = 0; i <= SteerTries * 2; i++)
            {
                var dir = SteerWay(wanted, i, side);
                if (!SteerOk(from, dir, distance, avoidFire, out next, out up)) continue;
                if (i > 0) side = (i % 2 == 1) ? side : -side;
                used = dir;
                return true;
            }
            next = from;
            up = Vector3.up;
            return false;
        }

        // i = 0이면 가려는 쪽, 그다음은 side 쪽 25°, 반대쪽 25°, side 쪽 50°, ... 순서.
        static Vector3 SteerWay(Vector3 wanted, int i, float side)
        {
            if (i == 0) return wanted;
            int ring = (i + 1) / 2;
            float sign = i % 2 == 1 ? side : -side;
            return Quaternion.Euler(0, sign * ring * SteerAngle, 0) * wanted;
        }

        bool SteerOk(Vector3 from, Vector3 dir, float distance, bool avoidFire, out Vector3 next, out Vector3 up)
        {
            if (!BoarStep(from, dir, distance, out next, out up)) return false;
            return !avoidFire || !Repels(next) || Repels(from);
        }

        // 두 점 사이를 나무·바위가 가리지 않으면 true. 동물이 사람을 알아채는지는 지은 것까지 보는 InSight(IslandField.Walls)를 쓴다.
        internal bool ClearLine(Vector3 a, Vector3 b) => !Crosses(a, b);

        // 멧돼지에게 들이받힘·늑대에게 물림: 체력이 깎이고 push 방향으로 밀려나며 잠깐 조작이 안 된다.
        // push의 길이는 밀려나는 비율이다(1 = KnockDistance 4m, 멧돼지 0.4 = 1.6m, 늑대 0.25 = 1m). 멀티 메시지가 push를 그대로 보내므로 참가자에게도 같다.
        // 줍는 중이면 허리띠 상태가 꼬이지 않게 밀지는 않고 피해만 받는다. 피해가 들어갔으면 true(무적 시간이면 false).
        // source: 쓰러진 원인 로그에 적을 이름(없으면 때린 자리 곁의 짐승을 찾는다).
        internal bool Gore(Vector3 from, Vector3 push, float damage, string source = null)
        {
            bool wasBleeding = Vitals.Bleeding;
            if (!Vitals.TakeDamage(damage, from, canBleed: true)) return false;
            RememberHurt(source ?? AttackerAt(from), damage);
            // 맞아도 움찔 동작(IP_hit)은 틀지 않는다(12-16 사용자). 1.97초짜리 온몸 동작이라 밀려난 뒤 걸으면서도
            // 아파하는 자세가 이어져 발이 미끄러졌다. 맞은 것은 밀려남·빨간 번쩍임·체력 바로 보인다.
            if (!wasBleeding && Vitals.Bleeding) camp.Notify("피를 흘리고 있어요! " + TreatHint().Trim());
            if (aiming) SetAiming(false);
            butchering = false;
            // 줍는 중이거나 늑대에게 깔려 있으면 밀지 않는다(깔려 있으면 화면만 흔들림: 참가자가 방장 늑대에게 물릴 때).
            if (Pinned) pinShake = 1;
            if (Picking || Pinned) return true;
            push.y = 0;
            float share = push.sqrMagnitude > 1e-6f ? Mathf.Clamp01(push.magnitude) : 1;
            knockDistance = KnockDistance * share;
            var way = Flat(Flat(push) + Flat(_player.position - from) * .5f);
            knock = way * (2 * knockDistance / KnockSeconds);
            // 짧게 밀릴수록 덜 뜨고, 조작이 안 되는 시간도 짧다.
            stunned = KnockSeconds * Mathf.Lerp(.5f, 1, share);
            if (!Airborne) liftSpeed = GoreHop * share;
            return true;
        }

        // 밀려나는 중이면 한 프레임만큼 옮기고 true. 나무·바위에 막히면 그 자리에서 멈춘다.
        bool Knockback(float dt)
        {
            if (knock.sqrMagnitude < 1e-4f) return false;
            float want = knock.magnitude * dt;
            if (MovePlayer(knock * dt) < want * .5f) knock = Vector3.zero;
            // 처음 속도에서 KnockSeconds 동안 일정하게 줄어 knockDistance만큼 간다.
            knock = Vector3.MoveTowards(knock, Vector3.zero, 2 * knockDistance / (KnockSeconds * KnockSeconds) * dt);
            return true;
        }

        // ---- 생존 HUD에 내주는 상태 (그리기는 UI 기능의 SurvivalHud가 맡는다)

        float ISurvivalStatus.Health01 => Health.Current / SurvivorHealth.Max;
        float ISurvivalStatus.HitFlash => Health.Flash;
        bool ISurvivalStatus.HealthFalling => Vitals.HealthFalling;
        float ISurvivalStatus.Stamina01 => Stamina.Current / SurvivorStamina.Max;
        bool ISurvivalStatus.Exhausted => Stamina.Exhausted;
        float ISurvivalStatus.Hunger01 => Hunger.Current / SurvivorHunger.Max;
        float ISurvivalStatus.Thirst01 => Thirst.Current / SurvivorThirst.Max;
        float ISurvivalStatus.BodyTemperature => Warmth.Current;
        float ISurvivalStatus.Mending01 => Health.Mending / SurvivorHealth.Max;
        SurvivalCondition ISurvivalStatus.Conditions => Vitals.Conditions;
        float ISurvivalStatus.PoisonCover01 => Health.Fainted ? 0 : Mathf.Min(Effects.PoisonCover, Health.Current) / SurvivorHealth.Max;
        float ISurvivalStatus.FatigueBlock01 => Block01(0);
        float ISurvivalStatus.HungerBlock01 => Block01(1);
        float ISurvivalStatus.ThirstBlock01 => Block01(2);

        // 피로(0)·허기(1)·탈수(2)가 막은 스태미나 비율.
        float Block01(int which)
        {
            if (Health.Fainted) return 0;
            Vitals.StaminaBlocks(out float fatigue, out float hunger, out float thirst);
            return (which == 0 ? fatigue : which == 1 ? hunger : thirst) / SurvivorStamina.Max;
        }
        Vector3 ISurvivalStatus.Position => _player.position;
        float ISurvivalStatus.Heading => _player.eulerAngles.y;

        // 상태이상 8종(12-21)과 수영·휴식·젖음을 글자 태그로. HUD는 아이콘(Conditions)을 쓰고, 가방 창의 상태 목록이 이 글자를 쓴다.
        // 12-22 사용자: "스태미나 막힘"처럼 만드는 사람만 아는 말 대신, 쉬운 말로 짧게 쓴다(한 줄, 15자 안쪽).
        void ISurvivalStatus.GetStatusTags(List<StatusTag> tags)
        {
            if (Health.Fainted) return;
            if (Vitals.Bleeding) tags.Add(new StatusTag(treating && !treatSplint ? "치료 중" : HasBandage ? "피가 나요 · 붕대 감기" : "피가 나요", 4));
            if (Effects.Venom) tags.Add(new StatusTag("독이 퍼졌어요", 4));
            if (Effects.Fracture)
                tags.Add(new StatusTag(treating && treatSplint ? "부목 대는 중" : HasSplint ? "다리 골절 · 부목 대기" : FractureText, 3));
            if (underwater && Stamina.Current <= 0) tags.Add(new StatusTag("숨이 막혀요!", 4));
            else if (swimming && Stamina.Exhausted) tags.Add(new StatusTag("지쳐서 잠수 못 해요", 3));
            else if (underwater) tags.Add(new StatusTag("숨 참는 중", 2));
            else if (swimming) tags.Add(new StatusTag("수영 중", 1));
            if (Resting) tags.Add(new StatusTag("쉬는 중", 1));
            if (cover == CoverKind.Shelter && Warmth.Condition != SurvivorTemperature.State.Hyperthermia) tags.Add(new StatusTag("쉼터 안이라 따뜻해요", 1));
            if (Vitals.Fatigue > 0) tags.Add(Vitals.Fatigue >= Vitals.Tuning.FatigueWarn ? new StatusTag("졸려요 · 곧 잠들어요", 4) : new StatusTag("피곤해요 · 자면 풀려요", 3));
            if (Vitals.Sated) tags.Add(new StatusTag("포만감 · 빨리 나아요", 1));
            if (Hunger.Starving) tags.Add(new StatusTag("굶어서 체력이 줄어요", 4));
            else if (Vitals.Hungry) tags.Add(new StatusTag(Vitals.Starving ? "배가 너무 고파요" : Vitals.HungerStage >= 2 ? "배가 고파요" : "배가 조금 고파요", Vitals.Starving ? 3 : 2));
            if (Thirst.Parched) tags.Add(new StatusTag("목말라 체력이 줄어요", 4));
            else if (Vitals.Thirsty) tags.Add(new StatusTag(Vitals.Dehydrated ? "목이 너무 말라요" : Vitals.ThirstStage >= 2 ? "목이 말라요" : "목이 조금 말라요", Vitals.Dehydrated ? 3 : 2));
            if (Warmth.Abnormal)
            {
                // 저체온 35.5°C 이하, 고체온 38.0°C 이상. 오래 이어지면 체력이 준다(통합기획서 6-1).
                bool cold = Vitals.Cold;
                tags.Add(Warmth.Hurting
                    ? new StatusTag(cold ? "추워서 체력이 줄어요" : "더워서 체력이 줄어요", 4)
                    : new StatusTag(cold ? "추워요" : "더워요", 3));
            }
            // 물에 들어가 있거나 젖어 있으면 몸이 식는다(연못에 숨기 페널티, 12-15).
            if (Warmth.InWater) tags.Add(new StatusTag(Wading ? "물속이라 느리고 추워요" : "물속이라 추워요", 2));
            else if (Warmth.RainedOn) tags.Add(new StatusTag("비를 맞아 추워요", 2));
            else if (Warmth.Wet) tags.Add(new StatusTag("옷이 젖었어요", 1));
        }

        // ---- 포만감 · 수분 · 체온 · 병 (규칙은 SurvivorVitals, 수치는 SurvivalTuning)

        // 비를 막아 주는 것(지붕·바위 처마)이 머리 위에 있는지와, 날씨가 바뀐 것을 알리기.
        void UpdateWeather(float dt)
        {
            roofCheck -= dt;
            if (roofCheck <= 0)
            {
                roofCheck = RoofCheckEvery;
                cover = WeatherCover.At(_player.position, RoofFrom, WallFrom, _player);
                WorldWeather.UnderRoof = cover != CoverKind.Open;
            }
            WorldWeather.Submerged = underwater;

            // 참가자는 막 들어왔을 때 방장 날짜를 받기 전이라 잠깐 다른 날 날씨일 수 있다. 잠시 그대로일 때만 알린다.
            var today = WorldWeather.Today;
            weatherSame = today == weatherSeen ? weatherSame + dt : 0;
            weatherSeen = today;
            if (today == weatherTold || weatherSame < WeatherTellAfter) return;
            bool rained = WorldWeather.IsRain(weatherTold), rains = WorldWeather.IsRain(today);
            weatherTold = today;
            if (today == WeatherKind.Storm)
            {
                camp.Notify("폭풍우가 몰아쳐요. 지붕과 벽 3면이 있는 쉼터 안에서만 불이 버텨요");
                return;
            }
            if (rains && !rained) camp.Notify("비가 와요. 지붕 아래에서는 젖지 않아요");
            else if (rained && !rains) camp.Notify("비가 그쳤어요");
        }

        void UpdateNeeds(float dt, bool walking)
        {
            UpdateWeather(dt);
            if (Health.Fainted) return;
            bool night = WorldClock.Running && WorldClock.IsNight;
            bool hadFatigue = Vitals.Fatigue > 0;
            Vitals.TickNeeds(dt, rest, playerRunning, walking, night, NearWarmFire(), torch != null && torch.Lit, NearWarmTorch(), cover, WorldWeather.Today,
                travelWear?.WornTravelGear ?? default, InWater, InBed);
            if (hadFatigue && Vitals.Fatigue <= 0) camp.Notify("푹 잤어요. 피로가 풀렸어요");
            int stage = Vitals.HungerNoticeStage;
            if (stage > hungerStage) camp.Notify(stage == 2 ? "굶주려서 체력이 줄고 있어요. 무엇이든 먹어야 해요" : "배가 고파요");
            hungerStage = stage;
            // 12-22: 저체온 피해는 화면 가장자리 표시만으로 알기 어려워 "갑자기 죽었다"고 느꼈다. 줄기 시작할 때 한 번 알린다.
            bool coldHurt = Vitals.Cold && Warmth.Hurting;
            if (coldHurt && !coldHurtTold)
                camp.Notify(Warmth.InWater ? "몸이 얼어 체력이 줄고 있어요. 물에서 나와 불 곁으로 가세요" : "몸이 얼어 체력이 줄고 있어요. 불 곁으로 가세요");
            coldHurtTold = coldHurt;
        }

        // 쉼터 판정은 광선을 여러 번 쏘므로 가끔만 다시 본다.

        bool NearWarmFire()
        {
            foreach (var c in camps)
                if (c.Source.Burning && (c.Fire - _player.position).sqrMagnitude < WarmRadius * WarmRadius) return true;
            return false;
        }

        internal bool CanEat(ResourceType food, out string reason)
        {
            bool drink = Food.IsDrink(food);
            reason = Health.Fainted ? "쓰러져 있어요" : Picking || butchering || treating || aiming || MovementLocked || Stunned || ActionBusy ? "다른 동작 중이에요"
                : drink && Food.Thirst(food) > 0 && Vitals.Quenched ? "목이 마르지 않아요"
                : !drink && Vitals.Full ? "배가 불러요" : null;
            return reason == null;
        }

        // 삼키는 순간(IslandField.Upper): 가방에서 1개를 빼고 효과를 준다. 물이면 담았던 빈 그릇(코코넛 껍데기)이 가방으로 돌아온다.
        void Swallow(ResourceType food)
        {
            bool drink = Food.IsDrink(food);
            if (supplies != null && !supplies.TrySpend(new[] { new ResourceCost(food, 1) }, null)) return;
            if (drink) supplies?.Add(WaterVessels.Empty(food), 1);
            Consume(food, 1, ResourceTypeNames.KoreanObject(food) + (drink ? " 마셨어요" : " 먹었어요"));
        }

        // 아침에 가방의 날고기·날생선이 상했다. 아무 말 없이 바뀌면 고기가 사라진 것처럼 보인다.
        void OnFoodSpoiled(int count) => camp?.Notify("밤사이 날고기·날생선 " + count + "개가 상했어요. 구워 두면 상하지 않아요");

        // 먹고 마신 효과. share: 손으로 떠 마시면 반 잔.
        void Consume(ResourceType food, float share, string what)
        {
            float full = Food.Hunger(food) * share, wet = Food.Thirst(food) * share;
            Vitals.Consume(full, wet);
            // 12-31: 음식의 HP는 바로 차지 않고 서서히 찬다(물은 없음).
            float heal = Food.Heal(food) * share;
            Health.Mend(heal);
            hungerStage = Vitals.HungerNoticeStage;
            var text = new System.Text.StringBuilder(what).Append(" (");
            if (heal > 0) text.Append("체력 천천히 +").Append(Mathf.RoundToInt(heal)).Append(full > 0 || wet != 0 ? ", " : "");
            if (full > 0) text.Append("포만감 +").Append(Mathf.RoundToInt(full)).Append(wet != 0 ? ", " : "");
            if (wet != 0) text.Append("수분 ").Append(wet > 0 ? "+" : "").Append(Mathf.RoundToInt(wet));
            text.Append(')');
            // 12-21: 식중독은 중독으로 합쳐졌다. 독 음식·날것·연못 물이 모두 중독을 건다. 바닷물은 수분이 줄기만 한다(구토·경직 없음).
            if (Effects.TryApply(SurvivorStatusEffects.Effect.Venom, Food.PoisonChance(food)))
            {
                text.Append("  ·  중독됐어요… 쉬면 빨리 나아요");
                if (food == ResourceType.PoisonBerry) BerryLore.Learn();
            }
            camp.Notify(text.ToString());
        }

        // ---- 물 뜨기 (E, 물가)

        ResourceType WaterItem(WaterKind kind) => kind == WaterKind.Sea ? ResourceType.SeaWater : ResourceType.PondWater;

        string WaterHint()
        {
            string name = waterHere == WaterKind.Sea ? "바닷물" : "연못 물";
            int bowls = supplies != null ? supplies.Get(ResourceType.Bowl) : 0;
            int shells = supplies != null ? supplies.Get(ResourceType.CoconutShell) : 0;
            if (heldItem == null && bowls <= 0 && shells > 0) return "[E] " + name + " 뜨기 (코코넛 껍데기 " + shells + ")";
            if (heldItem == null)
                return bowls > 0 ? "[E] " + name + " 뜨기 (빈 그릇 " + bowls + ")" : "[E] " + name + " 마시기 (반 잔)";
            string drink = "[E] " + name + " 마시기 (반 잔)";
            if (Holding(ResourceType.Bowl)) return "[E] " + name + " 뜨기";
            if (Holding(ResourceType.CoconutShell) || Holding(ResourceType.Bottle)) return "[E] " + name + " 뜨기";
            return bowls > 0 ? drink + "   ·   빈 그릇을 들고 [E] 뜨기" : shells > 0 ? drink + "   ·   코코넛 껍데기를 들고 [E] 뜨기"
                : supplies != null && supplies.Get(ResourceType.Bottle) > 0 ? drink + "   ·   물통을 들고 [E] 뜨기" : drink;
        }

        // 퀵슬롯이 없는 씬: 그릇이 있으면 뜨고, 없으면 손으로 마신다.
        void ScoopWater(WaterKind kind)
        {
            if (!ScoopWithBowl(kind, ResourceType.Bowl) && !ScoopWithBowl(kind, ResourceType.CoconutShell) && !ScoopWithBowl(kind, ResourceType.Bottle)) DrinkByHand(kind);
        }

        // 빈 그릇(또는 코코넛 껍데기) 1개로 물을 뜬다. 없으면 false.
        bool ScoopWithBowl(WaterKind kind, ResourceType vessel)
        {
            if (supplies == null || supplies.Get(vessel) <= 0) return false;
            // 물가 끝에 쪼그려 앉아 그릇을 담그는 자리로 걸어가 뜨는 동작을 한다. 물가를 못 찾으면 그 자리에서.
            // 물은 그릇이 잠기는 순간 들어온다. 그 전에 그만두면 그릇도 그대로다.
            if (playerMotion != null && playerMotion.Has(SurvivorMotion.Activity.FillBowl)
                && waterMap != null && waterMap.TryFindShore(_player.position, ShoreSearch, out var edge, out var toWater))
                ActAt(edge + toWater * BowlOverEdge, toWater, SurvivorMotion.Activity.FillBowl,
                    () => PlayOnce(SurvivorMotion.Activity.FillBowl, () => FillVessel(kind, vessel)));
            else PlayOnce(SurvivorMotion.Activity.FillBowl, () => FillVessel(kind, vessel));
            return true;
        }

        void FillVessel(WaterKind kind, ResourceType vessel)
        {
            var item = WaterVessels.Fill(vessel, WaterItem(kind));
            if (!supplies.TrySpend(new[] { new ResourceCost(vessel, 1) }, null)) return;
            if (supplies.Add(item, 1) > 0)
            {
                camp.Notify("+" + ResourceTypeNames.Korean(item) + " 1");
                return;
            }
            supplies.Add(vessel, 1);
            camp.Notify("가방이 가득 찼어요");
        }

        void DrinkByHand(WaterKind kind)
        {
            var item = WaterItem(kind);
            if (Food.Thirst(item) > 0 && Vitals.Quenched)
            {
                camp.Notify("목이 마르지 않아요");
                return;
            }
            if (playerMotion == null || !playerMotion.Has(SurvivorMotion.Activity.Drink))
            {
                Consume(item, HandSip, "손으로 " + ResourceTypeNames.Korean(item) + "을 떠 마셨어요");
                return;
            }
            // 연못 안(물속)에 서 있으면 엎드리지 않고 선 채로 손으로 떠 마신다(엎드리면 물속에 머리를 박음).
            if (StandingInWater() && playerMotion.Has(SurvivorMotion.Activity.DrinkScoop))
            {
                PlayOnce(SurvivorMotion.Activity.DrinkScoop, () => Sip(item));
                return;
            }
            // 물가에 엎드렸을 때 땅을 짚은 두 손이 물가 끝에 오는 자리로 걸어가 물 쪽을 본 다음 마신다. 물가를 못 찾으면 그 자리에서.
            if (waterMap != null && waterMap.TryFindShore(_player.position, ShoreSearch, out var edge, out var toWater))
            {
                var hands = SurvivorMotion.DrinkHands;
                var facing = Quaternion.LookRotation(toWater);
                var at = edge + toWater * HandsOverEdge;
                GoToSpot(at - facing * new Vector3(hands.x, 0, hands.z), toWater, false, () => StartHandDrink(item));
            }
            else StartHandDrink(item);
        }

        // 발밑과 앞뒤·좌우 InWaterProbe(m) 지점 모두 바로 옆이 물이면 물속에 서 있는 것으로 본다.
        // 물가 끝에 서 있으면 뭍 쪽 지점에서 물이 멀어서 false가 된다.
        const float InWaterProbe = .4f;
        static readonly Vector3[] InWaterOffsets = { Vector3.zero, Vector3.forward, Vector3.back, Vector3.left, Vector3.right };

        bool StandingInWater()
        {
            if (waterMap == null) return false;
            foreach (var offset in InWaterOffsets)
                if (!waterMap.TryFindShore(_player.position + offset * InWaterProbe, .15f, out _, out _)) return false;
            return true;
        }

        // 무릎 꿇고 엎드려 마시는 동작을 한 번 튼다. 수분은 입이 물에 닿을 때 오른다(그 전에 그만두면 마시지 않은 것).
        void StartHandDrink(ResourceType item) => PlayOnce(SurvivorMotion.Activity.Drink, () => Sip(item));

        void Sip(ResourceType item)
        {
            Consume(item, HandSip, "손으로 " + ResourceTypeNames.Korean(item) + "을 떠 마셨어요");
        }

        // ---- 한 번 동작 (클립을 한 번 틀고 끝남. 그동안 서 있고, 줍기 말고는 이동 키로 끊는다. IslandField.Leave)

        // 지금 동작 다음에 틀 것(마시고 나서 토하기 등). 하나만 기억한다.
        SurvivorMotion.Activity nextOneShot;
        // 동작을 걸었는데 이 시간 안에 화면에 안 나오면(다른 동작에 막힘) 버린다.
        float oneShotWait;
        const float OneShotWaitLimit = 2f;

        /// <summary>한 번 동작·작업 자리로 걸어가기·불 피우기 중이면 true. 그동안 다른 상호작용(E)을 받지 않는다.</summary>
        bool ActionBusy => oneShot != SurvivorMotion.Activity.None || spotActive || Eating;

        // activity 클립을 한 번 튼다. effect는 손이 물건·입에 닿는 순간 부른다(그 전에 끊으면 부르지 않음).
        // 쉬기·치료·손질·작업·조준 중이거나 클립이 없어 틀 수 없으면 effect만 바로 부른다. face가 있으면 동작하면서 그쪽을 본다.
        void PlayOnce(SurvivorMotion.Activity activity, System.Action effect = null, Vector3? face = null)
        {
            if (playerMotion == null || !playerMotion.Has(activity) || swimming || Health.Fainted
                || Resting || treating || butchering || Picking || aiming || MovementLocked)
            {
                effect?.Invoke();
                return;
            }
            if (oneShot != SurvivorMotion.Activity.None)
            {
                nextOneShot = activity;
                effect?.Invoke();
                return;
            }
            oneShot = activity;
            oneShotEffect = effect;
            oneShotFace = face;
            oneShotShown = false;
            oneShotWait = 0;
        }

        // 클립이 보였다가 끝나면(또는 물에 빠지거나 기절해 끊기면) 동작을 끝내고, 기다리던 다음 동작을 튼다.
        void TickOneShot()
        {
            if (oneShot == SurvivorMotion.Activity.None) return;
            if (playerMotion.Shown == oneShot && !playerMotion.Cutting)
            {
                oneShotShown = true;
                if (playerMotion.MomentReached) GiveOneShotEffect();
            }
            else if (oneShotShown || swimming || Health.Fainted || (oneShotWait += Time.deltaTime) > OneShotWaitLimit)
            {
                // 프레임이 끊겨 닿는 순간을 건너뛰었거나 동작이 끝내 나오지 못했으면 여기서 준다. 물에 빠지거나 기절했으면 못 한 것이다.
                if (swimming || Health.Fainted) oneShotEffect = null;
                GiveOneShotEffect();
                oneShot = SurvivorMotion.Activity.None;
                oneShotFace = null;
                var next = nextOneShot;
                nextOneShot = SurvivorMotion.Activity.None;
                if (next != SurvivorMotion.Activity.None && !swimming && !Health.Fainted) PlayOnce(next);
            }
        }

        // 클립의 손이 target에 닿는 자리로 걸어가 toTarget 쪽을 본 다음 arrived를 부른다.
        void ActAt(Vector3 target, Vector3 toTarget, SurvivorMotion.Activity activity, System.Action arrived)
        {
            toTarget.y = 0;
            if (toTarget.sqrMagnitude < 1e-4f) toTarget = _player.forward;
            toTarget.Normalize();
            var reach = SurvivorMotion.TryReach(activity, out var r) ? r : DefaultReach;
            var facing = Quaternion.LookRotation(toTarget);
            GoToSpot(target - facing * new Vector3(reach.x, 0, reach.z), toTarget, false, arrived);
        }

        // 정해 둔 값이 없는 동작에서 손이 닿는 곳(모델 기준).
        static readonly Vector3 DefaultReach = new Vector3(.15f, .3f, .55f);
        // 모닥불 일을 할 때 손을 불 가운데서 이만큼(m) 앞(몸 쪽)에 둔다(불 속에 손을 넣지 않게).
        const float FireHandGap = .3f;
        // 불을 피울 때는 손을 돌 테두리(반지름 .87m) 바로 바깥에 둔다. 비비는 장작(KindlingProps)이 다 피운 순간 생기는 모닥불과 겹치지 않게.
        const float KindlingGap = 1.05f;

        // 모닥불 앞으로 걸어가 쪼그려 앉아 activity를 한다(장작 넣기·꼬치에 올리기·꺼내기). effect는 손이 불에 닿는 순간 부른다.
        void ActAtFire(Camp fire, SurvivorMotion.Activity activity, System.Action effect)
        {
            if (playerMotion == null || !playerMotion.Has(activity))
            {
                effect?.Invoke();
                return;
            }
            var toFire = fire.Fire - _player.position;
            toFire.y = 0;
            var dir = toFire.sqrMagnitude > 1e-4f ? toFire.normalized : _player.forward;
            ActAt(fire.Fire - dir * FireHandGap, dir, activity, () => PlayOnce(activity, () =>
            {
                // 걸어가 앉는 사이 불이 치워졌을 수 있다.
                if (!fire.Retired) effect?.Invoke();
            }));
        }

        void AddCamp(Camp fire)
        {
            camps.Add(fire);
            fire.Station.Used += use => OnStationUsed(fire, use);
            fire.Ground = at => GroundAt(at, out var land) ? land : (Vector3?)null;
        }

        // 모닥불 창에서 넣거나 꺼냈다(효과는 창이 이미 줬다). 창을 연 동안 이미 불 앞에 쪼그려 앉아 있으므로(FaceStation)
        // 걸어가거나 앉는 것 없이 누른 순간 바로 손을 뻗는다. 잇달아 넣으면 그때마다 다시 뻗는다(12-23 사용자).
        void OnStationUsed(Camp fire, ProcessStation.Use use)
        {
            if (swimming || Health.Fainted || Picking || butchering || treating || aiming || MovementLocked || Stunned || Resting || Climbing || Airborne) return;
            var activity = use == ProcessStation.Use.Fuel ? SurvivorMotion.Activity.AddWood
                : use == ProcessStation.Use.Take ? SurvivorMotion.Activity.CookTake : SurvivorMotion.Activity.CookPut;
            if (oneShot != SurvivorMotion.Activity.None && playerMotion != null && playerMotion.Shown == oneShot && playerMotion.Replay(activity))
            {
                oneShot = activity;
                return;
            }
            if (ActionBusy) return;
            PlayOnce(activity, null, fire.Fire - _player.position);
        }

        // 손에 든 것을 모닥불에 쓸 때 보일 동작: 장작은 넣기, 고기·물은 올리기.
        static SurvivorMotion.Activity FireActivity(ResourceType held) =>
            FireSource.IsFuel(held) ? SurvivorMotion.Activity.AddWood : SurvivorMotion.Activity.CookPut;

        // ---- 모닥불 세트 설치 = 나무 비벼 불 피우기 (FacilityPlacement → CampfireBuilder)

        /// <summary>모닥불 세트를 설치하는 시간(초, 임시값). 이 동안 나무를 비비고, 다 비비면 그 자리에 불 붙은 모닥불이 생긴다.</summary>
        internal const float KindlingSeconds = 6f;

        // 설치를 시작했다: 놓은 자리 앞에 쪼그려 앉는 자리로 걸어가 나무를 비빈다(설치가 끊기면 같이 멈춤).
        internal void BeginKindling(Vector3 at)
        {
            kindling = true;
            if (playerMotion == null || !playerMotion.Has(SurvivorMotion.Activity.FireStick)) return;
            var toFire = at - _player.position;
            toFire.y = 0;
            var dir = toFire.sqrMagnitude > 1e-4f ? toFire.normalized : _player.forward;
            var reach = SurvivorMotion.TryReach(SurvivorMotion.Activity.FireStick, out var r) ? r : DefaultReach;
            var facing = Quaternion.LookRotation(dir);
            GoToSpot(at - dir * KindlingGap - facing * new Vector3(reach.x, 0, reach.z), dir, true, null);
        }

        internal void EndKindling()
        {
            kindling = false;
            kindledFrame = Time.frameCount;
        }

        // 이 PC에서 나무 비비기를 마친 프레임. 그 프레임에 생긴 모닥불만 내가 피운 것(다른 사람이 피운 불이 동기화로 생기면 몸을 빼거나 알리지 않음).
        int kindledFrame = -1;

        // ---- 덤불 열매 (12-10 맨손 좌클릭, 12-11부터 E로 열매 송이를 가리켜 딴다)

        // 한 번 딸 때 열매 수, 독 열매가 섞일 확률(임시값).
        const int BerryMin = 1, BerryMax = 2;
        const float PoisonBerryChance = .25f;
        // 덤불 가장자리에서 이만큼(m) 안이면 딸 수 있다.
        // 12-10: 덤불 크기를 모델에서 재면서 넉넉하게 늘림(덤불 바로 앞인데 안 되던 문제).
        const float BushReach = 2f;
        BerryBushes bushes;
        int nearBush = -1;
        // E가 향한 덤불(가리키거나 마주 봄). 없으면 -1.
        int aimedBush = -1;
        // 기획 수치표에 없는 값이라 인스펙터에 둔다. 60%일 때 섬마다 열매 덤불이 5천 개가 넘어 20%로 줄였다(12-21 사용자).
        [Header("덤불 열매")]
        [Tooltip("열매가 열리는 덤불 비율(0~1). 어느 덤불인지는 덤불 위치로 정해서 멀티에서도 모두 같다.")]
        [SerializeField, Range(0f, 1f)] float _berryFruitChance = .2f;

        BerryBushes NewBushes() => new BerryBushes(_berryFruitChance);

        bool BareHanded => HeldType == null;

        void PickBerries(int bush)
        {
            var center = bushes.Center(bush);
            var toBush = center - _player.position;
            toBush.y = 0;
            var dir = toBush.sqrMagnitude > 1e-4f ? toBush.normalized : _player.forward;
            bushes.Pick(bush);
            MaybeClearBush(bushes.KeyOf(bush));
            var type = Random.value < PoisonBerryChance ? ResourceType.PoisonBerry : ResourceType.Berry;
            DropFromBush(type, Random.Range(BerryMin, BerryMax + 1), dir);
        }

        // 덤불 쪽을 보며 선 자리에서 바로 손을 뻗는다(12-23 사용자: 가장자리로 걸어가지 않음). effect는 손이 닿는 순간 부른다.
        void ReachIntoBush(int bush, System.Action effect) =>
            PlayOnce(SurvivorMotion.Activity.PickBerry, effect, bushes.Center(bush) - _player.position);

        string BushHint(int bush)
        {
            if (bushAim == BushAim.Berries) return "[E] 열매 따기";
            if (bushes.CanStrip(bush)) return "[E] 가지 꺾기";
            return "가지를 다 꺾은 덤불이에요";
        }

        // ---- 덤불 가지·풀 꺾기 (12-10, 12-11부터 E): 덤불을 가리키고 E를 누르면 덤불 가지와 풀잎을 얻는다(줄의 재료).
        // 열매가 열린 덤불은 열매 따기가 먼저고(열매에 아웃라인), 열매가 없거나 딴 덤불에서 가지·풀을 꺾는다. 화면 가운데(조준점)가 덤불을 가리켜야 한다.

        enum BushAim { None, Branches, Berries }
        BushAim bushAim;
        // 조준점에서 덤불을 찾는 거리(m, 어깨 너머 시점의 조준 기준점에서).
        const float BushAimRange = 8;
        // 한 번 꺾을 때 얻는 덤불 가지, 풀잎 수(임시값).
        const int TwigMin = 1, TwigMax = 2, GrassMin = 1, GrassMax = 2;

        // E가 향한 덤불(BerryBushes.FindAimed로 고름)에서 할 일. 열매가 열린 덤불은 열매 따기가 먼저다(12-11). 열매가 없거나 딴 뒤에야 가지·풀을 꺾는다.
        BushAim AimAtBush(int bush) => bushes.Ready(bush) ? BushAim.Berries : BushAim.Branches;

        // 가리킨 덤불(꺾을 수 있을 때)·열매에 흰 아웃라인을 그린다. 다른 일을 하는 중이면 끈다.
        void HighlightBush()
        {
            if (bushes == null) return;
            bool show = nearBush >= 0 && bushOffer.Wins && !ActionBusy && !SpearAimView && !PlayerFocus.CursorWanted
                && (bushAim == BushAim.Berries || bushAim == BushAim.Branches && bushes.CanStrip(nearBush));
            bushes.Highlight(show ? nearBush : -1, bushAim == BushAim.Berries);
        }

        // ---- E 대상 아웃라인 (12-11): 지금 E가 향하는 것 하나에 흰 테두리.
        // E 대상이 아니어도 돌칼로 손질할 짐승은 손질할 수 있으므로, 다른 테두리가 없으면 거기에 그린다.
        readonly OutlineMarker bodyOutline = new OutlineMarker();

        void HighlightBody()
        {
            bool free = !Picking && !butchering && !ActionBusy && !aiming && !SpearAimView && !PlayerFocus.CursorWanted && !PlayerFocus.InteractTaken;
            GameObject target = null;
            if (free)
            {
                if (nearBed != null && bedOffer.Wins) target = WithRenderers(nearBed.transform);
                else if (nearLadder != null && ladderOffer.Wins) target = nearLadder.gameObject;
                else if (gearOffer.Wins && nearSpear != null && nearSpear.body) target = nearSpear.body.gameObject;
                else if (gearOffer.Wins && nearArrow != null && nearArrow.body) target = nearArrow.body.gameObject;
                else if (bodyOffer.Wins) target = BodyObject(nearby != null ? nearby : nearbyRat != null ? nearbyRat : (object)nearbyCritter);
                if (target == null) target = BodyObject(carcass);
            }
            if (target == null && free && nearTorch != null) target = nearTorch.Body;
            bodyOutline.Set(target);
        }

        // 상호작용 표시(LieSpot 등)가 모델 없는 자식에 붙어 있으면 모델이 있는 부모까지 올라간다(두 단계까지).
        static GameObject WithRenderers(Transform t)
        {
            for (int i = 0; i < 3 && t != null; i++, t = t.parent)
                if (t.GetComponentInChildren<Renderer>() != null) return t.gameObject;
            return null;
        }

        // 짐승의 보이는 몸(래그돌도 같은 몸의 뼈를 움직인다). 없으면 null.
        static GameObject BodyObject(object body)
        {
            Transform t = body is Hare h ? h.body : body is FieldRat r ? r.Body : body is FieldBoar b ? b.Body : body is FieldWolf w ? w.Body
                : body is FieldDeer d ? d.Body : body is FieldWolfPup pp ? pp.Body : body is TreeCritters.Critter c ? c.root : null;
            return t != null ? t.gameObject : null;
        }

        void StripBush(int bush)
        {
            var key = bushes.KeyOf(bush);
            ReachIntoBush(bush, () =>
            {
                // 손을 뻗는 사이 다른 사람이 먼저 꺾었을 수 있어 다시 본다.
                int now = bushes.IndexOf(key);
                if (now < 0 || !bushes.CanStrip(now)) return;
                var dir = bushes.Center(now) - _player.position;
                dir.y = 0;
                dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : _player.forward;
                bushes.Strip(now);
                // 멀티: 잔가지·풀잎이 가방에 들어오기 전에 방장에게 알린다.
                if (wildlifeRole != WildlifeRole.Solo) BushStripped?.Invoke(key, bushes.StripsOf(key));
                bushes.ShowStrips(key);
                MaybeClearBush(key);
                DropFromBush(ResourceType.Twig, Random.Range(TwigMin, TwigMax + 1), dir);
                DropFromBush(ResourceType.Herb, Random.Range(GrassMin, GrassMax + 1), dir);
            });
        }

        // 꺾은 가지·풀잎과 딴 열매를 덤불과 몸 사이에 하나씩 떨어뜨린다(12-22 사용자: 나무·돌처럼 바닥에 나와 자동으로 줍게).
        // 가방이 가득 차면 바닥에 남는다. 덤불에 묻히지 않게 몸 쪽으로 튄다.
        void DropFromBush(ResourceType type, int count, Vector3 toBush)
        {
            for (int i = 0; i < count; i++)
            {
                var side = Quaternion.Euler(0, Random.Range(-60f, 60f), 0) * -toBush;
                var at = _player.position + toBush * .4f + Vector3.up * .9f;
                if (!GroundDrops.TryDrop(type, at, side * Random.Range(.4f, 1f) + Vector3.up * Random.Range(1.5f, 2.5f))) supplies.Add(type, 1);
            }
        }

        // 쓰러진 짐승 밑을 삽으로 팠으면 얼려 둔 몸을 깨워 구덩이로 떨어지게 한다(12-11). 판 자리는 모든 PC가 같아서 PC마다 따로 해도 된다.
        // 흙으로 덮은 몸은 사라진다(12-22 사용자, BuryBodies).
        int seenDigs = -1;

        void UnsettleDugBodies()
        {
            var digs = TerrainDig.Current?.Digs;
            int count = digs?.Count ?? 0;
            if (seenDigs < 0 || count < seenDigs) seenDigs = count;
            if (count == seenDigs) return;
            bool filled = false;
            for (int d = seenDigs; d < count; d++)
            {
                var at = new Vector3(digs[d].x, 0f, digs[d].y);
                if (digs[d].Fill)
                {
                    filled = true;
                    BuryBodies(at);
                }
                SettleAnimals(at);
                // 쌓은 흙 가장자리에 걸린 몸도 깨워서 올라온 땅에 맞춰 다시 눕게 한다.
                foreach (var a in boars) if (a.Lying && DugUnder(a.Center, at)) a.Unsettle();
                foreach (var a in deer) if (a.Lying && DugUnder(a.Center, at)) a.Unsettle();
                foreach (var a in pups) if (a.Lying && DugUnder(a.Center, at)) a.Unsettle();
                foreach (var a in rats) if (a.Lying && DugUnder(a.Center, at)) a.Unsettle();
                foreach (var a in wolves) if (a.Lying && DugUnder(a.Center, at)) a.Unsettle();
                critters?.UnsettleBirds(middle => DugUnder(middle, at));
            }
            seenDigs = count;
            // 옆에 흙이 쌓여 발이 묻혔으면 그 위로 올라선다(12-22). 내 몸만 옮기고, 다른 사람 몸은 그 사람 PC가 옮긴다.
            if (filled && !Climbing && ridingRaft == null && TerrainDig.TryBuried(_player.position, out float surface))
                TeleportPlayer(new Vector3(_player.position.x, surface + .02f, _player.position.z));
        }

        // 살아 있는 짐승은 걸을 때만 땅 높이를 다시 재서, 서 있던 자리가 솟으면 흙에 묻힌 채 막혔다. 땅이 바뀌면 바로 새 땅 위에 세운다(12-22 사용자).
        // 참가자 화면의 짐승은 방장 위치를 따라오므로 건드리지 않는다.
        void SettleAnimals(Vector3 at)
        {
            if (RemoteWildlife) return;
            foreach (var h in hares)
            {
                if (h.state == HareState.Dead || h.perched) continue;
                if (h.state != HareState.Leap) SettleAnimal(h.body, at);
                else if (InChangedGround(h.leapTo, at) && FootAt(h.leapTo, h.leapTo.y, out var land)) h.leapTo.y = h.touchdownY = land.y;
            }
            foreach (var r in rats) if (!r.Dead) SettleAnimal(r.Body, at);
            foreach (var b in boars) if (!b.Dead) SettleAnimal(b.Body, at);
            foreach (var w in wolves) if (!w.Dead) SettleAnimal(w.Body, at);
            foreach (var d in deer) if (!d.Dead) SettleAnimal(d.Body, at);
            foreach (var p in pups) if (!p.Dead) SettleAnimal(p.Body, at);
        }

        void SettleAnimal(Transform animal, Vector3 at)
        {
            var p = animal.position;
            if (!InChangedGround(p, at) || StandsOnDeck(p) || !GroundAt(p, out var ground)) return;
            // 땅보다 한참 위면 뛰어오른 중(우두머리 덮치기)이라 내리지 않는다.
            if (p.y - ground.y > 1.5f) return;
            // 걸을 때와 같은 높이로 세운다. 다시 걷기 시작할 때 튀지 않게.
            var up = Vector3.up;
            DugContour(ref ground, ref up, animal.forward);
            animal.position = ground;
        }

        static bool InChangedGround(Vector3 p, Vector3 at)
        {
            float dx = p.x - at.x, dz = p.z - at.z;
            return dx * dx + dz * dz < TerrainDig.ChangeReach * TerrainDig.ChangeReach;
        }

        readonly List<object> buried = new List<object>();

        // 쌓은 흙에 덮인 쓰러진 짐승을 없앤다. 방장이 정하고(AnimalRemoved) 참가자는 따른다.
        // 참가자가 직접 없애는 것은 방장에게 이미 없는 것뿐이다: 내가 가져와 손질하던 몸과, PC마다 따로 사는 다람쥐·새·게.
        void BuryBodies(Vector3 at)
        {
            buried.Clear();
            foreach (var h in hares) if (h.state == HareState.Dead && h != picked && Buried(h.ragdoll.Center, at)) buried.Add(h);
            foreach (var r in rats) if (r.Lying && r != pickedRat && Buried(r.Center, at)) buried.Add(r);
            foreach (var b in boars) if (b.Lying && Buried(b.Center, at)) buried.Add(b);
            foreach (var w in wolves) if (w.Lying && Buried(w.Center, at)) buried.Add(w);
            foreach (var d in deer) if (d.Lying && Buried(d.Center, at)) buried.Add(d);
            foreach (var p in pups) if (p.Lying && Buried(p.Center, at)) buried.Add(p);
            critters?.CollectDead(buried, point => Buried(point, at));
            foreach (var body in buried)
            {
                if (body == pickedCritter) continue;
                long id = IdOf(body);
                if (!RemoteWildlife || id == 0 || ownedIds.Contains(id)) RemoveCarcass(body);
            }
            buried.Clear();
            packCritters?.RemoveDeadCrabs(point => Buried(point, at));
        }

        // 몸 가운데가 쌓은 원 가까이(+.5m)에 있거나, 그 밖이라도 비탈에 가운데까지 묻혔으면 덮인 것으로 본다.
        static bool Buried(Vector3 body, Vector3 fill)
        {
            if (!InChangedGround(body, fill) || TerrainDig.Current == null) return false;
            float surface = TerrainDig.Current.SurfaceAt(body);
            if (body.y > surface + 1.5f) return false;
            float dx = body.x - fill.x, dz = body.z - fill.z, reach = TerrainDig.Radius + .5f;
            return body.y < surface || dx * dx + dz * dz < reach * reach;
        }

        // 몸 가운데가 땅이 바뀌는 범위 안이면 밑을 판 것으로 본다.
        static bool DugUnder(Vector3 body, Vector3 dig)
        {
            float dx = body.x - dig.x, dz = body.z - dig.z, reach = TerrainDig.ChangeReach;
            return dx * dx + dz * dz < reach * reach;
        }

        // 열매도 없고 가지·잎도 다 꺾었으면 덤불이 사라진다(12-11). 손이 닿은 순간에 보고, 멀티면 방장을 거쳐 모두에게 알린다.
        void MaybeClearBush(Vector3Int key)
        {
            int bush = bushes.IndexOf(key);
            if (!bushes.ShouldClear(bush)) return;
            bushes.ClearKey(key, BerryBushes.ClearSeconds);
            camp.Notify("덤불을 다 따서 사라졌어요");
            if (wildlifeRole != WildlifeRole.Solo) BushCleared?.Invoke(key, BerryBushes.ClearSeconds);
        }

        // 맨손으로 덤불 곁에 서면 화면 가운데에 작은 점을 띄운다(열매를 가리키면 빨갛게).
        void DrawBushDot()
        {
            if (nearBush < 0 || SpearAimView || !bushOffer.Wins && !NothingToUse) return;
            float unit = Mathf.Max(1, Screen.height / 720f), size = 4 * unit;
            var c = new Vector2(Screen.width * .5f, Screen.height * .5f);
            var color = bushAim == BushAim.Berries ? new Color(1, .35f, .35f, 1) : new Color(1, 1, 1, bushAim == BushAim.Branches ? 1 : .55f);
            Mark(new Rect(c.x - size / 2, c.y - size / 2, size, size), color, unit);
        }

        // ---- 작업 자리: 나무 앞·물가처럼 클립이 물체에 닿아야 하는 동작은 먼저 그 자리로 걸어가 그쪽을 본다.
        // 자리는 클립마다 정해 둔 손 위치(SurvivorMotion.ChopPoint·DrinkHands·TryReach)로 정한다. 클립을 바꾸면 그 값도 고친다.
        // 위치를 옮기는 것뿐이라 로컬 멀티에서는 NetworkSurvivor가 위치를 보내 다른 사람 화면에서도 같은 자리에서 한다.

        // 걸어가는 빠르기(m/s)·도는 빠르기(도/초), 이 시간이 지나면 다 못 가도 그 자리에서 시작(초), 이보다 멀면 계산이 어긋난 것으로 보고 제자리.
        const float SpotSpeed = 1.6f, SpotTurn = 540f, SpotLimit = 1.5f, SpotTooFar = 2.5f;
        // 물가 찾는 거리(m), 두 손을 물가 끝에서 물 쪽으로 이만큼 둔다(m, 음수면 뭍 쪽).
        const float ShoreSearch = 2.5f, HandsOverEdge = 0f;
        // 그릇을 뜰 때 오른손을 물가 끝에서 물 쪽으로 이만큼(m) 내민다(그릇이 물에 잠기게).
        const float BowlOverEdge = .1f;
        // 줄기를 못 찾을 때의 줄기 반지름(m), 줄기 표면에서 서는 거리 범위(m).
        const float DefaultTrunkRadius = .25f, ChopGapMin = .6f, ChopGapMax = 1.3f;
        // 줄기 표면이 밑동에서 이만큼(m) 안에 있어야 그 나무로 본다(기운 야자수 포함).
        const float TrunkSearch = 1.5f;

        // 나무를 베는 동안 유지할 몸 방향. 줄기 한가운데가 아니라 "찍는 도끼날"이 줄기를 향하도록 돌린 방향이다.
        Quaternion chopFacing = Quaternion.identity;
        bool spotActive, spotNeedsLock;
        Vector3 spotAt;
        Quaternion spotFacing;
        float spotTime;
        System.Action spotArrived;

        /// <summary>작업 자리로 걸어가는 중이면 true(그동안 작업 동작 클립은 틀지 않고 걷는다).</summary>
        internal bool GoingToSpot => spotActive;

        // needsLock이면 작업(MovementLocked)이 끝나는 순간 가던 것을 멈춘다(나무 베기를 그만둠).
        void GoToSpot(Vector3 at, Vector3 facing, bool needsLock, System.Action arrived)
        {
            facing.y = 0;
            if (facing.sqrMagnitude < 1e-4f) facing = _player.forward;
            var gap = at - _player.position;
            gap.y = 0;
            spotAt = gap.magnitude > SpotTooFar ? _player.position : at;
            spotFacing = Quaternion.LookRotation(facing.normalized);
            spotTime = 0;
            spotNeedsLock = needsLock;
            spotArrived = arrived;
            spotActive = true;
        }

        void CancelSpot()
        {
            spotActive = false;
            spotArrived = null;
        }

        // 작업 자리로 한 걸음. 걸었으면 true(걷기 클립). 다 오면(막혀서 못 가도, 오래 걸려도) arrived를 부른다.
        bool StepToSpot(float dt)
        {
            if (!spotActive) return false;
            if (Health.Fainted || swimming || Stunned || spotNeedsLock && !MovementLocked)
            {
                CancelSpot();
                return false;
            }
            spotTime += dt;
            _player.rotation = Quaternion.RotateTowards(_player.rotation, spotFacing, dt * SpotTurn);
            var gap = spotAt - _player.position;
            gap.y = 0;
            float left = gap.magnitude, step = Mathf.Min(left, SpotSpeed * dt);
            bool moved = left > .02f && MovePlayer(gap / left * step) > step * .5f;
            bool turned = Quaternion.Angle(_player.rotation, spotFacing) < 2;
            if (turned && !moved || spotTime > SpotLimit)
            {
                spotActive = false;
                var arrived = spotArrived;
                spotArrived = null;
                arrived?.Invoke();
            }
            return moved;
        }

        /// <summary>나무 베기를 시작할 때(HuntingWorker): 찍는 순간 도끼날이 줄기 표면에 닿는 자리로 걸어가 그 방향으로 돈다.</summary>
        internal void WalkToChop(Vector3 tree) => WalkToStrike(tree, SurvivorMotion.ChopPoint, true);

        /// <summary>도구가 닿는 곳(point, 몸 기준)이 대상에 오는 자리로 걸어간다. trunk면 대상 앞의 줄기 표면을 찾아 거기에 맞춘다.</summary>
        internal void WalkToStrike(Vector3 target, Vector3 point, bool trunk = false)
        {
            AimWork(target, trunk ? ChopTargetHeight : point.y, new Vector2(point.x, point.z).magnitude);
            var dir = target - _player.position;
            dir.y = 0;
            if (dir.sqrMagnitude < 1e-4f)
            {
                chopFacing = _player.rotation;
                return;
            }
            dir.Normalize();
            // 도끼질 클립은 몸 정면이 아니라 왼쪽 앞을 찍는다. 줄기를 똑바로 보면 도끼가 허공을 찍으므로,
            // 찍는 곳(ChopPoint)이 줄기 쪽에 오도록 몸을 그 각도만큼 반대로(오른쪽으로) 돌린다.
            float aside = Mathf.Atan2(point.x, point.z) * Mathf.Rad2Deg;
            var facing = Quaternion.Euler(0, -aside, 0) * dir;
            chopFacing = Quaternion.LookRotation(facing);
            // 날 끝이 줄기 표면에 닿도록 줄기에서 (날 끝까지 거리)만큼 떨어진 자리로 옮긴다. 너무 멀면 GoToSpot이 제자리에서 돌기만 한다.
            var surface = trunk ? TrunkSurface(target, dir, point.y) : target;
            float reach = Mathf.Clamp(new Vector2(point.x, point.z).magnitude, ChopGapMin, ChopGapMax);
            GoToSpot(surface - dir * reach, facing, true, null);
        }

        Quaternion ChopFacing() => chopFacing;

        // 손 높이에서 나무 쪽으로 쏴서 줄기 표면을 찾는다(기운 야자수도 그 높이의 줄기를 맞춘다). 못 찾으면 밑동에서 반지름만큼 앞.
        // 땅(위를 보는 면)과 내 몸은 건너뛰고, 밑동에서 너무 먼 것(옆 나무·바위)도 건너뛴다.
        Vector3 TrunkSurface(Vector3 tree, Vector3 dir, float height)
        {
            var from = _player.position + Vector3.up * height;
            var to = new Vector3(tree.x, from.y, tree.z);
            float distance = Vector3.Distance(from, to);
            var fallback = tree - dir * DefaultTrunkRadius;
            fallback.y = _player.position.y;
            if (distance < 1e-3f) return fallback;
            var hits = Physics.RaycastAll(from, (to - from) / distance, distance + 1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                if (hit.transform.IsChildOf(_player) || hit.normal.y > .6f) continue;
                var flat = hit.point - tree;
                flat.y = 0;
                if (flat.sqrMagnitude > TrunkSearch * TrunkSearch) continue;
                return new Vector3(hit.point.x, _player.position.y, hit.point.z);
            }
            return fallback;
        }
        // ---- 휴식 (Z: 앉기 ↔ 일어나기, 이동 키로도 일어남. 통합기획서 9-1 조작. 눕기는 침대에서 E, IslandField.Bed)

        void UpdateRest()
        {
            if (swimming)
            {
                rest = RestPose.None;
                return;
            }
            // 맞거나, 밀려나거나, 다른 일에 묶이거나, 경직·기절하면 일어난다.
            if (Resting && (Health.Hits != restHits || Stunned || MovementLocked || Health.Fainted
                || (HuntInput.MovePressed && !PlayerFocus.CursorNeeded)))
            {
                rest = RestPose.None;
                return;
            }
            // 건설 모드·시설 놓기·창이 열려 커서가 필요할 때는 쉬지 않는다.
            if (!HuntInput.RestPressed || PlayerFocus.CursorWanted || allyHeld) return;
            if (Resting)
            {
                // 12/8: Z는 앉기 전용(앉기 ↔ 일어나기). 눕기(RestPose.Lie)는 침대(LieSpot)에서 E로 한다(IslandField.Bed). 누운 채 Z면 침대 위에서 일어난다.
                rest = RestPose.None;
                return;
            }
            if (Health.Fainted || Picking || butchering || treating || MovementLocked || Stunned || Airborne || Climbing) return;
            if (aiming) SetAiming(false);
            rest = RestPose.Sit;
            restHits = Health.Hits;
            seatYaw = _player.eulerAngles.y;
        }

        // ---- 횃불 (퀵슬롯 아이템)

        // 퀵슬롯에서 횃불 칸을 들면 불이 붙고, 다른 칸으로 바꾸면 꺼진다. 남은 시간은 그 칸의 내구도(초)라 꺼 둔 동안은 줄지 않는다.
        // 퀵슬롯이 없는 씬(HuntingTest)에서는 횃불을 쓰지 않는다.
        void UpdateTorch()
        {
            if (torch == null) return;
            bool deep = swimming || wadeDepth > TorchDouseDepth;
            // 든 횃불을 물에 담그면 꺼져서 못 쓰게 된다(타다 만 것까지 잃고 가방에서 1개 빠짐). 밤에 연못으로 도망치면 어둠과 추위를 함께 감수한다.
            // 수영하려고 바다에 들어갈 때도 같다(예전에는 넣어 두기만 해서 남은 시간이 그대로였다).
            if (deep && torch.Held)
            {
                heldWear?.TryTake(ResourceType.Torch, Mathf.RoundToInt(torch.Left), out _);
                torch.Lose();
                int left = supplies != null ? supplies.Get(ResourceType.Torch) : 0;
                camp.Notify(left > 0 ? "횃불이 물에 젖어 꺼졌어요 (남은 횃불 " + left + ")" : "횃불이 물에 젖어 꺼졌어요");
            }
            bool want = heldItem != null && supplies != null && heldItem.TryGetHeld(out var held) && held == ResourceType.Torch
                && !deep && !Health.Fainted;
            int seconds = want && heldWear != null ? heldWear.HeldDurability(ResourceType.Torch) : 0;
            want = seconds > 0;
            if (want && torch.Held) torch.SetLeft(seconds);
            if (want && !torch.Held)
            {
                torch.Light(seconds);
                // 왼손으로 불을 붙여 오른손에 드는 동작. 횃불은 오른손(RightFist)에 붙어 있다.
                if (torch.Lit) StartUpperAct(SurvivorMotion.Activity.LightTorch);
            }
            else if (!want && torch.Held) torch.Stow();
            PlayerFocus.TorchHeld = torch.Held;
            // 든 동안 오른팔을 횃불 든 자세로 올린다(SurvivorMotion의 팔 레이어).
            if (playerMotion != null) playerMotion.TorchArm = torch.Held ? 1 : 0;
        }

        // 폭풍우에 든 횃불이 꺼져 갈 때와 꺼졌을 때 한 번씩 알린다.
        void TellTorchStorm()
        {
            if (torch == null || !torch.Held)
            {
                torchGuttering = torchOut = false;
                return;
            }
            bool gutters = torch.Guttering, dark = !torch.Lit;
            if (gutters && !torchGuttering) camp.Notify("폭풍우에 횃불이 꺼지려고 해요");
            if (dark && !torchOut) camp.Notify("횃불이 폭풍우에 꺼졌어요. 쉼터 안에 들어가면 다시 켜져요");
            torchGuttering = gutters;
            torchOut = dark;
        }

        // ---- 모닥불 여러 개

        // 손 닿는 곳의 모닥불(가장 가까운 것).
        Camp NearCamp
        {
            get
            {
                Camp best = null;
                float bestGap = float.MaxValue;
                foreach (var c in camps)
                {
                    if (!c.Near(_player.position)) continue;
                    var gap = c.Fire - _player.position;
                    gap.y = 0;
                    // 불 둘레 돌이 있어 가운데보다 0.8m쯤 앞이 가장자리다.
                    if (!Facing(c.Fire, gap.magnitude - .8f)) continue;
                    if (gap.sqrMagnitude >= bestGap) continue;
                    bestGap = gap.sqrMagnitude;
                    best = c;
                }
                return best;
            }
        }

        // 불 둘레로 들어가는 걸음만 막는다. 이미 안에 있으면(몸 위에 모닥불을 피움) 빠져나가는 걸음은 된다.
        bool CampBlocks(Vector3 from, Vector3 to)
        {
            foreach (var c in camps)
                if (c.Blocks(to) && Across(to, c.Fire) <= Across(from, c.Fire)) return true;
            return false;
        }

        // 기절 뒤 깨어나는 자리. 마지막으로 앉은 모닥불이 있으면 그 곁(12-17, IslandField.Respawn), 없으면 처음 선 자리.
        string WakePlaceName => RespawnFireStands ? "마지막에 앉은 모닥불" : "처음 자리";

        Vector3 WakePoint() => TryRespawnPoint(out var seat) ? seat : TrySafeSpot(spawnPoint, out var open) ? open : GroundAt(spawnPoint, out var ground) ? ground : spawnPoint;

        // 모닥불 세트를 놓을 수 있는 자리인지(기획서 5-3: 평평한 땅, 물 위 제외, 다른 모닥불과 겹치지 않음). 개수 제한은 없다(12-28).
        internal bool CheckCampfireSpot(Vector3 at, Transform person, out Vector3 floor, out string reason)
        {
            floor = at;
            reason = null;
            // 통나무 바닥 위면 그 바닥에 놓는다. 섬 지형만 찾으면 바닥 밑 땅에 묻힌다(12-23).
            bool built = BuiltFloor(at, out var hit);
            if (!built && !LandHit(at, out hit)) reason = "물 위나 땅 밖에는 피울 수 없어요";
            else
            {
                floor = hit.point;
                if (hit.normal.y < .9f) reason = "평평한 곳에 피워야 해요";
                else if (Mathf.Abs(floor.y - person.position.y) > .6f) reason = "서 있는 곳과 높이가 비슷한 곳에 피워야 해요";
                // 몸과는 겹쳐도 된다: 다 피우면 몸을 뒤로 뺀다(StepBackFromFire). 비비러 다가가 겹친다고 설치가 끊기던 문제(12-08).
                else if (built && !BuiltFloorHolds(floor)) reason = "바닥 끝에 걸쳐요 (조금 안쪽에 놓기)";
                else if (WorldWeather.Today == WeatherKind.Storm && WeatherCover.At(floor, Camp.RoofFrom, Camp.WallFrom, person) != CoverKind.Shelter)
                    reason = "폭풍우에는 쉼터(지붕과 벽 3면) 안에서만 피울 수 있어요";
                else if (built ? !OpenOnFloor(floor, person) : !OpenAround(floor)) reason = "다른 물체와 겹쳐요";
                else
                {
                    // 다른 모닥불과는 돌 고리끼리 겹치지만 않으면 된다(예전 60m 거리 제한은 12-08 뺌).
                    foreach (var c in camps)
                    {
                        if (Across(c.Fire, floor) >= CampfireOverlap) continue;
                        reason = "다른 모닥불과 겹쳐요";
                        break;
                    }
                }
            }
            return reason == null;
        }

        const int FireFloorMask = 1 | (1 << GroundLayer) | (1 << ObstacleLayer);
        // 돌 고리 반지름(m).
        const float FireRing = .35f;

        // at 바로 아래가 사람이 지은 바닥(기본 레이어)인지. 1.5m 위에서 쏘아 집 지붕에 먼저 걸리지 않게 한다(작업대와 같음).
        static bool BuiltFloor(Vector3 at, out RaycastHit hit) =>
            Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out hit, 4.5f, FireFloorMask, QueryTriggerInteraction.Ignore) && hit.collider.gameObject.layer == 0;

        // 돌 고리의 네 끝이 모두 같은 높이 바닥에 얹히는지(벽 꼭대기나 바닥 끝에 걸치지 않게).
        static bool BuiltFloorHolds(Vector3 floor)
        {
            for (int turn = 0; turn < 360; turn += 90)
            {
                var side = floor + Quaternion.Euler(0, turn, 0) * Vector3.forward * FireRing;
                if (!Physics.Raycast(side + Vector3.up * .06f, Vector3.down, .16f, FireFloorMask, QueryTriggerInteraction.Ignore)) return false;
            }
            return true;
        }

        // 바닥 위 돌 고리 자리가 비었는지. 땅 위 검사(OpenAround)는 밑의 지형을 기준으로 보아 바닥 자체를 장애물로 여긴다.
        static bool OpenOnFloor(Vector3 floor, Transform person)
        {
            const int mask = FireFloorMask & ~(1 << GroundLayer);
            foreach (var c in Physics.OverlapCapsule(floor + Vector3.up * (FireRing + .06f), floor + Vector3.up * .8f, FireRing, mask, QueryTriggerInteraction.Ignore))
                if (!c.transform.IsChildOf(person) && (c.attachedRigidbody == null || c.attachedRigidbody.isKinematic)) return false;
            return true;
        }

        static float Across(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        // 새 모닥불이 몸과 겹치면 불을 바라본 채 뒤로 걸어 나온다.
        void StepBackFromFire(Vector3 fire)
        {
            var away = _player.position - fire;
            away.y = 0;
            if (away.magnitude >= FireStepBack) return;
            away = away.sqrMagnitude > 1e-4f ? away.normalized : -_player.forward;
            GoToSpot(fire + away * FireStepBack, -away, false, null);
        }

        internal void AddCampfire(Vector3 at)
        {
            // 땅보다 높이 있으면 지은 바닥 위라서 밑 땅의 기울기를 따르지 않는다.
            var normal = LandHit(at, out var hit) && at.y - hit.point.y < .1f ? hit.normal : Vector3.up;
            var fire = new Camp(transform, at, normal, paint, false) { Store = supplies };
            fire.MakeReclaimable(this);
            AddCamp(fire);
            if (kindledFrame != Time.frameCount) return;
            StepBackFromFire(fire.Fire);
            camp.Notify("나무를 비벼 모닥불을 피웠어요 (" + (heldItem == null ? "E로 장작 넣기)" : "나무를 들고 E로 장작 넣기)"));
        }

        /// <summary>
        /// 모닥불을 치운다(회수, 멀티에서 방장이 거절했거나 다른 사람이 회수한 것). 본진 모닥불은 치우지 않는다. 치웠으면 true.
        /// </summary>
        public bool RemoveCampfire(FireSource source)
        {
            if (source == null) return false;
            for (int i = camps.Count - 1; i >= 0; i--)
            {
                var c = camps[i];
                if (c == camp || c.Source != source) continue;
                camps.RemoveAt(i);
                c.Remove();
                return true;
            }
            return false;
        }

        // ---- 들고 좌클릭 (퀵슬롯, HuntingWorker → IHeldItemUse)

        // 지금 퀵슬롯으로 손에 든 것. 맨손이거나 퀵슬롯이 없으면 null.
        ResourceType? HeldType => heldItem != null && heldItem.TryGetHeld(out var type) ? type : (ResourceType?)null;

        bool Holding(ResourceType type) => HeldType == type;

        /// <summary>
        /// 손에 든 type으로 좌클릭해서 지금 할 수 있는 일(치료·씻기·사다리 놓기)이 있으면 true와 안내.
        /// 12-11: 물 뜨기·모닥불에 넣기는 E로 옮겼다(물가·모닥불 E, UseAtFire). 좌클릭은 손에 든 것을 쓰는 동작만 한다.
        /// </summary>
        internal bool CanUseHeld(ResourceType type, out string hint)
        {
            hint = null;
            if (supplies == null || swimming || Health.Fainted || Picking || butchering || treating || aiming || MovementLocked || Stunned || ActionBusy) return false;
            switch (type)
            {
                case ResourceType.Bandage:
                    if (!Vitals.Bleeding || !HasBandage) break;
                    hint = "[좌클릭 길게] 붕대로 상처 감기";
                    return true;
                case ResourceType.Splint:
                    if (!Effects.Fracture || !HasSplint) break;
                    hint = "[좌클릭 길게] 다리에 부목 대기";
                    return true;
                case ResourceType.MedicalSaline:
                case ResourceType.ShellMedicalSaline:
                case ResourceType.BottleMedicalSaline:
                    if (!Vitals.Bleeding || !Vitals.CanWashWound) break;
                    hint = "[좌클릭 길게] 소금물로 상처 씻기";
                    return true;
                case ResourceType.LadderKit:
                    if (!nearLadderSpot.HasValue) break;
                    hint = "[좌클릭] 사다리 놓기";
                    return true;
            }
            return false;
        }

        /// <summary>좌클릭을 누른 순간. 했으면 true. 치료는 좌클릭을 누르고 있는 동안 이어진다(UpdateTreat).</summary>
        internal bool UseHeld(ResourceType type)
        {
            if (!CanUseHeld(type, out _)) return false;
            switch (type)
            {
                case ResourceType.Bandage:
                    StartTreat(false);
                    return true;
                case ResourceType.Splint:
                    StartTreat(false, true);
                    return true;
                case ResourceType.MedicalSaline:
                case ResourceType.ShellMedicalSaline:
                case ResourceType.BottleMedicalSaline:
                    washItem = type;
                    StartTreat(true);
                    return true;
                case ResourceType.LadderKit:
                    return PlaceLadder();
            }
            return false;
        }

        /// <summary>E: 손에 든 것(장작·고기·물)을 모닥불에 넣는다(12-11, 예전엔 들고 좌클릭). 했으면 true.</summary>
        bool UseAtFire(Camp fire, ResourceType type)
        {
            if (supplies == null || swimming || Health.Fainted || Picking || butchering || treating || aiming || MovementLocked || Stunned || ActionBusy) return false;
            if (!fire.CanUseHeld(type, out _)) return false;
            // 불 앞에 쪼그려 앉아 넣거나 올리고, 손이 불에 닿는 순간 가방에서 빠진다.
            ActAtFire(fire, FireActivity(type), () => fire.UseHeld(type));
            return true;
        }

        /// <summary>가방 창 메뉴에서 바로 쓰기. 치료는 손을 떼도 끝까지 하고, 나머지는 든 채 좌클릭과 같다.</summary>
        internal bool UseFromBag(ResourceType type)
        {
            if (!UseHeld(type)) return false;
            if (treating) treatFromBag = true;
            return true;
        }

        void StartTreat(bool byWash, bool splint = false)
        {
            treatSplint = splint;
            treating = true;
            treatByWash = byWash;
            treatFromBag = false;
            treatTime = 0;
        }

        // ---- 다른 기능과 이어 쓰는 부분 (HuntingWorker, WildlifeSpawner)

        /// <summary>건설·나무 베기·줍기 동작 중이면 true. 그동안 생존자는 걷지도 조준하지도 않는다.</summary>
        internal bool MovementLocked { get; set; }


        /// <summary>조준 중이면 true. 그동안 좌클릭은 활 쏘기라 채집하지 않는다.</summary>
        internal bool Aiming => aiming;

        /// <summary>사냥감을 줍거나 손질하거나 사다리에 매달린 중이면 true. 그동안 채집·건설·창 열기를 하지 않는다.</summary>
        internal bool HandsBusy => Picking || butchering || Climbing;

        internal Vector3 PlayerPosition => _player.position;

        // ---- 인벤토리 창(InventoryWindow)에 보여 줄 것: 손질해서 얻은 것과 허리에 매단 짐승

        int IInventorySection.Order => 10;
        string IInventorySection.Title => "식량 · 사냥감";

        void IInventorySection.Fill(List<InventoryLine> lines)
        {
            if (camp == null) return;
            // 가방이 있으면 고기·가죽은 가방 칸에 보인다.
            if (supplies == null)
            foreach (Camp.Item item in System.Enum.GetValues(typeof(Camp.Item)))
                if (camp.Count(item) > 0) lines.Add(new InventoryLine(Camp.Name(item), camp.Count(item)));
            if (carried.Count > 0) lines.Add(new InventoryLine("허리: 토끼", carried.Count + "/" + Belt.Capacity));
            if (carriedRats.Count > 0) lines.Add(new InventoryLine("허리: 쥐", carriedRats.Count + "/" + RatCapacity));
            int birds = 0, chickens = 0;
            foreach (var c in carriedCritters)
                if (c.chicken) chickens++;
                else if (c.bird) birds++;
            int squirrels = carriedCritters.Count - birds - chickens;
            if (squirrels > 0) lines.Add(new InventoryLine("허리: 다람쥐", squirrels));
            if (chickens > 0) lines.Add(new InventoryLine("허리: 닭", chickens));
            if (birds > 0) lines.Add(new InventoryLine("허리: 새", birds));
        }

        /// <summary>살아 있는 토끼·쥐 수 (평면 거리 radius 안).</summary>
        internal void CountLiving(Vector3 around, float radius, out int rabbitCount, out int ratTotal)
        {
            rabbitCount = ratTotal = 0;
            float r2 = radius * radius;
            foreach (var h in hares)
                if (h.state != HareState.Dead && h.tame == null && FlatGap(h.body.position, around) < r2) rabbitCount++;
            foreach (var r in rats)
                if (!r.Dead && FlatGap(r.Body.position, around) < r2) ratTotal++;
        }

        /// <summary>살아 있는 토끼·쥐가 point에서 radius 안에 있으면 true.</summary>
        internal bool LivingAnimalNear(Vector3 point, float radius)
        {
            CountLiving(point, radius, out int rabbitCount, out int ratTotal);
            return rabbitCount + ratTotal + CountBoars(point, radius) + CountWolves(point, radius) > 0;
        }

        /// <summary>point 근처의 탁 트인 땅에 토끼를 내보낸다. 자리가 없으면 false.</summary>
        internal bool SpawnRabbitNear(Vector3 point)
        {
            if (!OpenGround(point, out var ground, out _)) return false;
            SpawnHare(ground);
            return true;
        }

        /// <summary>point 근처의 탁 트인 땅에 쥐를 내보낸다. 자리가 없으면 false.</summary>
        internal bool SpawnRatNear(Vector3 point)
        {
            if (!OpenGround(point, out var ground, out var normal)) return false;
            AddRat(ground, normal, Random.Range(0f, 360f), Random.Range(.3f, 1.2f));
            return true;
        }

        /// <summary>플레이어에게서 radius보다 멀고 보이지 않는 살아 있는 토끼·쥐를 치운다. 죽었거나 매단 몸은 그대로 둔다.</summary>
        internal void DespawnBeyond(Vector3 from, float radius)
        {
            float r2 = radius * radius;
            for (int i = hares.Count - 1; i >= 0; i--)
            {
                var h = hares[i];
                if (h.state != HareState.Dead && h.tame == null && FarFromAll(h.body.position, from, r2) && !InView(h.body.position)) RemoveHare(h);
            }
            for (int i = rats.Count - 1; i >= 0; i--)
            {
                var r = rats[i];
                if (r.Dead || !FarFromAll(r.Body.position, from, r2) || InView(r.Body.position)) continue;
                for (int j = arrows.Count - 1; j >= 0; j--)
                    if (arrows[j].rat == r) arrows.RemoveAt(j);
                rats.RemoveAt(i);
                Forget(r.NetId);
                r.Dispose();
                Destroy(r.Body.gameObject);
            }
            for (int i = boars.Count - 1; i >= 0; i--)
            {
                var b = boars[i];
                // 서식지 멧돼지는 다가오는 길(120m 밖)에서 먼저 나오므로, 상주 늑대처럼 멀리 떠나야 치운다.
                float limit = b.Home.HasValue ? Mathf.Max(r2, WolfPack.ResidentKeep * WolfPack.ResidentKeep) : r2;
                if (!b.Dead && FarFromAll(b.Body.position, from, limit) && !InView(b.Body.position)) RemoveBoar(b);
            }
            DespawnWolvesBeyond(from, r2);
            DespawnDeerBeyond(from, r2);
            // 새·닭도 다른 동물처럼 멀어지면 치운다.
            for (int i = critters.All.Count - 1; i >= 0; i--)
            {
                var c = critters.All[i];
                if (c.bird && !c.Dead && FarFromAll(c.Root.position, from, r2) && !InView(c.Root.position)) RemoveCarcass(c);
            }
        }

        /// <summary>살아 있는 멧돼지 수 (평면 거리 radius 안).</summary>
        internal int CountBoars(Vector3 around, float radius)
        {
            int count = 0;
            foreach (var b in boars)
                if (!b.Dead && FlatGap(b.Body.position, around) < radius * radius) count++;
            return count;
        }

        /// <summary>home 서식지에 사는 살아 있는 멧돼지 수. 방장이 바뀌어 소속을 잃은 것도 세도록 중심부 안의 멧돼지는 모두 센다.</summary>
        internal int CountHomeBoars(Vector3 home, float core)
        {
            int count = 0;
            foreach (var b in boars)
                if (!b.Dead && (b.Home == home || FlatGap(b.Body.position, home) < core * core)) count++;
            return count;
        }

        /// <summary>point 근처에 서식지(가운데 home, 반지름 radius)에 사는 멧돼지를 내보낸다. 자리가 없으면 false.</summary>
        // bald면 대머리 멧돼지(박치기 바위 서식지).
        internal bool SpawnBoarNear(Vector3 point, Vector3 home, float radius, bool bald = false)
        {
            if (!OpenGround(point, out var ground, out _)) return false;
            var boar = AddBoarAt(ground, Quaternion.Euler(0, Random.Range(0f, 360f), 0), bald);
            boar.Home = home;
            boar.HomeRadius = radius;
            return true;
        }

        /// <summary>point 근처의 탁 트인 땅에 멧돼지를 내보낸다. 자리가 없으면 false.</summary>
        internal bool SpawnBoarNear(Vector3 point)
        {
            if (!OpenGround(point, out var ground, out var normal)) return false;
            AddBoar(ground, normal, Random.Range(0f, 360f));
            return true;
        }

        static float FlatGap(Vector3 a, Vector3 b)
        {
            var d = a - b; d.y = 0;
            return d.sqrMagnitude;
        }

        // 서식지 점은 지형 높이라서 그대로 쓰면 바위·나무 안일 수 있다. 땅을 다시 찾고, 막혀 있으면 가까운 빈 땅으로 옮긴다.
        bool OpenGround(Vector3 near, out Vector3 ground, out Vector3 normal)
        {
            // 판다누스 갈래 밑이나 줄기에 몸이 걸치는 자리에서 생겨나면 풀을 뜯는 동안 계속 갈래 속에 박혀 보였다(12-17 영상).
            if (LandHit(near, out var hit) && hit.normal.y >= .76f && hit.point.y >= SpawnMinHeight && OpenAround(hit.point) && AnimalFits(hit.point))
            {
                ground = hit.point;
                normal = hit.normal;
                return true;
            }
            return Unwedge(near, out ground, out normal) && ground.y >= SpawnMinHeight;
        }

        void OnGUI()
        {
            if (ProjectCE.Shared.UI.GameUi.Covered) return;
            if (archer == null || Event.current.type != EventType.Repaint) return;
            // 시야 제한·흐림 같은 화면 덮개가 HUD·가방 창을 덮지 않게 다른 OnGUI(기본 0)보다 뒤에 그린다.
            GUI.depth = 10;
            DrawHints();
            DrawBossBar();
            if (archer.Aim < .5f)
            {
                DrawSpearCross();
                DrawBushDot();
                return;
            }
            float unit = Mathf.Max(1, Screen.height / 720f);
            // The gap shows the real spread: shots leave inside the circle between the four marks.
            float circle = Mathf.Tan(archer.Spread * Mathf.Deg2Rad) / Mathf.Tan(view.fieldOfView * .5f * Mathf.Deg2Rad) * Screen.height * .5f;
            float gap = Mathf.Max(5 * unit, circle), length = 14 * unit, thick = 3 * unit;
            var c = new Vector2(Screen.width * .5f, Screen.height * .5f);
            var color = new Color(1, 1, 1, archer.Steady ? 1 : archer.Ready ? .95f : .8f);
            Mark(new Rect(c.x - thick / 2, c.y - thick / 2, thick, thick), color, unit);
            Mark(new Rect(c.x - gap - length, c.y - thick / 2, length, thick), color, unit);
            Mark(new Rect(c.x + gap, c.y - thick / 2, length, thick), color, unit);
            Mark(new Rect(c.x - thick / 2, c.y - gap - length, thick, length), color, unit);
            Mark(new Rect(c.x - thick / 2, c.y + gap, thick, length), color, unit);
            // 낙차 보정선: 그 거리의 표적에 이 선을 맞추면 맞는다. 멀수록 길고, 오른쪽에 거리(m).
            if (dropStyle == null) dropStyle = new GUIStyle { alignment = TextAnchor.MiddleLeft, font = ProjectCE.Shared.UI.GameUi.BoldFont };
            dropStyle.fontSize = Mathf.RoundToInt(12 * unit);
            for (int i = 0; i < DropMarks.Length; i++)
            {
                if (!dropMarkShown[i]) continue;
                var at = dropMarkAt[i];
                float half = (10 + 5 * i) * unit, line = 2 * unit;
                var mark = new Color(1, 1, 1, color.a * .85f);
                Mark(new Rect(at.x - half, at.y - line / 2, half * 2, line), mark, unit * .5f);
                var label = new Rect(at.x + half + 4 * unit, at.y - 8 * unit, 40 * unit, 16 * unit);
                dropStyle.normal.textColor = new Color(0, 0, 0, .7f);
                GUI.Label(new Rect(label.x + unit, label.y + unit, label.width, label.height), DropLabels[i], dropStyle);
                dropStyle.normal.textColor = mark;
                GUI.Label(label, DropLabels[i], dropStyle);
            }
        }

        // 창 조준 십자선: 창을 반 넘게 젖혀 들면 보이고, 다 들어 던질 수 있으면 진해진다. 던지는 동안은 남겨 둔다.
        void DrawSpearCross()
        {
            if (spearRaise < .5f || !SpearAimView) return;
            float unit = Mathf.Max(1, Screen.height / 720f);
            float gap = 6 * unit, length = 12 * unit, thick = 3 * unit;
            var c = new Vector2(Screen.width * .5f, Screen.height * .5f);
            var color = new Color(1, 1, 1, spearRaise >= 1 ? 1 : .6f);
            Mark(new Rect(c.x - thick / 2, c.y - thick / 2, thick, thick), color, unit);
            Mark(new Rect(c.x - gap - length, c.y - thick / 2, length, thick), color, unit);
            Mark(new Rect(c.x + gap, c.y - thick / 2, length, thick), color, unit);
            Mark(new Rect(c.x - thick / 2, c.y - gap - length, thick, length), color, unit);
            Mark(new Rect(c.x - thick / 2, c.y + gap, thick, length), color, unit);
        }

        static void Mark(Rect rect, Color color, float outline)
        {
            var before = GUI.color;
            GUI.color = new Color(0, 0, 0, color.a * .85f);
            GUI.DrawTexture(new Rect(rect.x - outline, rect.y - outline, rect.width + outline * 2, rect.height + outline * 2), Texture2D.whiteTexture);
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = before;
        }

        void LateUpdate()
        {
            if (!view || archer == null) return;
            float dt = Time.deltaTime;
            TickBerries();
            // 다시 시작한 직후에는 섬을 가로질러 날아가지 않게 카메라를 바로 옮긴다.
            cam.JumpBase = jumpBase;
            cam.TallView = LadderSpotHeightAbove();
            cam.DropView = LadderSpotDrop();
            cam.Follow(snapCamera ? 1 : 1 - Mathf.Exp(-6 * dt), Mathf.Max(archer.Aim, spearRaise), kneelNow, pickFacing, archer.Draw);
            ApplyPinView(dt);
            // 탈수·허기 화면(12-23). 카메라가 매 프레임 새로 자리를 잡은 뒤라 기울기가 쌓이지 않는다. 깔렸을 때는 그 화면을 가리지 않는다.
            (needVision ??= new NeedVision(transform)).Tick(dt, Vitals, cam.View, _player.position, !Health.Fainted && !Pinned && !GimmickCutscene.Playing);
            snapCamera = false;
            var target = AimPoint(out bool solid);
            PosePickUp();
            archer.Javelin(spearRaise, spearThrow >= 0 ? spearThrow / SpearThrowSeconds : -1, cam.AimRotation);
            archer.Attack(playerMotion);
            TickLean(dt);
            archer.Lean(lean);
            archer.Pose(cam.AimRotation, Ahead(target));
            TickRagdoll(dt);
            TickKindlingProps();
            hitBurst?.Tick(dt, view.transform.rotation);
            waterSplash?.Tick(dt, view.transform.rotation);
            waterBlood?.Tick(dt);
            UpdateDropMarks();
            // Touching a tree or rock lowers the bow until the right button is pressed again.
            if (aiming && BowTouches())
            {
                SetAiming(false);
                aimBlocked = true;
            }
            belt.Follow(archer.RightFist);
            bool armed = !swimming && !Climbing && ShownTool == ResourceType.Spear && !Health.Fainted;
            TickSpear(armed, target, solid);
            TickRod(dt);
            TickFish(dt);
            torch?.Tick(dt, archer.RightFist, _player.forward);
            // 손에 든 횃불의 내구도가 1초에 1씩 닳고(비를 맞으면 2배), 다 닳으면 가방에서 사라진다.
            if (torch != null && torch.Lit && heldWear != null && heldWear.Wear(ResourceType.Torch, dt * torch.BurnRate))
            {
                torch.Lose();
                int left = supplies != null ? supplies.Get(ResourceType.Torch) : 0;
                camp.Notify(left > 0 ? "횃불 하나가 다 탔어요 (남은 횃불 " + left + ")" : "횃불이 다 탔어요");
            }
            TellTorchStorm();
            HangRats();
            shotWanted -= dt;
            FlyArrows(dt);
            FlySpears(dt);
            TickStuckGear(dt);
            if (aiming && shotWanted > 0 && archer.Aim >= 1 && archer.Ready)
            {
                shotWanted = 0;
                // 퀵슬롯 방식에서는 쏠 때마다 가방의 화살을 하나 쓴다.
                if (heldItem != null && supplies != null && !supplies.TrySpend(ArrowCost, null))
                {
                    camp.Notify("화살이 없어요 (작업대에서 화살 5개 제작)");
                    return;
                }
                Shoot(target, solid);
                heldWear?.Wear(ResourceType.Bow, ItemDurability.WeaponHit);
            }
        }

        // The crosshair can land on leaves right beside the bow. Such a point is pushed out along the view,
        // so the arms never swing to the side or backward, also while the bow is raised or lowered.
        Vector3 Ahead(Vector3 target)
        {
            var look = cam.AimRay.direction;
            float ahead = Vector3.Dot(target - archer.Shoulders, look);
            return ahead < AimNear ? target + look * (AimNear - ahead) : target;
        }

        void OnDestroy()
        {
            if (ReferenceEquals(ProjectCE.Core.Livestock.Yard, this)) ProjectCE.Core.Livestock.Yard = null;
            ChoppableLandmarks.Felled -= OnLandmarkFelled;
            if (FaintScreen.Source == (System.Func<FaintScreen.Info>)FaintInfo)
            {
                FaintScreen.Source = null;
                FaintScreen.Revive = null;
            }
            cam?.Dispose();
            needVision?.Dispose();
            InteractFacing.ClearBody(_player);
            WorldHazards.Impact -= OnWorldImpact;
            GimmickStates.Changed -= OnGimmickChanged;
            UnhookStew();
            Spoilage.InMyBag -= OnFoodSpoiled;
            GimmickCutscene.IntroStarted -= OnIntroStarted;
            if (GimmickCutscene.Subject == (System.Func<string, Vector3?>)CutsceneSubject) GimmickCutscene.Subject = null;
            foreach (var rat in rats) rat.Dispose();
            foreach (var boar in boars) boar.Dispose();
            foreach (var wolf in wolves) wolf.Dispose();
            foreach (var d in deer) d.Dispose();
            foreach (var p in pups) p.Dispose();
            selfRagdoll?.Dispose();
            playerFlash?.Dispose();
            critters?.Dispose();
            packCritters?.Dispose();
            bushes?.Dispose();
            bodyOutline.Clear();
            foreach (var c in camps) c.Dispose();
            torch?.Dispose();
            kindlingProps?.Dispose();
            hitBurst?.Dispose();
            waterSplash?.Dispose();
            waterBlood?.Dispose();
            blade?.Dispose();
            rodView?.Dispose();
            fishSchool?.Dispose();
            bloodTrail?.Dispose();
            remains?.Dispose();
            DisposeRot();
            if (campfireBuilder != null) Facilities.Unregister(FacilityKind.Campfire, campfireBuilder);
            UnregisterLadder();
            UnregisterTorch();
            ClearRescue();
            playerMotion?.Dispose();
            archer?.Dispose();
            foreach (var h in hares) h.motion.Dispose();
            foreach (var h in carried) h.motion.Dispose();
            if (paint) Destroy(paint);
            if (solidScenery) Destroy(solidScenery);
        }
    }
}
