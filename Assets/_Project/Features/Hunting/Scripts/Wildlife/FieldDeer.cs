using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 사슴(온순한 동물, 기획 시트 Animal 3102). 2~4마리 무리(DeerHerd)로 풀을 뜯다가 천천히 옮겨 다니고,
    // 생존자나 늑대를 알아채면 고개를 들어 지켜보다가, 더 다가오거나 뛰어오면 무리째 달아난다. 맞아도 덤비지 않고 달아난다.
    // 체력이 다하면 DeerRagdoll로 쓰러진다. 손질은 쓰러진 자리에서만 한다.
    // 모델·모션은 Animal pack deluxe 사슴(Resources/Hunting/Models/Pack/Deer, preview/animal 12-15. 예전 CastEmber Graze는 FieldDeer.fbx).
    // 몸(body)은 예전처럼 1.5배라 속도·거리 값은 그대로 두고, 모델만 1/1.5로 줄여 팩 원래 크기(어깨 약 1.2m)로 보이게 한다. 풀 뜯기는 EAT.
    public sealed class FieldDeer : System.IDisposable
    {
        // Dead는 맨 끝이어야 한다(SetAct가 Dead 이상은 받지 않음).
        enum State { Graze, Look, Walk, Alert, Flee, Dead }

        // 클립 순서(FieldMotion 입력). 0 IDLE, 1~2 걸음(같은 박자로 섞음), 3 풀 뜯기.
        const int GrazeClip = 3;
        readonly float GrazeSeconds = 4f;
        // 한 주기에 나가는 거리(m, 몸 크기 1 = 팩 크기 ÷ 1.5). 팩 WALK 0.93초·0.9m, RUN 0.6초·1.63m(Blender에서 앞발이 땅을 미는 거리로 잼).
        readonly float WalkStride = .9f * Fit, RunStride = 1.63f * Fit;
        // 팩 모델을 몸 크기 1.5에 맞추는 비율.
        const float Fit = 1 / 1.5f;
        // 발이 미끄러지지 않는 기준 속도(m/s, 모델 크기 1). 실제 속도는 몸 크기(Scale)를 곱한다.
        const float WalkSpeed = .585f;
        // 달아날 때 빠르기(모델 크기 1 기준, 1.5배면 약 6.3m/s). 생존자 달리기(5.6)보다 조금 빨라 쫓아가서는 잡기 어렵다.
        const float FleeSpeed = 4.2f, FleeRamp = .4f, FleeTurn = 300;

        // 체력: 몸통 화살 1, 머리 화살 2.
        public static int MaxHealth => AnimalWound.SheetHealth(3102, 40);
        // 알아채기: 사슴은 시야가 넓어 방향과 상관없이 SightRange 안이면 본다(나무·바위 너머 제외). 뛰는 소리는 HearRange 안.
        // 생존자가 FleeNear 안으로 들어오거나 뛰어오면 달아난다. 늑대는 WolfFear 안에 보이면 바로 달아난다.
        const float SightRange = 24, HearRange = 22, FleeNear = 12, WolfFear = 22;
        // 지켜보는 시간: 그동안 더 다가오지 않으면 다시 풀을 뜯는다.
        const float AlertSeconds = 3;
        // 위협에서 SafeDistance(m)보다 멀어지거나 FleeSeconds가 지나면 걸음으로 돌아간다.
        const float SafeDistance = 40, FleeSeconds = 9;
        // 무리: 따라다니는 사슴이 우두머리 둘레 HerdGap(m) 자리에서 HerdFar보다 멀면 걸어서 다가간다.
        const float HerdGap = 3.5f, HerdFar = 7;
        // 모델 기준(크기 1, 미터) 화살 판정 캡슐: 엉덩이~주둥이와 두께. 머리 판정은 주둥이에서 HeadReach 안.
        readonly Vector3 Rump = PackBodies.Deer.rump * Fit, Snout = PackBodies.Deer.snout * Fit;
        readonly float BodyRadius = PackBodies.Deer.bodyRadius * Fit, HeadReach = PackBodies.Deer.headReach * Fit;
        // 죽을 때 랙돌에 더하는 것: 달리던 속도 유지 비율, 화살 방향 밀기, 구르기(라디안/초), 충격.
        const float KeptSpeed = .6f, KnockSpeed = .8f, RollSpin = 3f, KnockImpulse = 10;
        const float StuckSeconds = 2;

        readonly IslandField island;
        readonly Transform body;
        readonly FieldMotion motion;
        readonly HitFlash flash;
        readonly IAnimalRagdoll ragdoll;
        State state = State.Graze;
        Vector3 heading, velocity, threat;
        float timer, clock, phase, speed, travelSpeed, stuck, delay, grazeTime;
        // 막혀서 비껴 갈 때 지난번 고른 쪽(IslandField.SteerStep), 비껴 간 쪽으로 몸을 돌리는 빠르기(°/초).
        float steerSide;
        // 걷는데도 나아가지 못하는 제자리걸음 감지(IslandField.Stalled).
        IslandField.StallWatch stall;
        // 걷다 가려는 쪽이 몸 방향과 이만큼(°) 넘게 다르면 걷지 않고 제자리에서 TurnInPlace(°/초)로 먼저 돈다.
        const float TurnFirstAngle = 30, TurnInPlace = 180;
        // 도망치다 막혀 비껴 도는 쪽(+70° 또는 -70°)과 남은 시간. 정한 쪽을 DodgeSeconds 동안 지킨다.
        float dodgeSide, dodgeTime;
        Vector3 dodgeWay;
        const float DodgeSeconds = .6f;
        const float SteerTurn = 360f;
        float walk, run, actWeight;
        bool settled;

        // 체력과 출혈(AnimalWound). 출혈로 줄었다가 저절로 차므로 소수다.
        readonly AnimalWound wound;
        /// <summary>무리의 수사슴(예전 CastEmber 사슴 모델, 뿔 달린 수컷). 무리마다 한 마리(12-17).</summary>
        public bool Stag { get; }
        public float Health => wound.Health;
        public bool Bleeding => wound.Bleeding;
        public bool Dead => state == State.Dead;
        public bool Lying => Dead;
        public Transform Body => body;
        public Vector3 Tail => body.TransformPoint(Rump);
        public Vector3 Nose => body.TransformPoint(Snout);
        public float Radius => BodyRadius * body.lossyScale.z;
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
        public DeerHerd Herd { get; set; }

        // ---- 농사·목축(IslandField.Livestock). 방장 PC에서만 쓴다.
        /// <summary>가축이면 그 사정, 야생이면 null. 가축은 사람을 겁내지 않는다.</summary>
        internal IslandField.Tamed Tame { get; set; }
        /// <summary>먹으러 가는 자리(작물·미끼·먹이통).</summary>
        internal Vector3? Goal { get; set; }
        internal bool Fleeing => state == State.Flee;
        internal bool Wary => state == State.Alert;
        // 막혀서 돌아가는 남은 시간(초). 그동안은 목적지 쪽으로 바로 틀지 않는다.
        float detour;

        // ---- 로컬 멀티: 참가자 화면에서는 방장이 보낸 위치를 따라가기만 한다. 풀 뜯기·지켜보기는 Act(상태 번호)로 받는다.
        public long NetId { get; set; }

        /// <summary>방장: 참가자 화면에 보낼 지금 동작(상태 번호).</summary>
        public byte Act => wound.WriteAct((byte)state);

        /// <summary>참가자: 방장 사슴의 동작.</summary>
        public void SetAct(byte act)
        {
            act = wound.ReadAct(act);
            if (Dead || act >= (byte)State.Dead) return;
            state = (State)act;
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

        /// <summary>참가자: 살아 있는 동안 Tick 대신 부른다. 움직인 속도로 걸음 애니메이션을 고른다.</summary>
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
            travelSpeed = speed;
            Advance(travel);
            Animate(dt);
        }

        /// <summary>방장이 "죽었다"고 알려 왔을 때(참가자 화면).</summary>
        public void KillNow(Vector3 blow, Vector3 point)
        {
            if (Dead) return;
            Kill(blow, point);
        }

        // stag: 수사슴이면 model은 예전 CastEmber 사슴(Hunting/Models/FieldDeer)이다. 모델 크기 1 그대로 몸 크기(1.5)를 따른다.
        public FieldDeer(IslandField island, Transform body, GameObject model, PhysicsMaterial surface, bool stag = false)
        {
            this.island = island;
            this.body = body;
            Stag = stag;
            if (stag)
            {
                // 예전 CastEmber 사슴 값(Graze 패키지, Blender에서 잰 값): WALK 1.07초·0.626m, RUN 0.53초·1.36m, GRAZE 6.8초.
                GrazeSeconds = 6.8f;
                WalkStride = .626f;
                RunStride = 1.36f;
                Rump = new Vector3(0, .55f, -.38f);
                Snout = new Vector3(0, .80f, .42f);
                BodyRadius = .15f;
                HeadReach = .2f;
                // 사슴 FBX는 -Y를 보고 있어서 골반 → 머리를 앞으로 맞춘다. 랙돌은 첫 클립이 뼈를 움직이기 전에 만든다.
                PackBodies.FaceForward(body, model.transform, "Pelvis", "Head");
                ragdoll = new DeerRagdoll(body, surface);
                motion = new FieldMotion(model, "FieldDeer", 2, "IDLE", "WALK", "RUN", "GRAZE");
            }
            else
            {
                model.transform.localScale = Vector3.one * Fit;
                PackBodies.FaceForward(body, model.transform, PackBodies.Deer);
                // 첫 클립이 뼈를 움직이기 전에 만들어야 관절 한계가 기본 자세에 맞는다.
                ragdoll = new PackRagdoll(model.transform, surface, PackBodies.Deer.parts, "deer");
                motion = new FieldMotion(model, PackModels.Folder(PackSpecies.Deer), 2, "IDLE", "WALK", "RUN", "EAT");
            }
            heading = Flat(body.forward);
            clock = Random.Range(0f, 3f);
            grazeTime = Random.Range(0f, GrazeSeconds);
            timer = Random.Range(2f, 8f);
            flash = new HitFlash(model, new Color(1, 1, 1, .85f));
            wound = new AnimalWound(island, MaxHealth);
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0;
            return v;
        }

        // 화살·창에 맞음. 머리면 2, 몸통이면 1. 살아남으면 맞은 쪽 반대로 무리째 달아난다. 죽었으면 true.
        public bool Hit(Vector3 blow, Vector3 point, float damage = 1)
        {
            if (Dead) return false;
            bool headShot = (point - Nose).sqrMagnitude < HeadReach * HeadReach * Scale * Scale;
            if (wound.Hurt((headShot ? 2 : 1) * damage))
            {
                Kill(blow, point);
                return true;
            }
            var from = body.position - Flat(blow).normalized * 5;
            Flee(from, 0);
            Herd?.Panic(this, from);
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

        /// <summary>근처에 화살이 떨어짐: 그 자리에서 달아난다.</summary>
        public void Scare(Vector3 point)
        {
            if (Dead || state == State.Flee) return;
            Flee(point, 0, true);
            Herd?.Panic(this, point, true);
        }

        // 화살이 떨어진 소리에만 놀라 달아나는 중(생존자가 어디 있는지는 모름).
        // 처음부터 생존자 자리를 아는 건 이상해서 화살 자리에서만 멀어지는데, 그 쪽이 생존자 쪽이면 사람을 향해 달려왔다(12-18 사용자).
        // 이 동안에도 생존자를 살펴서, 보이면 그때부터 생존자에게서 달아난다.
        bool startled;

        /// <summary>
        /// from에서 달아난다. after초 뒤에 뛰기 시작한다(무리가 한꺼번에 똑같이 움직이지 않게).
        /// unseen: 화살 소리처럼 위협을 보지 못하고 놀란 것. 이미 본 위협(생존자·늑대)에게서 달아나는 중이면 그쪽을 그대로 피한다.
        /// </summary>
        public void Flee(Vector3 from, float after, bool unseen = false)
        {
            if (Dead) return;
            if (state == State.Flee)
            {
                if (unseen && !startled) return;
                threat = from;
                if (!unseen && startled)
                {
                    // 소리에 놀라 달리다 위협을 봤다: 이제 그것을 피해 처음부터 다시 멀리 달아난다.
                    startled = false;
                    timer = FleeSeconds;
                }
                return;
            }
            threat = from;
            startled = unseen;
            state = State.Flee;
            timer = FleeSeconds;
            delay = after;
        }

        // 소리에 놀라 달아나는 동안 생존자가 보이면 생존자에게서 달아난다(무리도 같이).
        void SpotWhileStartled(Vector3 player)
        {
            if (Flat(player - body.position).magnitude >= SightRange || !Sees(player)) return;
            Flee(player, 0);
            Herd?.Panic(this, player);
        }

        // player: 노릴 만한 가장 가까운 생존자 발 위치, running: 뛰는 중. 늑대는 IslandField.NearestWolf로 따로 본다.
        public void Tick(float dt, Vector3 player, bool running)
        {
            flash.Tick(dt);
            wound.Tick(dt, body.position, !Dead);
            if (Dead)
            {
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
            travelSpeed = 0;
            if (state != State.Flee) corner.Reset();
            if (state != State.Flee)
            {
                if (Tame == null) Watch(player, running);
                if (Goal.HasValue && state < State.Alert) HeadFor(Goal.Value, dt);
            }
            else if (startled) SpotWhileStartled(player);
            switch (state)
            {
                case State.Graze:
                    speed = 0;
                    StayWithHerd();
                    if (timer <= 0) Next();
                    break;
                case State.Look:
                    speed = 0;
                    StayWithHerd();
                    if (timer <= 0) Next();
                    break;
                case State.Walk:
                    speed = WalkSpeed * Scale;
                    // 가려는 쪽과 몸 방향이 크게 다르면(막혀서 돌아서는 중) 제자리에서 먼저 돈다. 예전에는 바위를 본 채 걸어
                    // 매 프레임 막히고 그때마다 방향을 새로 골라 몸이 이리저리 흔들렸다(12-15).
                    bool turning = Vector3.Angle(Flat(body.forward), heading) > TurnFirstAngle;
                    Face(heading, (turning ? TurnInPlace : 90) * dt);
                    if (!turning && !Move(Flat(body.forward), speed * dt))
                    {
                        heading = Quaternion.Euler(0, Random.Range(90f, 270f), 0) * heading;
                        timer = Mathf.Max(timer, 1.5f);
                        detour = 1.5f;
                    }
                    if (timer <= 0) Next();
                    break;
                case State.Alert:
                    // 고개를 들고 위협 쪽을 본다.
                    speed = 0;
                    Face(threat - body.position, 180 * dt);
                    if (timer <= 0) Next();
                    break;
                case State.Flee:
                    Run(dt);
                    break;
            }
            Animate(dt);
        }

        void HeadFor(Vector3 goal, float dt)
        {
            detour -= dt;
            // Next가 다른 일을 고르지 않게 붙잡아 둔다.
            timer = 2;
            if (IslandField.Arrived(this, goal))
            {
                state = State.Graze;
                return;
            }
            state = State.Walk;
            if (detour <= 0) heading = Flat(goal - body.position);
        }

        // 생존자·늑대 살피기. 가까우면 달아나고, 멀리서 보이면 고개를 들고 지켜본다.
        void Watch(Vector3 player, bool running)
        {
            if (island.NearestWolf(body.position, WolfFear, out var wolf) && calm <= 0 && island.Aware(body.position, 1f, wolf))
            {
                Flee(wolf, 0);
                Herd?.Panic(this, wolf);
                return;
            }
            float distance = Flat(player - body.position).magnitude;
            if (calm <= 0 && distance < (running ? HearRange : FleeNear) && Sees(player))
            {
                Flee(player, 0);
                Herd?.Panic(this, player);
                return;
            }
            if (state != State.Alert && distance < SightRange && Sees(player))
            {
                state = State.Alert;
                timer = AlertSeconds;
                threat = player;
            }
            else if (state == State.Alert && distance < SightRange) threat = player;
        }

        bool Sees(Vector3 player) => island.Aware(body.position, 1.2f, player);

        // 다음 할 일: 대부분 풀을 뜯고, 가끔 둘러보거나 조금 걸어 옮긴다. 우두머리는 걸을 때 방향을 정하고, 나머지는 따라간다.
        void Next()
        {
            // 나무 둘레(판다누스 뿌리·갈래 등, IslandField.ForkAway) 안에 들어가 있으면 그 자리에서 풀을 뜯지 않고 먼저 걸어 나온다(12-17 영상: 갈래 속에 박힌 채 쉼).
            if (island.ForkAway(body.position, body.forward, out var away))
            {
                state = State.Walk;
                timer = Random.Range(2f, 3f);
                heading = away;
                return;
            }
            float roll = Random.value;
            if (roll < .55f)
            {
                state = State.Graze;
                timer = Random.Range(5f, 12f);
            }
            else if (roll < .75f)
            {
                state = State.Look;
                timer = Random.Range(1.5f, 3.5f);
            }
            else
            {
                state = State.Walk;
                timer = Random.Range(2f, 5f);
                heading = Quaternion.Euler(0, Random.Range(-80f, 80f), 0) * Flat(body.forward);
            }
        }

        // 따라다니는 사슴: 우두머리 둘레 자기 자리에서 멀어졌으면 걸어서 다가간다.
        void StayWithHerd()
        {
            var leader = Herd?.Leader;
            if (leader == null || leader == this || Goal.HasValue) return;
            int index = Herd.IndexOf(this);
            var spot = leader.Body.position + Quaternion.Euler(0, 90 * index + 45, 0) * Vector3.forward * (HerdGap * Scale / 1.5f);
            // 자리가 판다누스 갈래 밑이면 그 바깥으로 옮긴다. 안 그러면 들어가지 못할 자리로 계속 걸으려다 갈래 가에서 막혀 서 있었다(12-17 영상).
            for (int i = 0; i < 4 && island.ForkAway(spot, Vector3.zero, out var outward); i++) spot += outward * .75f;
            var gap = Flat(spot - body.position);
            if (gap.magnitude < HerdFar) return;
            state = State.Walk;
            heading = gap;
            timer = gap.magnitude / (WalkSpeed * Scale);
        }

        float calm;
        IslandField.CornerWatch corner;

        void Run(float dt)
        {
            if (delay > 0)
            {
                // 놀란 순간: 위협 쪽을 보고 잠깐 멈칫한다.
                delay -= dt;
                speed = 0;
                Face(threat - body.position, 360 * dt);
                return;
            }
            float target = FleeSpeed * Scale;
            speed = Mathf.MoveTowards(speed, target, target / FleeRamp * dt);
            var away = Flat(body.position - threat);
            if (away.sqrMagnitude < .01f) away = Flat(body.forward);
            // 막혀 비껴 도는 중이면 정한 쪽으로 계속 달린다.
            if (dodgeTime > 0)
            {
                dodgeTime -= dt;
                heading = dodgeWay;
            }
            else heading = Vector3.RotateTowards(Flat(body.forward), away.normalized, FleeTurn * Mathf.Deg2Rad * dt, 0);
            Face(heading, 720 * dt);
            if (!Move(heading, speed * dt))
            {
                // 막히면 옆으로 비껴 달린다. 예전에는 좌우를 매 프레임 새로 골라 바위 앞에서 좌우로 덜덜 떨었다(12-15).
                // 한 번 고른 쪽을 DodgeSeconds 동안 지키고, 그동안 또 막히면 같은 쪽으로 더 돈다(몸 방향 기준 70°).
                if (dodgeTime <= 0) dodgeSide = Random.value < .5f ? 70 : -70;
                dodgeWay = Quaternion.Euler(0, dodgeSide, 0) * Flat(body.forward);
                dodgeTime = DodgeSeconds;
            }
            // 우리에 갇히거나 구석에 몰려 더 못 달아나면 그만 뛰고 한동안 진정한다(12-23 사용자).
            bool cornered = corner.Cornered(body.position, dt);
            if (cornered) calm = IslandField.CalmAfter;
            if (!cornered && timer > 0 && away.magnitude < SafeDistance) return;
            state = State.Walk;
            dodgeTime = 0;
            timer = Random.Range(2f, 4f);
            heading = Flat(body.forward);
        }

        void Face(Vector3 way, float maxDegrees)
        {
            way.y = 0;
            if (way.sqrMagnitude < 1e-4f) return;
            var up = body.up;
            var turned = Vector3.RotateTowards(Flat(body.forward), way.normalized, maxDegrees * Mathf.Deg2Rad, 0);
            body.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(turned, up), up);
        }

        // 지면을 따라 way로 distance만큼 옮긴다. 멧돼지와 같은 지형 판정(BoarStep)을 쓰고,
        // 바위·물가에 막히면 비껴 돌아간다(IslandField.SteerStep, 12-11). 어디로도 못 가면 false.
        bool Move(Vector3 way, float distance)
        {
            if (distance <= 0) { velocity = Vector3.zero; return true; }
            // 나무 둘레(판다누스 뿌리·갈래 등, IslandField.ForkAway) 안에 들어가 있으면 가려던 쪽 대신 먼저 바깥으로 나온다(12-17 사용자: 모든 짐승이 갈래에 걸림).
            if (island.ForkAway(body.position, body.forward, out var forkOut)) way = forkOut;
            distance *= island.DugPace(body.position, way);
            if (!island.SteerStep(body.position, way, distance, ref steerSide, false, out var next, out var normal, out var used))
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
            if (island.Stalled(ref stall, next, ref steerSide) && island.Unwedge(next, out var away, out var awayUp))
            {
                next = away;
                normal = awayUp;
            }
            island.DugContour(ref next, ref normal, used);
            next = island.EaseStep(body, next);
            float dt = Time.deltaTime;
            velocity = dt > 0 ? (next - body.position) / dt : Vector3.zero;
            float travel = Vector3.Distance(next, body.position);
            travelSpeed = dt > 0 ? travel / dt : 0;
            Advance(travel);
            body.position = next;
            // 경사를 절반만 따라 기운다(몸이 길어서 지면 법선을 그대로 쓰면 너무 기울어 보인다). 비껴 간 쪽으로 몸을 돌린다.
            var up = Vector3.Slerp(Vector3.up, normal, .5f);
            var facing = Vector3.RotateTowards(Flat(body.forward), Flat(used), SteerTurn * Mathf.Deg2Rad * dt, 0);
            body.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(facing, up), up);
            return true;
        }

        // 걸음 박자를 움직인 거리만큼 넘긴다. 한 주기 거리는 지금 섞인 걸음들의 가중 평균.
        void Advance(float travel)
        {
            float total = walk + run;
            float stride = total > .01f ? (walk * WalkStride + run * RunStride) / total : WalkStride;
            phase = Mathf.Repeat(phase + travel / (stride * Scale), 1);
        }

        void Animate(float dt)
        {
            // 속도(모델 크기 1 기준으로 나눔)로 걸음을 고른다: 0.9m/s까지 걷기, 2m/s부터 뛰기.
            float moved = speed > .05f && travelSpeed > .05f ? 1 : 0;
            float toRun = Mathf.InverseLerp(.9f, 2f, speed / Scale);
            float blend = dt * 6;
            walk = Mathf.MoveTowards(walk, moved * (1 - toRun), blend);
            run = Mathf.MoveTowards(run, moved * toRun, blend);
            // 풀 뜯기는 멈춰 있을 때만. 고개를 숙였다 드는 동작이라 부드럽게 넣고 뺀다.
            bool grazing = state == State.Graze && moved == 0;
            actWeight = Mathf.MoveTowards(actWeight, grazing ? 1 : 0, dt * 2);
            // 참가자 화면도 같은 박자로 흐르게 여기서 센다.
            if (actWeight > 0) grazeTime += dt;
            motion.Act(GrazeClip, Mathf.Repeat(grazeTime / GrazeSeconds, 1), actWeight);
            motion.Pose(clock, phase, walk, run);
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
