using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 첫 적대 동물. 숲을 천천히 돌아다니다 생존자를 발견하면 머리를 숙이고 앞발을 구른 뒤(피할 틈) 곧게 돌진한다.
    // 돌진은 출발할 때 방향을 정하고 거의 꺾지 않아서, 옆으로 비키면 지나쳐 미끄러지고 숨을 고른다.
    // 화살을 맞으면 도망 대신 바로 돌진하고, 체력이 다하면 RatRagdoll처럼 뼈 랙돌로 쓰러진다. 손질은 쓰러진 자리에서만 한다.
    // 모델·모션은 Animal pack deluxe 멧돼지(Resources/Hunting/Models/Pack/Boar, preview/animal 12-15. 예전 코드 모델은 FieldBoar.fbx).
    // 팩 멧돼지는 몸길이가 1.9m 가까이 되어서 0.8배로 줄인다. 질주는 RUN. 앞발 구르기 클립이 없어 경계 때는 서서 노려보기만 하고,
    // ATTACK(머리 치켜들기)은 돌진하다 생존자에게 닿을 때 들이받는 동작으로 쓴다(12-15 사용자 요청).
    public sealed class FieldBoar : System.IDisposable
    {
        enum State { Wander, Alert, Charge, Skid, Recover, Flinch, Dead }

        // 체력: 몸통 화살 1, 머리 화살 2.
        public static int MaxHealth => AnimalWound.SheetHealth(3001, 90);
        // 발견: 앞쪽 SightAngle(좌우 합 120°) 안 SightRange, 또는 HearRange 안에서 뛰고 있으면 알아챈다. GiveUp보다 멀어지면 포기.
        const float SightRange = 18, SightAngle = 60, HearRange = 10, GiveUp = 25;
        // 경계(앞발 구르기) 시간, 그동안 생존자 쪽으로 도는 속도(도/초).
        const float AlertSeconds = .8f, AlertTurn = 300;
        // 돌진: 최고 속도, 거기까지 걸리는 시간, 돌진 중 꺾는 속도(도/초), 최대 거리.
        const float ChargeSpeed = 7, ChargeRamp = .4f, ChargeTurn = 25, ChargeReach = 25;
        // 생존자를 이만큼 지나치면 돌진을 끝내고 SkidDistance 동안 미끄러지며 선다. 그 뒤 RecoverSeconds 숨 고르기(GDD 6-3: 1.5초).
        const float Overshoot = 1.5f, SkidDistance = 3, RecoverSeconds = 1.5f;
        // 나무·바위에 들이받으면 더 오래 멍하다.
        const float StunSeconds = 2.5f;
        // 박치기 바위 유도(GDD 4-1, 12-16): 돌진하다 주둥이가 바위 둘레 RamCommit(m) 안에 들어왔을 때 생존자가 아직 바위 둘레
        // RamLureNear(m) 안에 있으면(바위 앞에서 기다리는 중), 그때부터 바위를 노려 끝까지 달려 들이받는다. 생존자가 막판에 비켜도 박는다(간발의 차).
        // 그보다 먼저 멀리 비켰으면 생존자를 따라 꺾고 바위는 비껴 간다(우연히 박지 않음). 앞쪽 RamAngle° 안의 바위만 본다.
        // 주둥이에서 바위 둘레까지 RamReach(m) 안이면 닿은 것. 노린 뒤로는 바위 쪽으로 RamLockTurn(°/초)까지 꺾는다.
        const float RamCommit = 6, RamLureNear = 3, RamAngle = 40, RamReach = .8f, RamLockTurn = 240;
        // 노린 바위 가운데(null이면 생존자를 쫓는 보통 돌진).
        Vector3? ramLock;
        // 들이받기 판정: 머리를 치켜드는 동안(TossHitFrom~TossHitTo)에만, 몸 앞 GoreAngle° 안에서 주둥이에서 생존자까지 평면 거리와 높이 차로 본다.
        // 예전에는 동작과 상관없이 주둥이 둘레에 있기만 하면 맞아서, 붙어 있으면 몸만 돌려도 다쳤다(12-23 사용자).
        const float GoreReach = .9f, GoreHeight = 1.2f, GoreAngle = 40;
        // 밀려나는 비율(1 = 4m). 처음에는 1이었는데 너무 심해서 1.6m로 줄였다(12-23 사용자).
        const float GorePush = .4f;
        // 들이받은 뒤 밀려난 생존자를 뚫고 가지 않게 이 빠르기(m/s)로 줄여 선다.
        const float GoreStop = 2.5f;
        public const float GoreDamage = 25;
        // 맞았을 때 멈칫하는 시간(12-23 사용자: 0.3초에서 늘림). 멈칫하는 중에 또 맞아도 처음부터 다시 세지 않는다(빠른 무기로 계속 묶이지 않게).
        const float FlinchSeconds = .5f;
        // 쉬거나 노려보던 중에 맞았으면, 멈칫한 뒤 돌진하기까지 더 쉴 시간(초). 때리면 오히려 빨리 덤비던 것을 막는다(12-23 사용자).
        float rest;
        // 들이받기(ATTACK, 21프레임): 머리를 숙였다가 TossHitFrom~TossHitTo초에 치켜든다(Blender에서 머리 뼈 높이로 잼).
        // 닿을 때 머리가 올라가게, 지금 빠르기로 달려 그 시간 뒤에 닿을 거리에서 시작한다. 한 번 돌진에 한 번만 한다.
        // 대머리 멧돼지는 HEADBUTT(1.3초, 0.45~0.7초에 받음)를 머리를 웅크린 TossFrom초부터 튼다.
        readonly float TossSeconds = .7f, TossFrom = 0, TossHitFrom = .19f, TossHitTo = .4f;
        // 이미 붙어 있으면 주둥이가 이만큼(m) 앞에 온 뒤로는 더 밀고 들어가지 않고 제자리에서 치켜든다.
        const float TossStand = .35f;
        // 이번 돌진에 머리를 치켜들었는지.
        bool tossed;
        // 대머리 멧돼지(박치기 바위 서식지, 12-17)는 바위를 들이받으면 ROCK_HIT_STAGGER(5.2초, 이마가 0.63초에 닿음)를 닿은 순간부터 튼다.
        // 그동안이 멍한 시간이다. 비틀거리는 동안은 움직이지 않는다.
        const float StaggerSeconds = 5.2f, StaggerContact = .63f;
        float stagger = -1;
        bool Staggering => stagger >= 0;
        // 생존자가 쓰러져 있으면 이 시간 동안 관심을 끄고 돌아다닌다.
        const float CalmSeconds = 6;
        // 걷기 속도와 걸음 한 주기에 나가는 거리(m). 팩 WALK 0.93초·0.93m, RUN 0.47초·1.38m(Blender에서 앞발이 땅을 미는 거리로 잼) × Fit.
        const float WalkSpeed = 1.2f;
        readonly float WalkStride = .93f * Fit, GallopStride = 1.38f * Fit;
        // 팩 모델 크기 비율(몸 크기는 1).
        const float Fit = .8f;
        // 모델 기준(크기 1, 미터) 화살 판정 캡슐: 엉덩이~주둥이와 두께. 머리 판정은 주둥이에서 HeadReach 안.
        readonly Vector3 Rump = PackBodies.Boar.rump * Fit, Snout = PackBodies.Boar.snout * Fit;
        readonly float BodyRadius = PackBodies.Boar.bodyRadius * Fit, HeadReach = PackBodies.Boar.headReach * Fit;
        // 죽을 때 랙돌에 더하는 것: 달리던 속도 유지 비율, 화살 방향 밀기, 구르기(라디안/초), 충격.
        const float KeptSpeed = .6f, KnockSpeed = .6f, RollSpin = 2.5f, KnockImpulse = 25;
        const float StuckSeconds = 2;
        // 생존자가 깊은 연못 물(짐승이 못 들어감)에 있으면 돌진하지 않고 물가(ShoreWait m 안)까지 와서 앞발을 구르며 기다린다.
        // IslandField.ShoreGiveUp(낮 30초·밤 45초) 넘게 기다리면 포기하고 WaterCalmSeconds 동안 다시 노리지 않는다(12-15, 연못이 무적 자리가 되지 않게).
        const float ShoreWait = 2.5f, WaterCalmSeconds = 25;
        float besiege;
        // 맞고 살아남으면 맞은 방향으로 HitPush(m)만큼 HitPushSeconds 동안 밀려난다(처음이 가장 빠르고 줄어듦).
        const float HitPush = .5f, HitPushSeconds = .2f;

        readonly IslandField island;
        readonly Transform body;
        readonly FieldMotion motion;
        readonly HitFlash flash;
        readonly IAnimalRagdoll ragdoll;
        // 들이받기 동작 진행 시간(초, 안 하면 -1)과 섞는 비율.
        float toss = -1, tossWeight;
        State state = State.Wander;
        Vector3 heading, velocity, push;
        float timer, clock, phase, speed, walk, gallop, travelled, calm, stuck;
        // 막혀서 비껴 갈 때 지난번 고른 쪽(IslandField.SteerStep), 비껴 간 쪽으로 몸을 돌리는 빠르기(°/초).
        float steerSide;
        // 걷는데도 나아가지 못하는 제자리걸음 감지(IslandField.Stalled).
        IslandField.StallWatch stall;
        // 거닐다 가려는 쪽이 몸 방향과 이만큼(°) 넘게 다르면 걷지 않고 제자리에서 TurnInPlace(°/초)로 먼저 돈다.
        const float TurnFirstAngle = 30, TurnInPlace = 180;
        const float SteerTurn = 360f;
        bool moving, settled;

        // 체력과 출혈(AnimalWound). 출혈로 줄었다가 저절로 차므로 소수다.
        readonly AnimalWound wound;
        /// <summary>박치기 바위 서식지의 대머리 멧돼지(CastEmber 대머리 멧돼지 R2 모델).</summary>
        public bool Bald { get; }
        public float Health => wound.Health;
        public bool Bleeding => wound.Bleeding;
        public bool Dead => state == State.Dead;
        // 땅에 쓰러진 몸(손질할 수 있음). 멧돼지는 허리에 매달지 않는다.
        public bool Lying => Dead;
        public bool Hostile => state == State.Alert || state == State.Charge || state == State.Flinch;
        public Transform Body => body;
        public Vector3 Tail => body.TransformPoint(Rump);
        public Vector3 Nose => body.TransformPoint(Snout);
        public float Radius => BodyRadius * body.lossyScale.z;
        public Vector3 Center => ragdoll.Center;

        /// <summary>쓰러져 얼어 있는 몸 밑을 팠을 때(12-11): 몸을 깨워 구덩이로 떨어지게 한다. 멈추면 Tick이 다시 얼린다.</summary>
        public void Unsettle()
        {
            if (!Lying || !settled) return;
            settled = false;
            ragdoll.Wake();
        }
        public Transform Nearest(Vector3 point) => ragdoll.Nearest(point);

        // ---- 로컬 멀티: 참가자 화면에서는 방장이 보낸 위치를 따라가기만 한다(IslandField.Net.cs).
        public long NetId { get; set; }

        /// <summary>방장: 참가자 화면에 보낼 동작 번호(1 = 비틀거림, 2 = 머리 치켜들기)와 출혈 여부.</summary>
        public byte Act => wound.WriteAct((byte)(Staggering ? 1 : toss >= 0 ? 2 : 0));

        byte netAct;

        /// <summary>참가자: 방장 멧돼지의 출혈 여부(핏자국)와 바위에 박고 비틀거리는지, 머리를 치켜드는지.</summary>
        public void SetAct(byte act)
        {
            byte now = wound.ReadAct(act);
            if (now == 1 && !Staggering && Bald) stagger = StaggerContact;
            // 바뀔 때만 시작한다(이 화면에서 먼저 끝나도 다시 틀지 않게).
            if (now == 2 && netAct != 2) toss = TossFrom;
            netAct = now;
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

        /// <summary>살아 있는 동안 Tick 대신 부른다. 움직인 속도로 걷기·질주 애니메이션을 고른다.</summary>
        public void Follow(float dt)
        {
            flash.Tick(dt);
            wound.Tick(dt, body.position, !Dead);
            if (Dead || dt <= 0) return;
            clock += dt;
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
            phase = Mathf.Repeat(phase + travel / (Mathf.Lerp(WalkStride, GallopStride, gallop) * body.lossyScale.z), 1);
            Animate(dt, 0);
        }

        /// <summary>방장이 "죽었다"고 알려 왔을 때(참가자 화면). 체력과 상관없이 쓰러진다.</summary>
        public void KillNow(Vector3 blow, Vector3 point)
        {
            if (Dead) return;
            Kill(blow, point);
        }

        /// <summary>서식지에 사는 멧돼지면 머무는 곳의 가운데와 반지름. null이면 떠도는 멧돼지.</summary>
        public Vector3? Home { get; set; }
        public float HomeRadius { get; set; }

        // bald: model이 대머리 멧돼지(Hunting/Models/BaldBoar)다. 원래 크기(길이 1.74m) 그대로 쓴다.
        public FieldBoar(IslandField island, Transform body, GameObject model, PhysicsMaterial surface, bool bald = false)
        {
            this.island = island;
            this.body = body;
            Bald = bald;
            // 첫 클립이 뼈를 움직이기 전에 만들어야 관절 한계가 기본 자세에 맞는다.
            if (bald)
            {
                // 걸음은 설명서 값: WALK 1초에 0.729m, RUN 0.6초에 1.566m(초당 2.61m).
                var p = PackBodies.BaldBoar;
                WalkStride = .729f;
                GallopStride = 1.566f;
                Rump = p.rump;
                Snout = p.snout;
                BodyRadius = p.bodyRadius;
                HeadReach = p.headReach;
                TossSeconds = 1.3f;
                TossFrom = .25f;
                TossHitFrom = .47f;
                TossHitTo = .72f;
                PackBodies.FaceForward(body, model.transform, "Pelvis", "Head");
                ragdoll = new PackRagdoll(model.transform, surface, p.parts, "bald boar", body);
                motion = new FieldMotion(model, "BaldBoar", "IDLE", "WALK", "RUN", "HEADBUTT", "ROCK_HIT_STAGGER");
            }
            else
            {
                model.transform.localScale = Vector3.one * Fit;
                PackBodies.FaceForward(body, model.transform, PackBodies.Boar);
                ragdoll = new PackRagdoll(model.transform, surface, PackBodies.Boar.parts, "boar");
                motion = new FieldMotion(model, PackModels.Folder(PackSpecies.Boar), "IDLE", "WALK", "RUN", "ATTACK");
            }
            heading = Flat(body.forward);
            clock = Random.Range(0f, 2f);
            timer = Random.Range(.5f, 2f);
            flash = new HitFlash(model, new Color(1, 1, 1, .85f));
            wound = new AnimalWound(island, MaxHealth);
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }

        // 화살에 맞음. 머리면 2, 몸통이면 1. 체력이 남으면 멈칫한 뒤 쏜 쪽으로 돌진한다(쉬던 중이면 남은 만큼 마저 쉬고). 죽었으면 true.
        public bool Hit(Vector3 blow, Vector3 point, float damage = 1)
        {
            if (Dead) return false;
            bool headShot = (point - Nose).sqrMagnitude < HeadReach * HeadReach * body.lossyScale.z * body.lossyScale.z;
            if (wound.Hurt((headShot ? 2 : 1) * damage))
            {
                Kill(blow, point);
                return true;
            }
            calm = 0;
            push = Flat(blow) * (2 * HitPush / HitPushSeconds);
            // 바위에 박고 비틀거리는 동안은 맞아도 멍한 채로 있다(사냥할 틈).
            if (state != State.Charge && state != State.Flinch && !Staggering)
            {
                float left = state == State.Skid ? RecoverSeconds + AlertSeconds : state == State.Recover ? Mathf.Max(0, timer) + AlertSeconds
                    : state == State.Alert ? timer : 0;
                rest = Mathf.Max(0, left - FlinchSeconds);
                state = State.Flinch;
                timer = FlinchSeconds;
                moving = false;
                speed = 0;
            }
            return false;
        }

        void Kill(Vector3 blow, Vector3 point)
        {
            state = State.Dead;
            wound.Kill();
            settled = false;
            motion.Stop();
            var way = blow.normalized;
            float across = Vector3.Dot(way, body.right);
            float side = Mathf.Abs(across) > .3f ? -Mathf.Sign(across) : Random.value < .5f ? -1 : 1;
            ragdoll.Drop(velocity * KeptSpeed + Flat(way) * KnockSpeed, body.forward * (side * RollSpin), point, way * KnockImpulse);
        }

        // 근처에 화살이 떨어짐. 멧돼지는 도망가지 않고 그쪽을 경계한다.
        public void Scare()
        {
            if (state == State.Wander && calm <= 0) BeginAlert();
        }

        void BeginAlert()
        {
            state = State.Alert;
            timer = AlertSeconds;
            moving = false;
            speed = 0;
        }

        void BeginCharge(Vector3 player)
        {
            state = State.Charge;
            heading = Flat(player - body.position);
            travelled = 0;
            tossed = false;
            ramLock = null;
            speed = Mathf.Max(speed, 1);
        }

        void EndCharge(bool crashed)
        {
            state = crashed ? State.Recover : State.Skid;
            timer = crashed ? StunSeconds : RecoverSeconds;
            if (crashed) speed = 0;
            ramLock = null;
        }

        // player: 생존자 발 위치. running: 뛰는 중(소리로 알아챔). targetable: 생존자를 때릴 수 있는 상태(쓰러져 있지 않음).
        // 들이받으면 IslandField.Gore가 체력과 넉백을 처리한다.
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
            Pushed(dt);
            if (!targetable && state != State.Charge && state != State.Skid && calm <= 0)
            {
                // 쓰러진 생존자는 더 공격하지 않고 잠시 관심을 끈다.
                calm = CalmSeconds;
                state = State.Wander;
                timer = 0;
            }
            var toPlayer = player - body.position; toPlayer.y = 0;
            float distance = toPlayer.magnitude;
            float action = 0;
            // 밤에는 GiveUp보다 멀리서도 알아채므로, 그때는 한 번 가까워질 때까지 알아챈 거리만큼 봐준다.
            leash = Unaware ? Mathf.Max(GiveUp, SightRange * IslandField.SenseScale + 5) : Mathf.Max(GiveUp, Mathf.Min(leash, distance + 5));
            if (state == State.Wander) cut = gnawIdle = 0;
            switch (state)
            {
                case State.Wander:
                    if (calm <= 0 && targetable && Notices(player, distance, running)) { BeginAlert(); break; }
                    Wander(dt);
                    break;
                case State.Alert:
                    Face(toPlayer, AlertTurn * dt);
                    // 경계: 머리 치켜들기는 들이받을 때 쓰므로 여기서는 노려보기만 한다.
                    if (distance > leash) { besiege = 0; state = State.Wander; timer = 0; break; }
                    // 물체에 막힌 사람: 잠깐 노려보다가 포기하고 돌아선다(12-23 사용자).
                    cut = Sees(player, true) ? Mathf.Max(0, cut - 2 * dt) : cut + dt;
                    // 쫓던 사람이 벽·문 뒤로 들어갔으면 길을 막은 것을 부순다(GDD 6-3, 하나에 20초).
                    if (cut >= IslandField.GiveUpAfter && GnawWall(dt, player, toPlayer, distance)) break;
                    if (cut >= IslandField.GiveUpAfter)
                    {
                        gnawIdle = 0;
                        calm = IslandField.CalmAfter;
                        besiege = 0;
                        state = State.Wander;
                        moving = true;
                        heading = -Flat(toPlayer);
                        timer = Random.Range(2f, 4f);
                        break;
                    }
                    if (island.DeepWater(player))
                    {
                        WaitAtShore(dt, toPlayer, distance, ref action);
                        break;
                    }
                    besiege = 0;
                    // 목책·벽에는 돌진하지 않는다(들이받고 멍해지기를 되풀이했다).
                    // 대머리 멧돼지는 들이받아 부순다.
                    if (timer <= 0 && (Bald || !IslandField.Barred(body.position, player))) BeginCharge(player);
                    break;
                case State.Flinch:
                    Face(toPlayer, AlertTurn * dt);
                    // 물속 생존자에게는 돌진하지 않고 경계로 돌아가 물가에서 기다린다(WaitAtShore).
                    if (timer > 0) break;
                    if (rest > AlertSeconds)
                    {
                        state = State.Recover;
                        timer = rest - AlertSeconds;
                    }
                    else if (rest > 0 || island.DeepWater(player) || !Bald && IslandField.Barred(body.position, player))
                    {
                        BeginAlert();
                        if (rest > 0) timer = rest;
                    }
                    else BeginCharge(player);
                    break;
                case State.Charge:
                    Charge(dt, player);
                    break;
                case State.Skid:
                    speed = Mathf.MoveTowards(speed, 0, ChargeSpeed * ChargeSpeed / (2 * SkidDistance) * dt);
                    if (!Move(heading, speed * dt)) speed = 0;
                    if (speed <= 0) { state = State.Recover; timer = RecoverSeconds; }
                    break;
                case State.Recover:
                    if (timer > 0) break;
                    if (calm <= 0 && targetable && distance < leash) BeginAlert();
                    else { state = State.Wander; timer = 0; }
                    break;
            }
            Animate(dt, action);
        }

        // 대머리 멧돼지는 목책·벽을 부수고 가므로 길이 막힌 것은 보지 않는다. 이미 노리는 중(chasing)이면 벽 뒤로 숨어도 부수러 간다.
        bool Sees(Vector3 player, bool chasing)
        {
            if (!Bald) return island.Aware(body.position, .6f, player);
            Vector3 eye = body.position + Vector3.up * .6f, chest = player + Vector3.up * 1.2f;
            return chasing ? island.ClearLine(eye, chest) : island.InSight(eye, chest);
        }

        // 부술 것을 앞에 두면 SmashSee(m)부터 비껴 가지 않고 곧게 달려가, SmashTouch(m)에서 들이받는다(몸 가운데에서 잰 거리).
        const float SmashSee = 1.9f, SmashTouch = .9f;

        /// <summary>다른 동물에게 밀려도 되는지. 돌진·미끄러짐 중에는 길이 틀어지지 않게 버틴다(IslandField.Separate).</summary>
        internal bool Yields => state != State.Charge && state != State.Skid;

        // 노리는 사람이 물체에 막혀 있던 시간(초).
        float cut;
        // 지금 포기하는 거리(m).
        float leash = GiveUp;
        // 벽 부수기: 부순 시간, 부술 것을 못 찾은 시간, 다음 들이받기까지(초). GnawEvery초마다 머리로 들이받는다.
        IslandField.GnawWatch gnaw;
        float gnawIdle, gnawWait;
        const float GnawEvery = 1.4f;

        // 막힌 벽 앞까지 걸어가 머리로 들이받는다. 부술 것이 없거나 오래 못 찾으면 false(포기).
        bool GnawWall(float dt, Vector3 player, Vector3 toPlayer, float distance)
        {
            if (Bald || island.DeepWater(player) || !IslandField.Barred(body.position, player)) return false;
            cut = IslandField.GiveUpAfter;
            besiege = 0;
            timer = AlertSeconds;
            float reach = Mathf.Min(SmashSee, distance);
            if (!IslandField.FindSmash(body.position, toPlayer, reach, out _, out _))
            {
                if ((gnawIdle += dt) >= IslandField.GnawIdle) return false;
                speed = WalkSpeed * 1.5f;
                Move(Flat(toPlayer), speed * dt);
                return true;
            }
            gnawIdle = 0;
            speed = 0;
            if ((gnawWait -= dt) > 0) return true;
            gnawWait = GnawEvery;
            toss = TossFrom;
            if (gnaw.Strike(clock)) IslandField.Smash(body.position, toPlayer, reach);
            else IslandField.ChipWall(body.position, toPlayer, reach);
            return true;
        }

        /// <summary>아직 아무도 알아채지 못한 상태.</summary>
        internal bool Unaware => state == State.Wander;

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

        void Wander(float dt)
        {
            if (timer <= 0)
            {
                moving = !moving;
                if (moving)
                {
                    heading = Quaternion.Euler(0, Random.Range(-70f, 70f), 0) * heading;
                    // 서식지 중심부를 벗어나면 가운데 쪽으로 돌아온다.
                    if (Home is Vector3 centre)
                    {
                        var back = centre - body.position; back.y = 0;
                        if (back.magnitude > HomeRadius * .8f) heading = (Quaternion.Euler(0, Random.Range(-30f, 30f), 0) * back).normalized;
                    }
                    timer = Random.Range(2f, 5f);
                }
                else timer = Random.Range(2f, 5f);
            }
            speed = moving ? WalkSpeed : 0;
            if (!moving) return;
            // 가려는 쪽과 몸 방향이 크게 다르면(막혀서 돌아서는 중) 제자리에서 먼저 돈다.
            // 예전에는 바위를 본 채 바로 걸어 또 막히고, 0.3초마다 섰다 걷다 방향을 다시 골라 바위 앞에서 덜덜 떨었다(12-15).
            bool turning = Vector3.Angle(Flat(body.forward), heading) > TurnFirstAngle;
            Face(heading, (turning ? TurnInPlace : 90) * dt);
            if (turning) return;
            if (Move(Flat(body.forward), WalkSpeed * dt)) return;
            // 막히면 다른 방향을 고르고, 그쪽으로 돌아 걸을 시간을 준다.
            heading = Quaternion.Euler(0, Random.Range(90f, 270f), 0) * heading;
            timer = Mathf.Max(timer, 2f);
        }

        // 깊은 물에 있는 생존자를 물가에서 기다린다. 멀면 물가까지 걸어오고, 다 오면 앞발을 구른다. 오래 기다리면 포기한다.
        void WaitAtShore(float dt, Vector3 toPlayer, float distance, ref float action)
        {
            timer = AlertSeconds;
            besiege += dt;
            if (besiege >= IslandField.ShoreGiveUp)
            {
                besiege = 0;
                calm = WaterCalmSeconds;
                state = State.Wander;
                timer = 0;
                speed = 0;
                return;
            }
            var way = Flat(toPlayer);
            if (distance > ShoreWait && !island.DeepWater(body.position + way.normalized))
            {
                action = 0;
                speed = WalkSpeed;
                Move(way, WalkSpeed * dt);
            }
            else speed = 0;
        }

        void Charge(float dt, Vector3 player)
        {
            // 돌진 중에 생존자가 물에 들어가면(노린 바위가 없을 때) 미끄러지며 멈춘다. 그대로 달리면 물가에 부딪혀 멍해졌다(12-18 사용자).
            if (ramLock == null && island.DeepWater(player))
            {
                EndCharge(false);
                return;
            }
            speed = Mathf.MoveTowards(speed, ChargeSpeed, ChargeSpeed / ChargeRamp * dt);
            // 박치기 바위 유도: 바위 앞에서 기다리던 생존자를 향해 바위 가까이 왔으면 바위를 노린다(한 번 노리면 돌진이 끝날 때까지).
            if (ramLock == null && island.RamLure(Nose, heading, player, RamCommit, RamLureNear, RamAngle, out var rock)) ramLock = rock;
            if (ramLock is Vector3 target)
            {
                heading = Vector3.RotateTowards(heading, Flat(target - body.position), RamLockTurn * Mathf.Deg2Rad * dt, 0);
            }
            else
            {
                // 아주 조금만 꺾는다. 옆으로 비키면 피할 수 있어야 한다.
                var want = Flat(player - body.position);
                heading = Vector3.RotateTowards(heading, want, ChargeTurn * Mathf.Deg2Rad * dt, 0);
            }
            Face(heading, 720 * dt);
            float step = speed * dt;
            if (toss >= 0 && ramLock == null && InFront(player, out _) && Vector3.Dot(player - Nose, Flat(body.forward)) < TossStand) step = 0;
            // 노린 바위에 닿으면 비껴 가지 않고 들이받아 멍해진다. 비껴 가는 길 찾기(Move)가 바위를 돌아가 버리기 전에 먼저 본다.
            if (ramLock != null && island.RamInto(Nose, heading, step + RamReach))
            {
                EndCharge(true);
                // 대머리 멧돼지는 이마가 닿은 순간부터 비틀거리는 동작을 끝까지 하고, 그동안 멍하다.
                if (Bald)
                {
                    stagger = StaggerContact;
                    timer = StaggerSeconds - StaggerContact;
                }
                return;
            }
            bool toBreak = false;
            if (Bald && ramLock == null && step > 0)
            {
                // 사람보다 뒤에 있는 것은 부수지 않는다.
                float gapTo = Vector3.Distance(new Vector3(player.x, body.position.y, player.z), body.position);
                if (IslandField.Smash(body.position, heading, Mathf.Min(SmashTouch + step, gapTo)))
                {
                    // 머리를 치켜드는 순간부터 보여 주고, 보통 부딪혔을 때처럼 잠깐 멈춘다. 한 번에 하나씩 부순다.
                    toss = TossHitFrom;
                    EndCharge(true);
                    return;
                }
                toBreak = IslandField.FindSmash(body.position, heading, Mathf.Min(SmashSee, gapTo), out _, out _);
            }
            if (!(toBreak && Move(heading, step, false)) && !Move(heading, step))
            {
                EndCharge(true);
                return;
            }
            travelled += step;
            bool front = InFront(player, out float gap);
            if (!tossed && front && gap < GoreReach * .5f + speed * (TossHitFrom - TossFrom))
            {
                tossed = true;
                toss = TossFrom;
            }
            // 머리를 치켜드는 동안에만 맞는다. 맞으면 돌진이 끝나므로 한 번 돌진에 한 번만 다친다.
            if (tossed && toss >= TossHitFrom)
            {
                if (front && gap < GoreReach && Mathf.Abs(player.y - Nose.y) < GoreHeight
                    && island.Gore(body.position, heading * GorePush, GoreDamage, player, true))
                {
                    speed = Mathf.Min(speed, GoreStop);
                    EndCharge(false);
                    return;
                }
                // 헛치면 그대로 미끄러지며 선다. 바위를 노렸으면 바위까지 달린다.
                if (toss > TossHitTo && ramLock == null)
                {
                    EndCharge(false);
                    return;
                }
            }
            // 생존자를 지나쳤거나 너무 멀리 달렸으면 멈춘다. 바위를 노린 뒤로는 생존자를 지나쳐도 바위까지 달린다.
            if (ramLock != null) { if (travelled > ChargeReach + RamCommit * 2) EndCharge(false); return; }
            if (Vector3.Dot(player - body.position, heading) < -Overshoot || travelled > ChargeReach) EndCharge(false);
        }

        // 생존자가 몸 앞에 있는지. gap: 주둥이에서 생존자까지 평면 거리.
        bool InFront(Vector3 player, out float gap)
        {
            var away = player - Nose; away.y = 0;
            gap = away.magnitude;
            var way = player - body.position; way.y = 0;
            return Vector3.Angle(Flat(body.forward), way) <= GoreAngle;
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

        // 지면을 따라 way로 distance만큼 옮긴다. 바위·물가에 막히면 비껴 돌아간다(steer, 12-11). 어디로도 못 가면 false.
        // 맞아 밀려날 때(steer = false)는 비끼지 않고 멈춘다.
        bool Move(Vector3 way, float distance, bool steer = true)
        {
            if (distance <= 0) { velocity = Vector3.zero; return true; }
            // 나무 둘레(판다누스 뿌리·갈래 등, IslandField.ForkAway) 안에 들어가 있으면 가려던 쪽 대신 먼저 바깥으로 나온다(12-17 사용자: 모든 짐승이 갈래에 걸림).
            if (steer && island.ForkAway(body.position, body.forward, out var forkOut)) way = forkOut;
            distance *= island.DugPace(body.position, way);
            Vector3 next, normal, used = way;
            bool stepped = steer
                ? island.SteerStep(body.position, way, distance, ref steerSide, false, out next, out normal, out used)
                : island.BoarStep(body.position, way, distance, out next, out normal);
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
            phase =Mathf.Repeat(phase + Vector3.Distance(next, body.position) / (Mathf.Lerp(WalkStride, GallopStride, gallop) * body.lossyScale.z), 1);
            body.position = next;
            // 경사를 절반만 따라 기운다(몸이 길어서 지면 법선을 그대로 쓰면 너무 기울어 보인다). 비껴 간 쪽으로 몸을 돌린다.
            var up = Vector3.Slerp(Vector3.up, normal, .5f);
            var facing = steer ? Vector3.RotateTowards(Flat(body.forward), Flat(used), SteerTurn * Mathf.Deg2Rad * dt, 0) : Flat(body.forward);
            body.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(facing, up), up);
            return true;
        }

        void Animate(float dt, float action)
        {
            float fast = Mathf.InverseLerp(WalkSpeed * 1.5f, ChargeSpeed * .6f, speed);
            float moved = speed > .05f && velocity.sqrMagnitude > .01f ? 1 : 0;
            gallop = Mathf.MoveTowards(gallop, moved * fast, dt * 6);
            walk = Mathf.MoveTowards(walk, moved * (1 - fast), dt * 6);
            // 들이받기 머리 치켜들기(toss)를 한 번 재생한다.
            if (toss >= 0 && (toss += dt) > TossSeconds) toss = -1;
            tossWeight = Mathf.MoveTowards(tossWeight, toss >= 0 ? 1 : 0, dt * 10);
            if (Staggering && (stagger += dt) > StaggerSeconds) stagger = -1;
            if (Staggering) motion.Act(4, stagger / StaggerSeconds, 1);
            else motion.Act(3, toss >= 0 ? toss / TossSeconds : 1, Mathf.Max(tossWeight, action));
            motion.Pose(clock, phase, walk, gallop);
        }

        /// <summary>맞은 몸을 잠깐 하얗게 깜빡인다. 맞힌 사람 화면에서 부른다(IslandField.HitAnimal).</summary>
        public void Flash() => flash.Trigger(.22f);

        public void Dispose()
        {
            motion.Dispose();
            flash.Dispose();
            wound.Dispose();
        }
    }
}
