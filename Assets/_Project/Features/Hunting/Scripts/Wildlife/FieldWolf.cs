using System.Collections.Generic;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 늑대(적대 동물). 습성은 기획이 정해지기 전의 임시 행동이다: 숲을 돌아다니며 가끔 울부짖고, 생존자를 발견하면
    // 으르렁거리며 노려보다가 질주해 달려들어 문다. 문 뒤에는 잠깐 물러났다가 다시 으르렁거리고 덤빈다(치고 빠지기).
    // 화살·창을 맞으면 움찔한 뒤 바로 달려들고, 체력이 다하면 WolfRagdoll로 쓰러진다. 손질은 쓰러진 자리에서만 한다.
    // 모델·모션은 Animal pack deluxe 늑대(Resources/Hunting/Models/Pack/Wolf, preview/animal 12-15. 예전 CastEmber R4는 FieldWolf.fbx).
    // 몸(body)은 예전처럼 1.5배라 속도·거리 값은 그대로 두고, 모델만 1/1.5로 줄여 팩 원래 크기(몸길이 약 1.7m)로 보이게 한다.
    // 팩 늑대에는 피격·으르렁·질주 클립이 없어서 피격은 IDLE2(고개 돌림), 으르렁은 IDLE3, 질주는 RUN으로 대신한다.
    public sealed partial class FieldWolf : System.IDisposable
    {
        // Dead는 맨 끝이어야 한다(SetAct가 Dead 이상은 받지 않음).
        enum State { Wander, Howl, Growl, Chase, Bite, Retreat, Flinch, Pin, Thrown, Track, Circle, Flee, LeapAim, Leap, SpinAim, Spin, DashAim, Dash, Call, Rally, Dead }

        // ---- 늑대 굴 우두머리(GDD 4-1, 12-16) ----
        // 우두머리는 몸집이 크고 털 색이 다르다. 체력 1인 240(12-18 기획, 피해 배율 없음).
        // 체력 칸(AnimalWound)은 보통 늑대와 같은 MaxHealth라, 받는 피해를 MaxHealth / AlphaHealth로 줄여 같은 결과를 낸다.
        const float AlphaSize = 1.3f;
        static float AlphaToughness => MaxHealth / (float)AnimalWound.SheetHealth(3005, 240);
        static readonly Color AlphaFur = new Color(.36f, .33f, .31f, 1f);
        // 우두머리가 잡혀 달아날 때 빠르기(추격 최고 속도 비율). 달아나는 동안은 생존자를 노리지 않는다.
        const float FleeShare = .9f;
        // 쫓아오라고 부른 자리(Lure)에서 이만큼(m)보다 멀면 그쪽으로 달려가고, 가까우면 평소처럼 노린다.
        const float LureNear = 14f, LureShare = .9f;

        // 클립 순서(FieldMotion 입력). 0 IDLE, 1~3 걸음(같은 박자로 섞음), 4~ 한 번 하는 동작.
        const int AttackClip = 4, HitClip = 5, HowlClip = 6, GrowlClip = 7;
        // 클립 길이(초)와 한 주기에 나가는 거리(m, 몸 크기 1 기준 = 팩 크기 ÷ 1.5). 팩 WALK 0.93초·0.82m, RUN 0.53초·2.35m
        // (Blender에서 앞발이 땅을 미는 거리를 재서 디딤 비율 0.6·0.4로 나눔). 질주도 RUN 클립이다.
        const float AttackSeconds = .8f, HitSeconds = .5f, HowlSeconds = 3, GrowlSeconds = 1.8f;
        // 우두머리 모델로 바꾸면(MakeAlpha) 그 모델 값으로 바뀐다.
        // 질주 보폭은 2.35였는데 발이 땅을 미는 빠르기로 다시 재니(12-29) 앞발 약 4.0m, 뒷발 2.3~3.5m라, 추격 중에 다리가 헛돌아
        // 얼음판을 달리는 것 같았다. 앞뒤 발이 달라 가운데 값으로 둔다. 속보(RunStride)는 같은 클립을 느리게 트는 것이라, 더 늘리면 둥둥 떠 보여서 그대로 둔다.
        float WalkStride = .82f * Fit, RunStride = 2.35f * Fit, GallopStride = 3.3f * Fit;
        // 팩 모델을 몸 크기 1.5에 맞추는 비율.
        const float Fit = 1 / 1.5f;
        // 발이 미끄러지지 않는 기준 속도(m/s, 모델 크기 1 기준). 실제 속도는 몸 크기(Scale)를 곱한다:
        // 크기를 키우면 보폭도 커지므로 같은 속도로 움직이면 다리가 느리게 움직여 허공을 걷는 것처럼 보인다.
        // 12-17 사용자: 늑대는 걸어도 사람(걷기 2.6·달리기 5.6m/s)보다 빠르게. 몸 크기 1.5배라 걷기 약 2.85·속보 약 3.9m/s
        // (예전 0.75·2.96). 이 빠르기면 걸음 클립보다 속보 클립이 고른다(Animate).
        const float WalkSpeed = 1.9f, TrotSpeed = 2.6f;
        // 질주 클립은 한 주기(0.4초)에 3.4m를 날아가는 큰 도약이라, 추격 속도(7m/s)에 보폭을 맞추면 다리가 반 속도로 느려져
        // 공중에 떠 있는 것처럼 보인다. 질주는 적어도 이 빠르기(주기/초)로 돌린다(땅에 닿는 순간이 짧아 발 밀림은 거의 안 보임).
        // 위 설명은 우두머리 모델(AlphaGallopMinRate) 이야기다. 팩 늑대는 원래 빠르기(1.9)보다 조금 느린 값이면 보폭에 맞게 돈다.
        const float AlphaGallopMinRate = 2.2f;
        float gallopMinRate = 1.8f;

        // 고리 순찰(WolfPack.InnerRadius) 무리가 안쪽·바깥 경계에 이만큼(m) 가까워지면 미리 돌아선다.
        const float RingMargin = 8;
        // 체력: 몸통 화살 1, 머리 화살 2.
        public static int MaxHealth => AnimalWound.SheetHealth(3002, 60);
        // 발견: 앞쪽 SightAngle(좌우 합 140°) 안 SightRange, 또는 HearRange 안에서 뛰고 있으면 알아챈다. GiveUp보다 멀어지면 포기.
        const float SightRange = 20, SightAngle = 70, HearRange = 12, GiveUp = 30;
        // 으르렁거리며 노려보는 시간(처음 발견, 물러난 뒤), 그동안 생존자 쪽으로 도는 속도(도/초).
        const float GrowlFirst = 1.6f, GrowlAgain = .9f, GrowlTurn = 240;
        // 추격: 최고 속도(질주 8.5보다 조금 느려 생존자가 버틸 틈), 가속 시간, 꺾는 속도(도/초), 최대 추격 시간.
        const float ChaseSpeed = 7, ChaseRamp = .6f, ChaseTurn = 220, ChaseSeconds = 8;
        // 주둥이가 생존자에게 이만큼 다가오면 달려들어 문다. 달려드는 동안(턱이 닫힐 때까지) LungeSpeed로 앞으로 나간다.
        const float BiteStart = 1.7f, LungeSpeed = 3.2f;
        // ATTACK(수정판: 앞발 들고 고개를 흔든 뒤 문다) 18프레임(0.6초)에 턱이 닫힌다. 그때 주둥이에서 생존자까지 평면 거리와 높이 차로 판정한다.
        const float BiteMoment = .6f, BiteReach = .9f, BiteHeight = 1.2f;
        // ATTACK은 네 발이 땅에 붙은 제자리 동작이라, 그 자세로 다가가면 미끄러져 보인다(12-29 사용자). 그래서 달리는 걸음으로 다가가며
        // BiteBrake(m/s²)로 줄이고, PlantSpeed 아래로 느려지거나 PlantBy초가 되면 발을 딛고 ATTACK을 튼다. 턱이 닫히는 때(BiteMoment)와
        // 나아가는 최대 거리(LungeSpeed × BiteMoment)는 그대로다. 남은 시간이 짧으면 ATTACK 앞부분을 건너뛰고 WindupRate배로 튼다.
        // 우두머리(Alpha)는 예전 방식 그대로다.
        const float BiteBrake = 20, PlantSpeed = 1, PlantBy = .45f, WindupRate = 1.5f;
        public const float BiteDamage = 15;
        // 물린 생존자가 밀려나는 비율(IslandField.Gore의 push 길이, 1 = 4m). 0.25 = 1m.
        const float BitePush = .25f;
        // 추격 중 나무·바위에 막히면 생존자 반대쪽으로 RetreatSeconds 동안 속보로 물러났다가 다시 노린다.
        const float RetreatSeconds = 1.3f;
        // 올라타기(제압): 이 PC 생존자를 물면 덮쳐 깔고 PinBiteEvery초마다 물어뜯는다(ATTACK 뒤 남는 시간은 으르렁).
        // 늑대는 누운 생존자 몸 위에 서서 머리 쪽을 보고, 주둥이가 얼굴에서 PinFaceGap(모델 크기 1 기준 m) 앞에 오게 한다.
        // 생존자 뼈를 모르면 덮친 방향 그대로 발에서 PinStand 뒤에 선다.
        const float PinBiteEvery = 1.0f, PinBiteDamage = 8, PinStand = .3f, PinFaceGap = .05f;
        // 밀쳐지면 ThrowDistance(m) 날아가고 ThrownSeconds 동안 휘청인 뒤 다시 으르렁거리며 달려든다.
        // 그 뒤 PinCooldown초 동안은 덮치지 않고 보통 물기(짧은 넉백)만 한다(계속 깔리지 않게).
        const float ThrowDistance = 2.5f, ThrownSeconds = 1.0f, PinCooldown = 6;
        // 올라타기(제압)는 지금 끈다(12/9): 무리에게 둘러싸였을 때 깔리면 빠져나올 틈이 없어서, 물기(넉백·번쩍임)만 한다.
        static readonly bool PinAttacks = false;
        // 무리: 따라다니는 늑대가 우두머리에게서 이만큼 멀어지면 다가간다(m). 우두머리 둘레 FollowGap 거리에 자리를 나눠 선다.
        const float FollowGap = 4, FollowFar = 12;
        // 무리의 다른 늑대가 막 물었으면, 그동안 생존자 둘레 CircleRadius(m)를 속보로 돌며 기회를 본다(CircleMin~Max초).
        const float CircleRadius = 3.5f, CircleMin = .8f, CircleMax = 1.8f;
        // 핏자국 냄새: 돌아다니다 SmellRange(m) 안의 핏방울을 맡으면 더 새로운 방울 쪽으로 따라간다. SmellEvery초마다 확인.
        // 방울에 SniffReach(m)까지 다가가면 다음(더 새로운) 방울을 찾는다. 없으면 그만둔다.
        const float SmellRange = 25, SmellEvery = 1, SniffReach = 1.5f, TrackSpeed = 1.6f;
        // 떠돌이 늑대는 더 멀리서(FarSmellRange) 맡고, 동물 사체와 손질한 자리의 피 냄새에도 온다(12-28 사용자). 굴을 지키는 무리와 우두머리는
        // 자리를 비우지 않게 SmellRange 안의 사람 핏자국만 따라간다. 냄새가 TrackTrot(m)보다 멀면 속보로 온다.
        // 사체에 다다르면 SniffSeconds 동안 맡다가 떠나고, 다녀간 자리(SniffedGap 안)에는 다시 끌리지 않는다. 길이 막혀 SniffTries번 못 가도 포기한다.
        const float FarSmellRange = 45, TrackTrot = 12, SniffSeconds = 6, SniffedGap = 3, SniffBlocked = 4;
        const int SniffTries = 3, SniffedMax = 8;
        // 생존자가 불 곁(늑대가 들어가지 않는 곳)에 있으면 가장자리에서 으르렁거리며 BesiegeSeconds초 기다리다 포기한다.
        const float BesiegeSeconds = 12;
        // 깊은 연못 물(짐승이 못 들어감)에 선 생존자는 더 오래 기다린다. 물속에서 몸이 식는 생존자와 누가 먼저 버티지 못하나 겨루게(12-15).
        // 물가에서 ShoreWait(m)보다 멀면 물가까지 살금살금 다가와 기다린다. 포기하면 WaterCalmSeconds 동안 다시 노리지 않고 돌아다닌다.
        // 기다리는 시간은 IslandField.ShoreGiveUp(낮 30초·밤 45초).
        const float ShoreWait = 2.5f, WaterCalmSeconds = 25;
        // 돌아다니다 멈출 때 울부짖을 확률.
        const float HowlChance = .15f;
        // 생존자가 쓰러져 있으면 이 시간 동안 관심을 끄고 돌아다닌다.
        const float CalmSeconds = 6;
        // 모델 기준(크기 1, 미터) 화살 판정 캡슐: 엉덩이~주둥이와 두께. 머리 판정은 주둥이에서 HeadReach 안.
        Vector3 Rump = PackBodies.Wolf.rump * Fit, Snout = PackBodies.Wolf.snout * Fit;
        float BodyRadius = PackBodies.Wolf.bodyRadius * Fit, HeadReach = PackBodies.Wolf.headReach * Fit;
        // 죽을 때 랙돌에 더하는 것: 달리던 속도 유지 비율, 화살 방향 밀기, 구르기(라디안/초), 충격.
        const float KeptSpeed = .6f, KnockSpeed = .8f, RollSpin = 3f, KnockImpulse = 12;
        const float StuckSeconds = 2;
        // 맞고 살아남으면 맞은 방향으로 HitPush(m)만큼 HitPushSeconds 동안 밀려난다(처음이 가장 빠르고 줄어듦).
        const float HitPush = .9f, HitPushSeconds = .2f;

        readonly IslandField island;
        readonly Transform body;
        // 모델에 딸린 것들. 우두머리가 되면 모델째 바꾼다(MakeAlpha).
        GameObject model;
        FieldMotion motion;
        HitFlash flash;
        IAnimalRagdoll ragdoll;
        readonly PhysicsMaterial surface;
        // 피격 클립을 HitSeconds 동안 얼마만큼(0~1) 틀지, 으르렁 클립 한 바퀴 시간. 팩 클립은 짧아서 통째로 튼다.
        float hitSpan = 1, growlLoop = GrowlSeconds;
        State state = State.Wander;
        Vector3 heading, velocity, push;
        float timer, clock, phase, speed, travelSpeed, calm, stuck;
        // 막혀서 비껴 갈 때 지난번 고른 쪽(IslandField.SteerStep), 비껴 간 쪽으로 몸을 돌리는 빠르기(°/초).
        float steerSide;
        // 걷는데도 나아가지 못하는 제자리걸음 감지(IslandField.Stalled).
        IslandField.StallWatch stall;
        const float SteerTurn = 360f;
        // 물기를 시작하고 지난 시간. timer는 Tick마다 줄어들어서 따로 센다.
        float biteTime;
        // 물려고 다가가다 발을 디딘 때(biteTime 기준, 아직이면 -1)와 더 나아갈 수 있는 거리(m).
        float bitePlant = -1, lungeLeft;
        // 올라탄 뒤 지난 시간과 덮친 방향, 다시 덮칠 수 있을 때까지 남은 시간.
        float pinTime, pinWait;
        Vector3 pinDir;
        int pinBites;
        float walk, trot, gallop;
        int actClip = GrowlClip;
        float actTime, actWeight;
        bool moving, bitten, settled;

        // 체력과 출혈(AnimalWound). 출혈로 줄었다가 저절로 차므로 소수다.
        readonly AnimalWound wound;
        public float Health => wound.Health;
        public bool Bleeding => wound.Bleeding;
        public bool Dead => state == State.Dead;
        // 땅에 쓰러진 몸(손질할 수 있음). 늑대는 허리에 매달지 않는다.
        public bool Lying => Dead;
        public bool Hostile => state == State.Growl || state == State.Chase || state == State.Bite || state == State.Flinch;
        public Transform Body => body;
        public Vector3 Tail => body.TransformPoint(Rump);
        public Vector3 Nose => body.TransformPoint(Snout);
        public float Radius => BodyRadius * body.lossyScale.z;
        // 화살 판정 캡슐(12-17). Tail·Nose는 몸(body) 기준 고정 자리라 애니메이션(웅크리기·덮치기·달리기·물기)으로 몸이 움직이면
        // 판정이 보이는 몸에서 떨어져 화살이 허공에 박히거나 몸을 지나갔다. 골반·머리 뼈가 쉬는 자세에서 움직인 만큼 끝을 옮긴다.
        public Vector3 HitTail => ragdoll is PackRagdoll r ? Tail + (r.PelvisPoint - body.TransformPoint(restPelvis)) : Tail;
        public Vector3 HitNose => ragdoll is PackRagdoll r ? Nose + (r.HeadPoint - body.TransformPoint(restHead)) : Nose;
        Vector3 restPelvis, restHead;

        // 모델을 붙인 직후(애니메이션이 뼈를 움직이기 전, 쉬는 자세)의 골반·머리 뼈 자리를 몸 기준으로 기억한다.
        void NoteRestPose()
        {
            if (ragdoll is not PackRagdoll r) return;
            restPelvis = body.InverseTransformPoint(r.PelvisPoint);
            restHead = body.InverseTransformPoint(r.HeadPoint);
        }
        float Scale => body.lossyScale.z;
        public Vector3 Center => ragdoll.Center;

        /// <summary>쓰러져 얼어 있는 몸 밑을 팠을 때(12-11): 몸을 깨워 구덩이로 떨어지게 한다. 멈추면 Tick이 다시 얼린다.</summary>
        public void Unsettle()
        {
            if (!Lying || !settled) return;
            settled = false;
            ragdoll.Wake();
        }
        public Transform Nearest(Vector3 point) => ragdoll.Nearest(point);

        /// <summary>속한 무리(혼자면 null). 방장 PC에서만 쓴다.</summary>
        public WolfPack Pack { get; set; }
        Vector3 trackPoint;
        // 따라가는 핏자국의 주인. 사체 냄새를 따라가는 중이면 null.
        BloodTrail trackTrail;
        readonly List<Vector3> sniffed = new List<Vector3>();
        bool sniffing;
        int sniffFails;
        float trackAge, smellWait, besiege, circleSide = 1;

        // ---- 로컬 멀티: 참가자 화면에서는 방장이 보낸 위치를 따라가기만 한다(IslandField.Net.cs).
        // 으르렁·물기·올라타기 같은 동작은 Act(지금 상태)로 함께 보내고, 참가자 화면은 SetAct로 같은 동작을 한다.
        public long NetId { get; set; }

        /// <summary>방장: 참가자 화면에 보낼 지금 동작(상태 번호).</summary>
        public byte Act => wound.WriteAct((byte)state);

        /// <summary>참가자: 방장 늑대의 동작. 바뀌면 그 동작을 처음부터 한다. 죽음은 KillNow로만 받는다.</summary>
        public void SetAct(byte act)
        {
            act = wound.ReadAct(act);
            if (Dead || act >= (byte)State.Dead) return;
            var next = (State)act;
            if (next == state) return;
            state = next;
            biteTime = pinTime = skillTime = 0;
            bitePlant = -1;
            timer = next == State.Flinch ? HitSeconds : next == State.Howl ? HowlSeconds : next == State.Call ? CallSeconds : next == State.Thrown ? ThrownSeconds : 0;
            if (next == State.Thrown) flash.Trigger(.22f);
        }
        Vector3 netPos;
        Quaternion netRot;
        bool netSet;
        const float FollowSharpness = 12, SnapDistance = 6;

        /// <summary>방장 쪽 위치·방향. 다음 Follow부터 그쪽으로 부드럽게 옮긴다.</summary>
        public void SetTarget(Vector3 position, Quaternion rotation)
        {
            netPos = position;
            netRot = rotation;
            if (!netSet) body.SetPositionAndRotation(position, rotation);
            netSet = true;
        }

        /// <summary>살아 있는 동안 Tick 대신 부른다. 움직인 속도로 걸음 애니메이션을 고른다.</summary>
        public void Follow(float dt)
        {
            flash.Tick(dt);
            wound.Tick(dt, body.position, !Dead);
            if (Dead || dt <= 0) return;
            clock += dt;
            // 동작 시간은 방장과 같은 방식으로 흐른다(SetAct에서 0으로 맞춤).
            timer -= dt;
            biteTime += dt;
            pinTime += dt;
            skillTime += dt;
            var before = body.position;
            if (netSet)
            {
                float k = 1 - Mathf.Exp(-FollowSharpness * dt);
                body.position = (netPos - before).sqrMagnitude > SnapDistance * SnapDistance ? netPos : Vector3.Lerp(before, netPos, k);
                body.rotation = Quaternion.Slerp(body.rotation, netRot, k);
            }
            var moved = body.position - before;
            velocity = moved / dt;
            moved.y = 0;
            float travel = moved.magnitude;
            speed = Mathf.Lerp(speed, travel / dt, 1 - Mathf.Exp(-10 * dt));
            travelSpeed = speed;
            if (state == State.Bite) PlantBite();
            Advance(travel);
            BossVisuals(dt);
            Animate(dt);
        }

        /// <summary>방장이 "죽었다"고 알려 왔을 때(참가자 화면). 체력과 상관없이 쓰러진다.</summary>
        public void KillNow(Vector3 blow, Vector3 point)
        {
            if (Dead) return;
            Kill(blow, point);
        }

        public FieldWolf(IslandField island, Transform body, GameObject model, PhysicsMaterial surface)
        {
            this.island = island;
            this.body = body;
            this.model = model;
            this.surface = surface;
            model.transform.localScale = Vector3.one * Fit;
            PackBodies.FaceForward(body, model.transform, PackBodies.Wolf);
            // 첫 클립이 뼈를 움직이기 전에 만들어야 관절 한계가 기본 자세에 맞는다.
            ragdoll = new PackRagdoll(model.transform, surface, PackBodies.Wolf.parts, "wolf");
            NoteRestPose();
            heading = Flat(body.forward);
            clock = Random.Range(0f, 3f);
            timer = Random.Range(.5f, 2f);
            motion = new FieldMotion(model, PackModels.Folder(PackSpecies.Wolf), 3, "IDLE", "WALK", "RUN", "RUN", "ATTACK", "IDLE2", "HOWL", "IDLE3");
            flash = new HitFlash(model, new Color(1, 1, 1, .85f));
            wound = new AnimalWound(island, MaxHealth);
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }

        /// <summary>늑대 굴 우두머리(크고 털 색이 다르며 더 버팀). 방장이 정하고 참가자 화면은 모습만 따라 한다.</summary>
        public bool Alpha { get; private set; }

        // 방장이 쫓아오라고 부른 자리(늑대 굴 통을 든 사람). 없으면 null.
        Vector3? lure;

        /// <summary>
        /// 늑대 굴 통을 든 사람 쪽으로 부른다(at). 돌아다니는 대신 그쪽으로 달려가다 가까워지면 평소처럼 알아채고 덤빈다.
        /// null이면 부르기를 그만둔다(통을 내려놓았거나 쫓는 거리 밖으로 나감). 방장 PC에서만 쓴다.
        /// </summary>
        public void Summon(Vector3? at)
        {
            lure = at;
            if (at == null || Dead) return;
            // 달아난 뒤 쉬던 늑대도 바로 돌아온다.
            calm = 0;
            if (state == State.Flee || state == State.Howl && !(crying && timer > 0) || state == State.Track) BeginWander();
        }

        // 굴에서 통을 들고 나온 사람을 알아챈 울부짖음(부름에 끊기지 않게 끝까지 한다).
        bool crying;

        /// <summary>그 자리에서 한 번 울부짖는다(통을 들고 나온 사람을 쫓기 시작할 때). 이미 노리는 중이면 하지 않는다.</summary>
        public void Cry()
        {
            if (Dead || !Unaware && state != State.Flee) return;
            state = State.Howl;
            timer = HowlSeconds;
            speed = 0;
            moving = false;
            crying = true;
        }

        public bool Summoned => lure != null;

        /// <summary>
        /// 우두머리로 만든다. alphaModel(CastEmber 우두머리 늑대 156cm, 12-17)을 주면 모델째 바꾸고, 없으면 지금 모델을 키우고 털을 어둡게 칠한다.
        /// 두 번 불러도 한 번만 바뀐다. 살아 있을 때만 모델을 바꾼다(쓰러진 몸은 랙돌이 움직이고 있음).
        /// </summary>
        public void MakeAlpha(GameObject alphaModel = null)
        {
            if (Alpha || Dead)
            {
                if (alphaModel) Object.Destroy(alphaModel);
                if (Alpha) return;
            }
            Alpha = true;
            if (alphaModel && !Dead)
            {
                Redress(alphaModel);
                return;
            }
            body.localScale *= AlphaSize;
            // 재질은 그대로 두고(맞으면 깜빡이는 HitFlash가 재질 목록을 바꿨다 되돌림) 렌더러 속성으로만 칠한다.
            var block = new MaterialPropertyBlock();
            foreach (var r in body.GetComponentsInChildren<Renderer>(true))
            {
                r.GetPropertyBlock(block);
                block.SetColor("_BaseColor", AlphaFur);
                block.SetColor("_Color", AlphaFur);
                r.SetPropertyBlock(block);
            }
        }

        // 우두머리 모델로 갈아입는다. 몸(body) 크기는 그대로 두고(속도·거리 값을 바꾸지 않게) 모델을 1/1.5로 줄여 원래 크기(귀 끝 1.56m)로 보이게 한다.
        // 걸음 보폭은 Blender에서 잰 값: WALK 1.07초·1.13m, TROT 0.73초·1.45m, RUN 0.5초·3.24m. 피격·으르렁 클립이 없어 COMBAT_IDLE로 대신한다.
        void Redress(GameObject next)
        {
            motion.Dispose();
            flash.Dispose();
            Object.Destroy(model);
            model = next;
            var t = next.transform;
            t.SetParent(body, false);
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one * Fit;
            PackBodies.FaceForward(body, t, "Pelvis", "Head");
            var profile = PackBodies.AlphaWolf;
            Rump = profile.rump * Fit;
            Snout = profile.snout * Fit;
            BodyRadius = profile.bodyRadius * Fit;
            HeadReach = profile.headReach * Fit;
            WalkStride = 1.13f * Fit;
            RunStride = 1.45f * Fit;
            GallopStride = 3.24f * Fit;
            gallopMinRate = AlphaGallopMinRate;
            ragdoll = new PackRagdoll(t, surface, profile.parts, "alpha wolf", body);
            NoteRestPose();
            motion = new FieldMotion(next, "AlphaWolf", 3, "IDLE", "WALK", "TROT", "RUN", "ATTACK", "COMBAT_IDLE", "HOWL", "COMBAT_IDLE");
            flash = new HitFlash(next, new Color(1, 1, 1, .85f));
            hitSpan = Mathf.Min(1, HitSeconds / motion.Seconds(HitClip));
            growlLoop = motion.Seconds(GrowlClip);
        }

        /// <summary>우두머리가 잡혔다: from(굴)에서 멀어지는 쪽으로 seconds초 달아난 뒤, calmSeconds 동안 사람을 노리지 않고 돌아다닌다.</summary>
        public void Flee(Vector3 from, float seconds, float calmSeconds)
        {
            if (Dead) return;
            state = State.Flee;
            heading = Flat(body.position - from);
            timer = seconds;
            calm = Mathf.Max(calm, calmSeconds);
            moving = true;
        }

        // 화살·창에 맞음. 머리면 2, 몸통이면 1. 체력이 남으면 움찔한 뒤 쏜 쪽으로 달려든다. 죽었으면 true.
        public bool Hit(Vector3 blow, Vector3 point, float damage = 1)
        {
            if (Dead) return false;
            bool headShot = (point - HitNose).sqrMagnitude < HeadReach * HeadReach * body.lossyScale.z * body.lossyScale.z;
            if (wound.Hurt((headShot ? 2 : 1) * damage * (Alpha ? AlphaToughness / bossHealthScale : 1f)))
            {
                Kill(blow, point);
                return true;
            }
            calm = 0;
            Pack?.Alarm(this);
            if (state == State.Pin) return false;
            push = Flat(blow) * (2 * HitPush / HitPushSeconds);
            // 보스 패턴 중에는 움찔하지 않는다. 움찔하는 중에 또 맞아도 처음부터 다시 세지 않는다(빠른 무기로 계속 묶이지 않게).
            if (state != State.Bite && state != State.Thrown && state != State.Flinch && !InSkill)
            {
                float left = state == State.Growl || state == State.Circle || state == State.Call ? timer
                    : state == State.Retreat ? Mathf.Max(0, timer) + GrowlAgain : 0;
                rest = Mathf.Max(0, left - HitSeconds);
                state = State.Flinch;
                timer = HitSeconds;
                moving = false;
                speed = 0;
            }
            return false;
        }

        // 으르렁거리거나 물러나던 중에 맞았으면, 움찔한 뒤 달려들기까지 더 기다릴 시간(초). 때리면 오히려 빨리 덤비던 것을 막는다(12-23 사용자).
        float rest;

        void Kill(Vector3 blow, Vector3 point)
        {
            state = State.Dead;
            wound.Kill();
            settled = false;
            motion.Stop();
            marker?.Hide();
            var way = blow.normalized;
            float across = Vector3.Dot(way, body.right);
            float side = Mathf.Abs(across) > .3f ? -Mathf.Sign(across) : Random.value < .5f ? -1 : 1;
            ragdoll.Drop(velocity * KeptSpeed + Flat(way) * KnockSpeed, body.forward * (side * RollSpin), point, way * KnockImpulse);
        }

        // 근처에 화살이 떨어짐. 늑대는 도망가지 않고 그쪽을 경계한다.
        public void Scare()
        {
            if ((state == State.Wander || state == State.Howl || state == State.Track) && calm <= 0) BeginGrowl(GrowlFirst);
        }

        /// <summary>무리의 다른 늑대가 생존자를 알아챘다. 돌아다니던 중이면 잠깐 으르렁거린 뒤 바로 달려든다.</summary>
        public void Alert()
        {
            if ((state == State.Wander || state == State.Howl || state == State.Track) && calm <= 0)
                BeginGrowl(Random.Range(.3f, .7f));
        }

        // 생존자를 알아챔: 그 자리에서 울부짖어 무리에게 알리고 바로 달려든다(12-17 사용자: 예전에는 1.6초 으르렁거린 뒤).
        // 울부짖는 클립(약 3초)을 CallSeconds에 맞춰 조금 빠르게 튼다.
        const float CallSeconds = 1.8f;

        void Spotted()
        {
            state = State.Call;
            timer = CallSeconds;
            moving = false;
            speed = 0;
            Pack?.Alarm(this);
        }

        void BeginCircle()
        {
            state = State.Circle;
            timer = Random.Range(CircleMin, CircleMax);
            circleSide = Random.value < .5f ? -1 : 1;
        }

        void BeginGrowl(float seconds)
        {
            state = State.Growl;
            timer = seconds;
            moving = false;
            speed = 0;
        }

        void BeginChase()
        {
            state = State.Chase;
            timer = ChaseSeconds;
            speed = Mathf.Max(speed, TrotSpeed * Scale);
        }

        // 물기가 사람이 아니라 길을 막은 것을 노린 것인지. SmashReach는 막힌 길을 비껴 돌기 시작하는 거리(1.6m)보다 조금 길게 둔다.
        bool smashing;
        const float SmashReach = 1.9f;

        void BeginBite(Vector3 player)
        {
            smashing = false;
            state = State.Bite;
            biteTime = 0;
            bitePlant = -1;
            lungeLeft = LungeSpeed * BiteMoment;
            bitten = false;
            heading = Flat(player - body.position);
        }

        void BeginWander()
        {
            state = State.Wander;
            timer = 0;
            moving = true;
        }

        // player: 생존자 발 위치. running: 뛰는 중(소리로 알아챔). targetable: 생존자를 때릴 수 있는 상태(쓰러져 있지 않음).
        // 물리면 IslandField.Gore가 체력과 넉백을 처리한다.
        public void Tick(float dt, Vector3 player, bool running, bool targetable)
        {
            flash.Tick(dt);
            wound.Tick(dt, body.position, !Dead);
            if (Dead)
            {
                // 멈춘 몸은 얼려서 물리 비용을 없앤다.
                if (!settled && ragdoll.AtRest(dt))
                {
                    settled = true;
                    ragdoll.Freeze();
                }
                return;
            }
            clock += dt;
            timer -= dt;
            calm -= dt;
            pinWait -= dt;
            smellWait -= dt;
            Pushed(dt);
            if (!targetable && state != State.Wander && state != State.Howl && calm <= 0)
            {
                // 쓰러진 생존자는 더 공격하지 않고 잠시 관심을 끈다.
                calm = CalmSeconds;
                BeginWander();
            }
            var toPlayer = player - body.position; toPlayer.y = 0;
            float distance = toPlayer.magnitude;
            // 생존자가 불 곁이면 그 안으로 쫓아 들어가지 않는다.
            bool sheltered = island.Repels(player);
            if (!sheltered) besiege = 0;
            travelSpeed = 0;
            // 밤에는 GiveUp보다 멀리서도 알아채므로, 그때는 한 번 가까워질 때까지 알아챈 거리만큼 봐준다.
            leash = Unaware ? Mathf.Max(GiveUp, SightRange * IslandField.SenseScale + 5) : Mathf.Max(GiveUp, Mathf.Min(leash, distance + 5));
            LoseBlocked(dt, player, toPlayer);
            switch (state)
            {
                case State.Wander:
                    if (calm <= 0 && targetable && Notices(player, distance, running)) { Spotted(); break; }
                    if (Smell()) break;
                    Wander(dt);
                    break;
                case State.Track:
                    if (calm <= 0 && targetable && Notices(player, distance, running)) { Spotted(); break; }
                    Track(dt);
                    break;
                case State.Howl:
                    if (calm <= 0 && targetable && Notices(player, distance, running)) { Spotted(); break; }
                    if (timer <= 0) BeginWander();
                    break;
                case State.Growl:
                {
                    Face(toPlayer, GrowlTurn * dt);
                    if (distance > leash && !hunting) { BeginWander(); break; }
                    bool inWater = sheltered && island.DeepWater(player);
                    // 물에 숨은 생존자: 물가(깊은 물 앞)까지 다가와 기다린다.
                    if (inWater && distance > ShoreWait && !island.DeepWater(body.position + Flat(toPlayer).normalized))
                    {
                        speed = WalkSpeed * 1.3f * Scale;
                        Move(Flat(toPlayer), speed * dt, false);
                    }
                    else speed = 0;
                    if (timer > 0) break;
                    if (!sheltered) { BeginChase(); break; }
                    // 불 곁·물속의 생존자: 가장자리에서 노려보다가 오래 기다리면 포기하고 돌아간다.
                    besiege += GrowlAgain;
                    if (besiege >= (inWater ? IslandField.ShoreGiveUp : BesiegeSeconds))
                    {
                        calm = inWater ? WaterCalmSeconds : CalmSeconds;
                        BeginWander();
                    }
                    else timer = GrowlAgain;
                    break;
                }
                case State.Circle:
                    Circle(dt, player, toPlayer, distance, sheltered);
                    break;
                case State.Flinch:
                    Face(toPlayer, GrowlTurn * dt);
                    if (timer > 0) break;
                    if (rest > 0) BeginGrowl(rest);
                    else BeginChase();
                    break;
                case State.Chase:
                    Chase(dt, player, distance);
                    break;
                case State.Bite:
                    Bite(dt, player);
                    break;
                case State.Pin:
                    Pin(dt, player);
                    break;
                case State.Thrown:
                    // 밀쳐져 날아간 뒤 휘청인다. 생존자 쪽을 다시 본다.
                    Face(toPlayer, 120 * dt);
                    if (timer <= 0) BeginGrowl(GrowlAgain);
                    break;
                case State.Retreat:
                    // 생존자 반대쪽(조금 비스듬히)으로 속보.
                    var away = Quaternion.Euler(0, 30, 0) * -Flat(toPlayer);
                    Face(away, 360 * dt);
                    speed = TrotSpeed * Scale;
                    if (!Move(Flat(body.forward), speed * dt)) timer = 0;
                    if (timer > 0) break;
                    if (calm <= 0 && targetable && distance < leash) BeginGrowl(GrowlAgain);
                    else BeginWander();
                    break;
                case State.LeapAim:
                case State.Leap:
                case State.SpinAim:
                case State.Spin:
                case State.DashAim:
                case State.Dash:
                case State.Rally:
                    BossTick(dt, player);
                    break;
                case State.Call:
                    Face(toPlayer, GrowlTurn * dt);
                    if (distance > leash && !hunting) { BeginWander(); break; }
                    if (timer <= 0) BeginChase();
                    break;
                case State.Flee:
                    // 우두머리가 잡혔다: 굴에서 멀어지는 쪽으로 달아난다. 막히면 조금 틀어 계속 달아난다.
                    speed = Mathf.MoveTowards(speed, ChaseSpeed * FleeShare, ChaseSpeed / ChaseRamp * dt);
                    Face(heading, 360 * dt);
                    if (!Move(Flat(body.forward), speed * dt)) heading = Quaternion.Euler(0, Random.Range(-70f, 70f), 0) * heading;
                    if (timer <= 0) BeginWander();
                    break;
            }
            BossVisuals(dt);
            Animate(dt);
        }

        /// <summary>다른 동물에게 밀려도 되는지. 사람을 누르고 있거나 보스 기술을 쓰는 중에는 버틴다(IslandField.Separate).</summary>
        internal bool Yields => state != State.Pin && !InSkill;
        /// <summary>뛰어올라 몸이 땅에 없는 중.</summary>
        internal bool Airborne => state == State.Leap;

        // 노리는 사람이 물체에 막혀 있던 시간(초), 지금 포기하는 거리(m).
        float cut, leash = GiveUp;
        // 벽 부수기: 부순 시간, 막힌 채 부술 것을 못 찾은 시간(초).
        IslandField.GnawWatch gnaw;
        float gnawIdle;

        // 쫓던 사람이 물체에 막힌 채 GiveUpAfter초가 지나면 포기하고 돌아선다(12-23 사용자). 돌아 들어갈 길이 있으면 그 전에 다시 보인다.
        // 굴에 들어온 사람을 쫓는 우두머리(hunting)는 포기하지 않는다.
        void LoseBlocked(float dt, Vector3 player, Vector3 toPlayer)
        {
            if (Unaware || hunting) { cut = gnawIdle = 0; return; }
            if (state != State.Growl && state != State.Chase && state != State.Circle && state != State.Retreat && state != State.Call) return;
            cut = Sees(player, true) ? Mathf.Max(0, cut - 2 * dt) : cut + dt;
            if (cut < IslandField.GiveUpAfter) { gnawIdle = 0; return; }
            // 쫓던 사람이 벽·문 뒤로 들어갔으면 길을 막은 것을 부수러 간다(GDD 6-3, 하나에 20초. Chase·Bite).
            if (!Alpha && !island.Repels(player) && IslandField.Barred(body.position, player) && (gnawIdle += dt) < IslandField.GnawIdle)
            {
                cut = IslandField.GiveUpAfter;
                return;
            }
            cut = gnawIdle = 0;
            calm = IslandField.CalmAfter;
            BeginWander();
            heading = -Flat(toPlayer);
            timer = Random.Range(2f, 4f);
        }

        /// <summary>아직 아무도 알아채지 못한 상태.</summary>
        internal bool Unaware => state == State.Wander || state == State.Track || state == State.Howl;

        bool Notices(Vector3 player, float distance, bool running)
        {
            float scale = IslandField.SenseScale;
            if (distance > SightRange * scale) return false;
            var toPlayer = player - body.position; toPlayer.y = 0;
            bool heard = running && distance < HearRange * scale;
            if (!heard && Vector3.Angle(Flat(body.forward), toPlayer) > SightAngle) return false;
            // 나무·바위나 지은 것 너머의 사람은 보지도 듣지도 못한다(12-23 사용자).
            return Sees(player, false);
        }

        // 우두머리는 목책·벽을 부수고 가므로 길이 막힌 것은 보지 않는다. 이미 쫓는 중(chasing)이면 벽 뒤로 숨어도 부수러 간다.
        bool Sees(Vector3 player, bool chasing)
        {
            if (!Alpha) return island.Aware(body.position, .5f, player);
            Vector3 eye = body.position + Vector3.up * .5f, chest = player + Vector3.up * 1.2f;
            return chasing ? island.ClearLine(eye, chest) : island.InSight(eye, chest);
        }

        float wanderSpeed = WalkSpeed;

        void Wander(float dt)
        {
            // 늑대 굴 통을 든 사람 쪽으로 불렸다: 가까워질 때까지 달려간다. 가까우면 아래 평소 돌아다니기에서 알아채고 덤빈다.
            if (lure is Vector3 target)
            {
                var toLure = target - body.position; toLure.y = 0;
                if (toLure.magnitude > LureNear)
                {
                    moving = true;
                    heading = toLure;
                    timer = Mathf.Max(timer, .5f);
                    speed = wanderSpeed = ChaseSpeed * LureShare;
                    Face(heading, 360 * dt);
                    if (!Move(Flat(body.forward), wanderSpeed * dt)) heading = Quaternion.Euler(0, Random.Range(-70f, 70f), 0) * heading;
                    return;
                }
            }
            var leader = Pack?.Leader;
            if (leader != null && leader != this)
            {
                // 따라다니는 늑대: 우두머리 둘레 자기 자리에서 멀어지면 다가간다. 가까우면 그 자리에서 가볍게 서성인다.
                float angle = 140 + 80 * (Pack.IndexOf(this) % 2) * (Pack.IndexOf(this) > 1 ? -1 : 1);
                var spot = leader.Body.position + Quaternion.Euler(0, angle, 0) * Flat(leader.Body.forward) * (FollowGap * Scale / 1.5f);
                var toSpot = spot - body.position; toSpot.y = 0;
                float gap = toSpot.magnitude;
                if (gap > FollowGap * .6f)
                {
                    moving = true;
                    heading = toSpot;
                    wanderSpeed = (gap > FollowFar ? TrotSpeed : WalkSpeed * 1.3f) * Scale;
                    timer = Mathf.Max(timer, .5f);
                }
                else if (moving && timer > 1) timer = 1;
            }
            if (timer <= 0)
            {
                moving = !moving;
                if (moving)
                {
                    heading = Quaternion.Euler(0, Random.Range(-70f, 70f), 0) * heading;
                    // 우두머리는 영역 밖으로 나가면 영역 가운데 쪽으로 돌아온다. 불려 간 중(lure)에는 하지 않는다: 영역 가장자리 밖으로
                    // 불려 가면 "부른 쪽으로 달림(LureNear 밖) ↔ 영역 쪽으로 돌아섬(안)"이 매 프레임 번갈아 제자리에서 덜덜 떨고,
                    // 사람 쪽을 보지 못해 알아채지도 못했다(12-17 플레이 영상: 순찰 구역 가장자리에 선 사람 앞).
                    if (Pack != null && leader == this && lure == null)
                    {
                        var home = Pack.Home - body.position; home.y = 0;
                        // 고리 순찰(InnerRadius): 바깥에 닿으면 안쪽으로, 안쪽 원에 닿으면 바깥으로 비스듬히 돈다(가운데를 가로지르지 않음).
                        if (Pack.InnerRadius > 0)
                        {
                            float d = home.magnitude;
                            if (d > Pack.Radius * .7f - RingMargin) heading = Quaternion.Euler(0, Random.Range(-50f, 50f), 0) * home;
                            else if (d < Pack.InnerRadius + RingMargin) heading = Quaternion.Euler(0, Random.Range(-50f, 50f), 0) * -home;
                        }
                        else if (home.magnitude > Pack.Radius * .7f)
                            heading = Quaternion.Euler(0, Random.Range(-30f, 30f), 0) * home;
                    }
                    // 대부분 천천히 걷고, 가끔 속보로 이동한다.
                    wanderSpeed = (Random.value < .35f ? TrotSpeed : WalkSpeed * 1.1f) * Scale;
                    timer = Random.Range(3f, 7f);
                }
                else if (Random.value < HowlChance)
                {
                    state = State.Howl;
                    timer = HowlSeconds;
                    speed = 0;
                    crying = false;
                    return;
                }
                else timer = Random.Range(2f, 5f);
            }
            speed = moving ? wanderSpeed : 0;
            if (!moving) return;
            // 고리 순찰: 걷는 도중에 안쪽 원으로 들어서면 바로 바깥으로 꺾는다(속보는 한 번에 20m 넘게 가므로).
            // 불려 간 중(lure, 보스 거들기·순찰 지키기)에는 하지 않는다. 하면 굴 가까이 부른 자리에서 LureNear 경계를
            // 사이에 두고 "부름 쪽으로 달림 ↔ 바깥으로 꺾음"이 매 프레임 번갈아 제자리에서 덜덜 떤다.
            if (Pack != null && Pack.InnerRadius > 0 && leader == this && lure == null)
            {
                var away = body.position - Pack.Home; away.y = 0;
                if (away.magnitude < Pack.InnerRadius && Vector3.Dot(heading, away) < 0)
                    heading = Quaternion.Euler(0, Random.Range(-50f, 50f), 0) * away;
            }
            Face(heading, 90 * dt);
            if (Move(Flat(body.forward), wanderSpeed * dt)) return;
            // 막히면 다른 방향을 고른다.
            heading = Quaternion.Euler(0, Random.Range(90f, 270f), 0) * heading;
            timer = Mathf.Min(timer, .3f);
            moving = false;
        }

        // 바람결에 피 냄새를 맡으면 따라가기 시작한다(무리면 우두머리만, 나머지는 우두머리를 따라간다). 불려 가는 중(lure)에는 맡지 않는다.
        bool Smell()
        {
            if (smellWait > 0 || lure != null || Pack != null && Pack.Leader != this) return false;
            smellWait = SmellEvery;
            bool roams = !Alpha && (Pack == null || !Pack.Resident);
            trackTrail = null;
            if (!island.BloodScent(body.position, roams ? FarSmellRange : SmellRange, float.MaxValue, ref trackTrail, out trackPoint, out trackAge)
                && !(roams && island.CarcassScent(body.position, FarSmellRange, sniffed, SniffedGap, out trackPoint))) return false;
            state = State.Track;
            moving = true;
            sniffing = false;
            return true;
        }

        // 핏방울을 하나씩 더 새로운 쪽으로 따라가거나 사체로 간다. 가까워지면 코를 낮추고 속보보다 느리게.
        void Track(float dt)
        {
            if (sniffing)
            {
                speed = 0;
                if (timer <= 0) LeaveScent();
                return;
            }
            var to = trackPoint - body.position; to.y = 0;
            if (to.magnitude < SniffReach * Scale)
            {
                if (trackTrail == null)
                {
                    BeginSniff();
                    return;
                }
                if (!island.BloodScent(body.position, SmellRange, trackAge - .01f, ref trackTrail, out trackPoint, out trackAge))
                {
                    // 자국이 끊겼다.
                    LeaveScent();
                    return;
                }
                to = trackPoint - body.position; to.y = 0;
            }
            speed = (to.magnitude > TrackTrot ? TrotSpeed : TrackSpeed) * Scale;
            Face(to, 180 * dt);
            if (Move(Flat(body.forward), speed * dt)) return;
            // 사체의 몸이나 옆 물건에 막혔어도 이만큼 가까우면 다다른 것으로 본다.
            if (trackTrail == null && to.magnitude < SniffBlocked)
            {
                BeginSniff();
                return;
            }
            if (trackTrail == null && ++sniffFails >= SniffTries) Remember(trackPoint);
            LeaveScent();
        }

        void BeginSniff()
        {
            Remember(trackPoint);
            sniffing = true;
            timer = SniffSeconds;
            speed = 0;
        }

        void Remember(Vector3 point)
        {
            sniffFails = 0;
            if (sniffed.Count >= SniffedMax) sniffed.RemoveAt(0);
            sniffed.Add(point);
        }

        void LeaveScent()
        {
            sniffing = false;
            BeginWander();
            smellWait = SmellEvery * 5;
        }

        // 무리의 다른 늑대가 막 물었다: 생존자 둘레를 돌며 기다렸다가 다시 달려든다.
        void Circle(float dt, Vector3 player, Vector3 toPlayer, float distance, bool sheltered)
        {
            if (sheltered) { BeginGrowl(GrowlAgain); return; }
            if (distance > leash) { BeginWander(); return; }
            var round = Vector3.Cross(Vector3.up, Flat(toPlayer)) * circleSide;
            // 반지름을 유지하도록 안쪽·바깥쪽으로 조금 기운다.
            var way = round + Flat(toPlayer) * Mathf.Clamp((distance - CircleRadius * Scale / 1.5f) * .5f, -.7f, .7f);
            speed = TrotSpeed * Scale;
            Face(way, 360 * dt);
            if (!Move(Flat(body.forward), speed * dt)) circleSide = -circleSide;
            if (timer <= 0) BeginChase();
        }

        void Chase(float dt, Vector3 player, float distance)
        {
            if (hunting) timer = Mathf.Max(timer, 1);
            if (distance > leash && !hunting || timer <= 0) { BeginWander(); return; }
            if (island.Repels(player)) { BeginGrowl(GrowlAgain); return; }
            // 우두머리는 앞을 막은 목책·벽·가구를 물어뜯어 부순다(12-23 사용자). 사람보다 뒤에 있는 것은 그대로 둔다.
            // 보통 늑대는 돌아 들어갈 길을 찾다가 계속 막히면(cut) 부순다.
            if ((Alpha || cut >= IslandField.GiveUpAfter) && IslandField.FindSmash(body.position, player - body.position, Mathf.Min(SmashReach, distance), out _, out _))
            {
                BeginBite(player);
                smashing = true;
                gnawIdle = 0;
                return;
            }
            // 굴 우두머리(보스)는 거리에 맞는 패턴(덮치기·휩쓸기·돌진)을 쓴다.
            if (TryBossSkill(player, distance)) return;
            speed = Mathf.MoveTowards(speed, ChaseSpeed, ChaseSpeed / ChaseRamp * dt);
            var want = Flat(player - body.position);
            heading = Vector3.RotateTowards(Flat(body.forward), want, ChaseTurn * Mathf.Deg2Rad * dt, 0);
            Face(heading, 720 * dt);
            if (!Move(heading, speed * dt))
            {
                // 나무·바위에 막히면 잠깐 물러났다 다시 노린다.
                state = State.Retreat;
                timer = RetreatSeconds * .6f;
                return;
            }
            var gap = player - Nose; gap.y = 0;
            if (gap.magnitude >= BiteStart) return;
            // 벽·목책 너머로는 물지 않고 돌아 들어갈 길을 찾는다(12-22).
            if (island.WallBetween(body.position, player)) return;
            // 무리면 한 번에 한 마리만 문다. 다른 늑대가 막 물었으면 둘레를 돈다.
            if (Pack != null && !Pack.CanBite) { BeginCircle(); return; }
            if (Pack != null) Pack.LastBite = Time.time;
            BeginBite(player);
        }

        // 다가가기를 마치고 발을 디딜 때가 됐는지.
        void PlantBite()
        {
            if (bitePlant < 0 && (speed < PlantSpeed || biteTime >= PlantBy)) bitePlant = biteTime;
        }

        // 물기 직전: 달리던 걸음으로 다가가며 멈출 자리에 맞춰 속도를 줄인다. 발을 디딘 뒤에는 움직이지 않는다.
        void RunIn(float dt, Vector3 player)
        {
            Face(Flat(player - body.position), 180 * dt);
            if (bitePlant < 0)
            {
                var gap = player - Nose; gap.y = 0;
                float left = smashing ? 0 : Mathf.Clamp(gap.magnitude - BiteReach * .5f, 0, lungeLeft);
                speed = Mathf.Min(Mathf.MoveTowards(speed, ChaseSpeed, ChaseSpeed / ChaseRamp * dt), Mathf.Sqrt(2 * BiteBrake * left));
                PlantBite();
            }
            if (bitePlant >= 0)
            {
                speed = 0;
                velocity = Vector3.zero;
                return;
            }
            float step = Mathf.Min(speed * dt, lungeLeft);
            lungeLeft -= step;
            // 막히면 그 자리에서 문다.
            if (!Move(Flat(body.forward), step)) speed = 0;
        }

        // ATTACK 클립에서 지금 보일 때(초). 발을 디딘 뒤 남은 시간에 맞춰 턱이 BiteMoment에 닫히게 한다.
        float BiteClipTime()
        {
            if (Alpha || biteTime >= BiteMoment) return biteTime;
            float from = Mathf.Max(0, BiteMoment - (BiteMoment - bitePlant) * WindupRate);
            return Mathf.Lerp(from, BiteMoment, Mathf.InverseLerp(bitePlant, BiteMoment, biteTime));
        }

        void Bite(float dt, Vector3 player)
        {
            biteTime += dt;
            if (biteTime < BiteMoment && !Alpha) RunIn(dt, player);
            else if (biteTime < BiteMoment)
            {
                // 턱이 닫힐 때까지 앞으로 몸을 날린다. 주둥이가 이미 닿을 만큼 가까우면 더 나가지 않는다.
                var gap = player - Nose; gap.y = 0;
                float step = !smashing && gap.magnitude > BiteReach * .5f ? LungeSpeed * dt : 0;
                speed = step > 0 ? LungeSpeed : 0;
                Face(Flat(player - body.position), 180 * dt);
                if (step > 0) Move(Flat(body.forward), step);
            }
            else
            {
                speed = Mathf.MoveTowards(speed, 0, 12 * dt);
                if (!bitten)
                {
                    bitten = true;
                    if (smashing)
                    {
                        if (Alpha || gnaw.Strike(clock)) IslandField.Smash(body.position, heading, SmashReach);
                        else IslandField.ChipWall(body.position, heading, SmashReach);
                        return;
                    }
                    var nose = Nose;
                    var gap = player - nose; float up = gap.y; gap.y = 0;
                    if (gap.magnitude < BiteReach && Mathf.Abs(up) < BiteHeight)
                    {
                        if (PinAttacks && pinWait <= 0 && island.TryPin(this, player))
                        {
                            BeginPin(player);
                            return;
                        }
                        island.Gore(body.position, Flat(body.forward) * BitePush, BiteDamage, player);
                    }
                }
            }
            if (biteTime < AttackSeconds) return;
            // 등을 돌리지 않고 그 자리에서 노려보며 으르렁거리다 다시 달려든다. 문 뒤 멈춰 있는 시간은 12-17에 절반으로.
            BeginGrowl(GrowlAgain * .5f);
        }

        void BeginPin(Vector3 player)
        {
            state = State.Pin;
            pinTime = 0;
            pinBites = 0;
            speed = 0;
            push = Vector3.zero;
            pinDir = Flat(player - body.position);
        }

        // 생존자 위에 올라탄 채 물어뜯는다. 제압이 풀렸으면(IslandField가 정함) 다시 노린다.
        void Pin(float dt, Vector3 player)
        {
            if (!island.PinnedBy(this))
            {
                BeginGrowl(GrowlAgain);
                return;
            }
            pinTime += dt;
            // 생존자 몸 위로 올라선다(지면 판정 없이 생존자 발 높이에 맞춤).
            float scale = body.lossyScale.z;
            Vector3 stand, forward;
            if (island.PinTarget(this, out var feet, out var face, out var axis))
            {
                forward = axis;
                stand = face + axis * ((PinFaceGap - Snout.z) * scale);
                stand.y = feet.y;
            }
            else
            {
                forward = pinDir;
                stand = player - pinDir * (PinStand * scale);
            }
            body.position = Vector3.Lerp(body.position, stand, 1 - Mathf.Exp(-6 * dt));
            body.rotation = Quaternion.Slerp(body.rotation, Quaternion.LookRotation(forward), 1 - Mathf.Exp(-6 * dt));
            velocity = Vector3.zero;
            // 매 주기 턱이 닫히는 순간 한 번 문다.
            int bites = Mathf.FloorToInt((pinTime - BiteMoment) / PinBiteEvery) + 1;
            if (bites > pinBites)
            {
                pinBites = bites;
                island.PinBite(this, PinBiteDamage);
            }
        }

        /// <summary>제압이 끝남. thrown이면 생존자가 밀쳐냈다: away(생존자 → 늑대) 쪽으로 날아가 휘청인다.</summary>
        public void ReleasePin(bool thrown, Vector3 away)
        {
            if (Dead || state != State.Pin) return;
            pinWait = PinCooldown;
            if (!thrown)
            {
                BeginGrowl(GrowlAgain);
                return;
            }
            state = State.Thrown;
            timer = ThrownSeconds;
            speed = 0;
            // Pushed와 같은 감속으로 ThrowDistance만큼 가는 처음 속도.
            float slow = 2 * HitPush / (HitPushSeconds * HitPushSeconds);
            push = Flat(away) * Mathf.Sqrt(2 * slow * ThrowDistance);
            flash.Trigger(.22f);
        }

        // 맞아서 밀려나는 중이면 한 프레임만큼 옮긴다. 나무·바위에 막히면 멈춘다.
        void Pushed(float dt)
        {
            if (push.sqrMagnitude < 1e-4f) return;
            if (!Move(push.normalized, push.magnitude * dt, false)) push = Vector3.zero;
            push = Vector3.MoveTowards(push, Vector3.zero, 2 * HitPush / (HitPushSeconds * HitPushSeconds) * dt);
        }

        void Face(Vector3 way, float maxDegrees)
        {
            way.y = 0;
            if (way.sqrMagnitude < 1e-4f) return;
            var up = body.up;
            var flat = Flat(body.forward);
            var turned = Vector3.RotateTowards(flat, way.normalized, maxDegrees * Mathf.Deg2Rad, 0);
            body.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(turned, up), up);
        }

        // 지면을 따라 way로 distance만큼 옮긴다. 멧돼지와 같은 지형 판정(BoarStep)을 쓰고,
        // 바위·물가에 막히면 비껴 돌아간다(IslandField.SteerStep, 12-11). 어디로도 못 가면 false.
        // 맞아 밀려날 때(steer = false)는 비끼지 않고 멈춘다.
        bool Move(Vector3 way, float distance, bool steer = true)
        {
            if (distance <= 0) { velocity = Vector3.zero; return true; }
            // 나무 둘레(판다누스 뿌리·갈래 등, IslandField.ForkAway) 안에 들어가 있으면 가려던 쪽 대신 먼저 바깥으로 나온다(12-17 사용자: 모든 짐승이 갈래에 걸림).
            if (steer && island.ForkAway(body.position, body.forward, out var forkOut)) way = forkOut;
            distance *= island.DugPace(body.position, way);
            bool stepped = island.BoarStep(body.position, way, distance, out var next, out var normal);
            var used = way;
            // 불 곁으로는 들어가지 않는다(이미 안에 있으면 빠져나갈 수 있게 막지 않음). 끼인 것이 아니므로 빼내기 시간은 세지 않는다.
            // 불 때문에 막힌 것은 돌아 들어가지 않고 예전처럼 멈춘다(불가를 빙 돌며 다가오지 않게).
            if (stepped && island.Repels(next) && !island.Repels(body.position))
            {
                velocity = Vector3.zero;
                return false;
            }
            if (steer)
                stepped = island.SteerStep(body.position, way, distance, ref steerSide, true, out next, out normal, out used);
            if (!stepped)
            {
                velocity = Vector3.zero;
                stuck += Time.deltaTime;
                if (stuck > StuckSeconds && island.Unwedge(body.position, out var free, out var n))
                {
                    stuck = 0;
                    body.position = free;
                    normal = n;
                }
                return false;
            }
            stuck = 0;
            // 나무 사이 오목한 곳에서 왔다 갔다만 하면 반대쪽으로 돌아가 보고, 그래도 안 되면 빼낸다.
            if (steer && island.Stalled(ref stall, next, ref steerSide) && island.Unwedge(next, out var away, out var awayUp))
            {
                next = away;
                normal = awayUp;
            }
            island.DugContour(ref next, ref normal, used);
            next = island.EaseStep(body, island.Afloat(next));
            float dt = Time.deltaTime;
            velocity = dt > 0 ? (next - body.position) / dt : Vector3.zero;
            float travel = Vector3.Distance(next, body.position);
            travelSpeed = dt > 0 ? travel / dt : 0;
            Advance(travel);
            body.position = next;
            // 경사를 절반만 따라 기운다(몸이 길어서 지면 법선을 그대로 쓰면 너무 기울어 보인다). 비껴 간 쪽으로 몸을 돌린다.
            var up = Vector3.Slerp(Vector3.up, normal, .5f);
            var facing = steer ? Vector3.RotateTowards(Flat(body.forward), Flat(used), SteerTurn * Mathf.Deg2Rad * dt, 0) : Flat(body.forward);
            body.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(facing, up), up);
            return true;
        }

        // 걸음 박자를 움직인 거리만큼 넘긴다. 한 주기 거리는 지금 섞인 걸음들의 가중 평균.
        void Advance(float travel)
        {
            float total = walk + trot + gallop;
            float stride = total > .01f ? (walk * WalkStride + trot * RunStride + gallop * GallopStride) / total : WalkStride;
            float step = travel / (stride * Scale);
            if (travel > 0 && total > .01f) step = Mathf.Max(step, gallop / total * gallopMinRate * Time.deltaTime);
            phase = Mathf.Repeat(phase + step, 1);
        }

        void Animate(float dt)
        {
            // 속도(모델 크기 1 기준으로 나눔)로 걸음을 고른다: 0.8m/s까지 걷기, 1.8m/s부터 속보, 2.4~3.8m/s 사이에서 질주로 넘어간다.
            // 추격 최고 속도(7m/s ÷ 1.5 ≈ 4.7)에서는 질주만 보이게 한다. 속보와 질주는 발 박자가 달라 섞이면 발이 미끄러진다.
            float moved = speed > .05f && travelSpeed > .05f ? 1 : 0;
            float pace = speed / Scale;
            float toTrot = Mathf.InverseLerp(.8f, 1.8f, pace), toGallop = Mathf.InverseLerp(2.4f, 3.8f, pace);
            float blend = dt * 6;
            walk = Mathf.MoveTowards(walk, moved * (1 - toTrot), blend);
            trot = Mathf.MoveTowards(trot, moved * toTrot * (1 - toGallop), blend);
            gallop = Mathf.MoveTowards(gallop, moved * toGallop, blend);

            // 한 번 하는 동작. 바뀔 때는 이전 동작을 잠깐 빼고 새 동작을 넣는다.
            int clip = -1;
            float time = 0;
            if (!BossClip(out clip, out time))
            switch (state)
            {
                case State.Growl: clip = GrowlClip; time = Mathf.Repeat(clock / growlLoop, 1); break;
                case State.Bite:
                    // 다가가는 동안(발을 딛기 전)은 달리는 걸음을 그대로 보인다.
                    if (Alpha || bitePlant >= 0) { clip = AttackClip; time = BiteClipTime() / AttackSeconds; }
                    break;
                case State.Flinch: clip = HitClip; time = (1 - Mathf.Clamp01(timer / HitSeconds)) * hitSpan; break;
                case State.Howl: clip = HowlClip; time = 1 - Mathf.Clamp01(timer / HowlSeconds); break;
                case State.Call: clip = HowlClip; time = 1 - Mathf.Clamp01(timer / CallSeconds); break;
                case State.Thrown: clip = HitClip; time = Mathf.Clamp01((ThrownSeconds - timer) / HitSeconds) * hitSpan; break;
                case State.Pin:
                    // 한 주기: ATTACK 한 번, 남는 시간은 으르렁.
                    float cycle = Mathf.Repeat(pinTime, PinBiteEvery);
                    if (cycle < AttackSeconds) { clip = AttackClip; time = cycle / AttackSeconds; }
                    else { clip = GrowlClip; time = Mathf.Repeat(clock / growlLoop, 1); }
                    break;
            }
            float fade = dt * (state == State.Flinch || state == State.Bite || state == State.Thrown || state == State.Pin ? 20 : 8);
            if (clip < 0 || clip != actClip && actWeight > 0)
            {
                // 동작이 없거나 다른 동작으로 바뀌는 중: 먼저 지금 것을 뺀다.
                actWeight = Mathf.MoveTowards(actWeight, 0, fade * 1.5f);
                if (actClip == GrowlClip) actTime = Mathf.Repeat(clock / growlLoop, 1);
                if (clip >= 0 && actWeight <= 0) actClip = clip;
            }
            else
            {
                actClip = clip;
                actTime = time;
                actWeight = Mathf.MoveTowards(actWeight, 1, fade);
            }
            motion.Act(actClip, actTime, actWeight);
            motion.Pose(clock, phase, walk, trot, gallop);
        }

        /// <summary>맞은 몸을 잠깐 하얗게 깜빡인다. 맞힌 사람 화면에서 부른다(IslandField.HitAnimal).</summary>
        public void Flash() => flash.Trigger(.22f);

        public void Dispose()
        {
            motion.Dispose();
            flash.Dispose();
            wound.Dispose();
            DisposeBoss();
        }
    }
}
