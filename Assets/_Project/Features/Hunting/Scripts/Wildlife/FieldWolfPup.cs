using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 새끼 늑대(GDD 4-1 늑대 서식지, 동물 표: HP 1, 공격하지 않음). 늑대 굴 안 연료통 둘레에서 웅크려 쉬다가
    // 생존자가 다가오면 굴 둘레(home·Leash) 안에서 피해 다닌다. 덤비지 않고, 한 대만 맞아도 쓰러진다.
    // 새끼가 다치면 달아났던 무리가 굴 입구로 몰려온다(IslandField.PupHurt → WildlifeSpawner).
    // 모델·모션은 CastEmber 27-4(Resources/Hunting/Models/WolfPup/CE_WolfPup): REST(웅크려 숨쉬기), RUN_AWAY(제자리 달리기),
    // HIT(한 번 움찔), DIE(쓰러져 마지막 자세 유지). 랙돌 대신 DIE를 끝까지 틀고 그 자세로 둔다(작은 몸이라 랙돌이 없어도 티가 덜 난다).
    public sealed class FieldWolfPup : System.IDisposable
    {
        // Dead는 맨 끝이어야 한다(SetAct가 Dead 이상은 받지 않음).
        enum State { Rest, Wander, Startle, Flee, Dead }

        // 클립 순서(FieldMotion 입력). 0 REST, 1 RUN_AWAY(걸음), 2 HIT, 3 DIE.
        const int HitClip = 2, DieClip = 3;
        // RUN_AWAY 한 주기에 나가는 거리(m, 몸 크기 1 기준). 0.5m로 두었더니 달아날 때 한 주기(0.467초)를 초당 4.8번 돌려
        // 다리가 원래보다 2배 넘게 빨랐다(12-17). 달아나는 빠르기(FleeSpeed)에서 클립 원래 빠르기로 돌게 FleeSpeed × 0.467초로 맞춘다.
        const float RunStride = FleeSpeed * .467f;
        // 달아날 때 빠르기(m/s, 몸 크기 1 기준. 1.5배면 약 3.6m/s). 생존자 달리기(5.6)보다 느려 쫓아가면 잡을 수 있다(GDD "피하며 사냥할 수 있다").
        const float FleeSpeed = 2.4f, FleeRamp = .25f, WanderSpeed = .6f;
        // 생존자가 FleeNear(m) 안에 보이거나 뛰어서 HearRange 안에 오면 피한다. SafeDistance보다 멀어지면 다시 쉰다.
        const float FleeNear = 7, HearRange = 10, SafeDistance = 11, FleeSeconds = 4;
        // 굴 둘레에서 이만큼(m) 넘게 벗어나지 않는다. 넘으면 굴 쪽으로 돌아 달린다.
        const float Leash = 9;
        // 놀라 움찔하는 시간(HIT 클립), 쓰러지는 시간(DIE 클립을 이 시간 동안 끝까지 튼다).
        const float StartleSeconds = .45f, DieSeconds = 1.2f;
        // 뼈를 못 찾았을 때 쓰는 화살 판정(모델 크기 1, 미터): 엉덩이~주둥이와 두께.
        static readonly Vector3 RumpDefault = new Vector3(0, .2f, -.2f), SnoutDefault = new Vector3(0, .22f, .25f);
        const float BodyRadius = .1f;
        const float StuckSeconds = 2;

        readonly IslandField island;
        readonly Transform body;
        readonly FieldMotion motion;
        readonly HitFlash flash;
        // 화살 판정·손질 자리에 쓰는 뼈(없으면 null이고 기본 자리를 쓴다).
        readonly Transform pelvis, head;
        readonly Vector3 home;
        State state = State.Rest;
        Vector3 heading, threat;
        float timer, clock, phase, speed, travelSpeed, stuck, steerSide, actTime, run;
        // 걷는데도 나아가지 못하는 제자리걸음 감지(IslandField.Stalled).
        IslandField.StallWatch stall;

        public bool Dead => state == State.Dead;
        public bool Lying => Dead;
        public Transform Body => body;
        public Vector3 Tail => pelvis ? pelvis.position : body.TransformPoint(RumpDefault);
        public Vector3 Nose => head ? head.position + body.forward * (.08f * Scale) : body.TransformPoint(SnoutDefault);
        public float Radius => BodyRadius * Scale;
        public Vector3 Center => pelvis ? Vector3.Lerp(pelvis.position, Nose, .35f) : body.position + Vector3.up * (.15f * Scale);
        float Scale => body.lossyScale.z;

        /// <summary>박힌 화살·창이 따라갈 뼈. 몸 둘레 뼈 중 가장 가까운 것.</summary>
        public Transform Nearest(Vector3 point)
        {
            if (!pelvis || !head) return body;
            return (point - pelvis.position).sqrMagnitude < (point - head.position).sqrMagnitude ? pelvis : head;
        }

        /// <summary>쓰러진 몸 밑을 팠을 때: 작은 몸이라 구덩이 바닥으로 그대로 내린다.</summary>
        public void Unsettle()
        {
            if (!Dead) return;
            if (island.GroundPoint(body.position, out var ground)) body.position = ground;
        }

        // ---- 로컬 멀티: 참가자 화면에서는 방장이 보낸 위치를 따라가기만 한다.
        public long NetId { get; set; }

        /// <summary>방장: 참가자 화면에 보낼 지금 동작(상태 번호).</summary>
        public byte Act => (byte)state;

        /// <summary>참가자: 방장 새끼의 동작.</summary>
        public void SetAct(byte act)
        {
            if (Dead || act >= (byte)State.Dead) return;
            var next = (State)act;
            if (next == State.Startle && state != State.Startle) actTime = 0;
            state = next;
        }

        Vector3 netPos;
        Quaternion netRot;
        bool netSet;
        const float FollowSharpness = 12, SnapDistance = 6;

        public void SetTarget(Vector3 position, Quaternion rotation)
        {
            netPos = position;
            netRot = rotation;
            if (!netSet) body.SetPositionAndRotation(position, rotation);
            netSet = true;
        }

        /// <summary>참가자: 살아 있는 동안 Tick 대신 부른다. 움직인 속도로 달리기를 섞는다.</summary>
        public void Follow(float dt)
        {
            flash.Tick(dt);
            if (Dead)
            {
                Animate(dt);
                return;
            }
            if (dt <= 0) return;
            clock += dt;
            var before = body.position;
            if (netSet)
            {
                float k = 1 - Mathf.Exp(-FollowSharpness * dt);
                body.position = (netPos - before).sqrMagnitude > SnapDistance * SnapDistance ? netPos : Vector3.Lerp(before, netPos, k);
                body.rotation = Quaternion.Slerp(body.rotation, netRot, k);
            }
            var moved = body.position - before;
            moved.y = 0;
            float travel = moved.magnitude;
            speed = Mathf.Lerp(speed, travel / dt, 1 - Mathf.Exp(-10 * dt));
            travelSpeed = speed;
            phase = Mathf.Repeat(phase + travel / (RunStride * Scale), 1);
            Animate(dt);
        }

        /// <summary>방장이 "죽었다"고 알려 왔을 때(참가자 화면).</summary>
        public void KillNow()
        {
            if (Dead) return;
            Kill();
        }

        public FieldWolfPup(IslandField island, Transform body, GameObject model, Vector3 home)
        {
            this.island = island;
            this.body = body;
            this.home = home;
            // 새끼 늑대 리그(CE_WolfPup)에는 골반 뼈가 없다(Root·Spine·Head·Tail…). 그때는 꼬리 → 머리를 앞으로 본다(12-17: 옆·뒤로 달려 보였음).
            pelvis = FindBone(model.transform, "pelvis", "hips", "hip", "tail", "spine");
            head = FindBone(model.transform, "head");
            FaceForward(body, model.transform, pelvis, head);
            StandOnGround(body, model.transform);
            heading = Flat(body.forward);
            clock = Random.Range(0f, 3f);
            timer = Random.Range(3f, 9f);
            motion = new FieldMotion(model, "WolfPup", 1, "REST", "RUN_AWAY", "HIT", "DIE");
            flash = new HitFlash(model, new Color(1, 1, 1, .85f));
        }

        // CastEmber 리그의 뼈 이름(Pelvis·Head 등)을 대소문자 없이 찾는다. 이름 앞에 붙은 접두어(예: "Pup_Pelvis")도 받는다.
        static Transform FindBone(Transform root, params string[] names)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>())
            {
                var lower = t.name.ToLowerInvariant();
                foreach (var n in names)
                    if (lower == n || lower.EndsWith("_" + n) || lower.EndsWith(":" + n) || lower.EndsWith("." + n)) return t;
            }
            return null;
        }

        // 모델이 몸(body)의 +Z를 보게 돌린다. FBX 축 설정과 상관없이 골반 → 머리 방향을 앞으로 맞춘다(예전 CastEmber 늑대와 같은 방식).
        static void FaceForward(Transform body, Transform model, Transform pelvis, Transform head)
        {
            if (!pelvis || !head)
            {
                Debug.LogWarning("FieldWolfPup: 골반(꼬리)/머리 뼈를 못 찾아 모델 방향을 그대로 둡니다.");
                return;
            }
            var ahead = body.InverseTransformDirection(head.position - pelvis.position);
            ahead.y = 0;
            if (ahead.sqrMagnitude < 1e-6f) return;
            model.localRotation = Quaternion.AngleAxis(Vector3.SignedAngle(ahead, Vector3.forward, Vector3.up), Vector3.up) * model.localRotation;
        }

        // 모델 원점이 발바닥이 아니면(배 가운데 등) 땅에 묻혀 보인다(12-16). 기본 자세 모델 바닥이 몸(body) 자리에 오게 올린다.
        static void StandOnGround(Transform body, Transform model)
        {
            bool any = false;
            float bottom = 0f;
            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                float y = r.bounds.min.y;
                bottom = any ? Mathf.Min(bottom, y) : y;
                any = true;
            }
            if (!any) return;
            float lift = body.position.y - bottom;
            if (Mathf.Abs(lift) < .005f) return;
            model.position += Vector3.up * lift;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0;
            return v;
        }

        // 화살·창·근접에 맞음. HP 1이라 맞으면 쓰러진다. 죽었으면 true.
        public bool Hit(Vector3 blow, Vector3 point)
        {
            if (Dead) return false;
            Kill();
            return true;
        }

        void Kill()
        {
            state = State.Dead;
            actTime = 0;
            speed = 0;
        }

        /// <summary>근처에 화살이 떨어지거나 누가 다가옴: 움찔한 뒤 그 자리에서 피한다.</summary>
        public void Scare(Vector3 from)
        {
            if (Dead || nested || state == State.Flee || state == State.Startle) return;
            threat = from;
            state = State.Startle;
            timer = StartleSeconds;
            actTime = 0;
        }

        // 굴 둥지에 눕혀 둔 새끼(12-17): 돌아다니거나 달아나지 않고 그 자리에서 쉰다(REST).
        bool nested;
        /// <summary>다른 동물에게 밀려도 되는지. 굴 둥지에 누운 새끼는 그 자리에 둔다(IslandField.Separate).</summary>
        internal bool Yields => !nested;

        public void Nest()
        {
            nested = true;
            BeginRest();
        }

        // player: 가장 가까운 생존자 발 위치, running: 뛰는 중.
        public void Tick(float dt, Vector3 player, bool running)
        {
            flash.Tick(dt);
            if (Dead)
            {
                Animate(dt);
                return;
            }
            clock += dt;
            timer -= dt;
            travelSpeed = 0;
            calm -= dt;
            if (state != State.Flee) corner.Reset();
            float distance = Flat(player - body.position).magnitude;
            switch (state)
            {
                case State.Rest:
                case State.Wander:
                    if (nested)
                    {
                        state = State.Rest;
                        speed = 0;
                        break;
                    }
                    if (calm <= 0 && distance < (running ? HearRange : FleeNear) && Sees(player))
                    {
                        Scare(player);
                        break;
                    }
                    if (state == State.Rest)
                    {
                        speed = 0;
                        if (timer <= 0) BeginWander();
                    }
                    else
                    {
                        speed = WanderSpeed * Scale;
                        Face(heading, 180 * dt);
                        if (!Move(Flat(body.forward), speed * dt)) heading = Quaternion.Euler(0, Random.Range(90f, 270f), 0) * heading;
                        if (timer <= 0 || FlatGap(body.position, home) > Leash * Leash * .5f) BeginRest();
                    }
                    break;
                case State.Startle:
                    speed = 0;
                    Face(threat - body.position, 360 * dt);
                    if (timer <= 0)
                    {
                        state = State.Flee;
                        timer = FleeSeconds;
                    }
                    break;
                case State.Flee:
                    if (distance < SafeDistance) threat = player;
                    Run(dt);
                    // 갇혀서 더 못 달아나면 그 자리에서 쉰다. 예전에는 사람이 멀어질 때까지 끝없이 뛰었다(12-23 사용자).
                    if (corner.Cornered(body.position, dt))
                    {
                        calm = IslandField.CalmAfter;
                        BeginRest();
                    }
                    else if (timer <= 0 && distance > SafeDistance) BeginRest();
                    else if (timer <= 0) timer = 1;
                    break;
            }
            Animate(dt);
        }

        bool Sees(Vector3 player) => island.Aware(body.position, .3f, player);

        void BeginRest()
        {
            state = State.Rest;
            timer = Random.Range(4f, 10f);
            speed = 0;
        }

        // 쉬다가 가끔 굴 가운데 쪽으로 몇 걸음 옮긴다(굴 밖으로 흩어지지 않게).
        void BeginWander()
        {
            state = State.Wander;
            timer = Random.Range(1f, 2.5f);
            var toHome = Flat(home - body.position);
            heading = toHome.sqrMagnitude > 1 ? Quaternion.Euler(0, Random.Range(-40f, 40f), 0) * toHome
                : Quaternion.Euler(0, Random.Range(0f, 360f), 0) * Vector3.forward;
        }

        // 위협 반대쪽으로 달아나되, 굴 둘레(Leash)를 넘으면 굴 쪽으로 돌아 달린다(굴 안을 맴돌며 피함).
        float calm;
        IslandField.CornerWatch corner;

        void Run(float dt)
        {
            float target = FleeSpeed * Scale;
            speed = Mathf.MoveTowards(speed, target, target / FleeRamp * dt);
            var away = Flat(body.position - threat);
            if (away.sqrMagnitude < .01f) away = Flat(body.forward);
            away.Normalize();
            var fromHome = Flat(body.position - home);
            if (fromHome.magnitude > Leash)
            {
                // 굴 둘레를 따라 위협에서 먼 쪽으로 돈다.
                var round = Vector3.Cross(Vector3.up, fromHome.normalized);
                if (Vector3.Dot(round, away) < 0) round = -round;
                away = (round - fromHome.normalized * .6f).normalized;
            }
            heading = Vector3.RotateTowards(Flat(body.forward), away, 400 * Mathf.Deg2Rad * dt, 0);
            Face(heading, 720 * dt);
            if (!Move(heading, speed * dt)) heading = Quaternion.Euler(0, Random.Range(60f, 120f) * (Random.value < .5f ? 1 : -1), 0) * heading;
        }

        static float FlatGap(Vector3 a, Vector3 b)
        {
            var d = a - b; d.y = 0;
            return d.sqrMagnitude;
        }

        void Face(Vector3 way, float maxDegrees)
        {
            way.y = 0;
            if (way.sqrMagnitude < 1e-4f) return;
            var up = body.up;
            var turned = Vector3.RotateTowards(Flat(body.forward), way.normalized, maxDegrees * Mathf.Deg2Rad, 0);
            body.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(turned, up), up);
        }

        // 지면을 따라 way로 distance만큼 옮긴다(사슴·늑대와 같은 IslandField.SteerStep). 어디로도 못 가면 false.
        bool Move(Vector3 way, float distance)
        {
            if (distance <= 0) return true;
            // 나무 둘레(판다누스 뿌리·갈래 등, IslandField.ForkAway) 안에 들어가 있으면 가려던 쪽 대신 먼저 바깥으로 나온다(12-17 사용자: 모든 짐승이 갈래에 걸림).
            if (island.ForkAway(body.position, body.forward, out var forkOut)) way = forkOut;
            distance *= island.DugPace(body.position, way);
            if (!island.SteerStep(body.position, way, distance, ref steerSide, false, out var next, out var normal, out var used))
            {
                stuck += Time.deltaTime;
                if (stuck > StuckSeconds && island.Unwedge(body.position, out var free, out _))
                {
                    stuck = 0;
                    body.position = free;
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
            float travel = Vector3.Distance(next, body.position);
            travelSpeed = dt > 0 ? travel / dt : 0;
            phase = Mathf.Repeat(phase + travel / (RunStride * Scale), 1);
            body.position = next;
            var up = Vector3.Slerp(Vector3.up, normal, .5f);
            var facing = Vector3.RotateTowards(Flat(body.forward), Flat(used), 360 * Mathf.Deg2Rad * dt, 0);
            body.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(facing, up), up);
            return true;
        }

        void Animate(float dt)
        {
            if (Dead)
            {
                // DIE를 끝까지 튼 뒤 마지막 자세로 둔다.
                actTime = Mathf.Min(1, actTime + dt / DieSeconds);
                motion.Act(DieClip, actTime, 1);
                motion.Pose(clock, phase, 0f);
                return;
            }
            if (state == State.Startle)
            {
                actTime = Mathf.Min(1, actTime + dt / StartleSeconds);
                motion.Act(HitClip, actTime, 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.7f, 1, actTime)));
            }
            else motion.Act(HitClip, 0, 0);
            float moving = speed > .05f && travelSpeed > .05f ? 1 : 0;
            run = Mathf.MoveTowards(run, moving, dt * 6);
            motion.Pose(clock, phase, run);
        }

        /// <summary>맞은 몸을 잠깐 하얗게 깜빡인다.</summary>
        public void Flash() => flash.Trigger(.22f);

        public void Dispose()
        {
            motion.Dispose();
            flash.Dispose();
        }
    }
}
