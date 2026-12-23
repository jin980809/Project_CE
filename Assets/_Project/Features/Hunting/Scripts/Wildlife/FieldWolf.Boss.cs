using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 늑대 굴 우두머리(보스)의 공격 패턴(12-17 사용자 요청). 쫓아가다 거리에 따라 셋 중 하나를 쓴다. 쓰기 전에 땅에 붉은 표시로 예고한다.
    //  - 접근기(덮치기): 6~14m. 웅크렸다가 생존자 바로 앞으로 뛰어올라 덮친다. 내려앉는 자리 둘레가 맞는다.
    //  - 원형 공격기(휩쓸기): 6m 안. 몸을 낮춘 뒤 한 바퀴 돌며 둘레를 모두 친다.
    //  - 직선 공격기(돌진): 8~22m. 방향을 정해 두고 곧게 달린다. 지나가는 길에 있는 사람이 맞고, 나무·바위·지은 것에 박으면 휘청인다(공격할 틈).
    // 패턴 사이에는 쉬는 시간이 있고, 체력이 절반 아래면 짧아진다. 패턴 중에는 맞아도 움찔하지 않는다.
    // 판정은 방장에서만 한다. 참가자 화면은 상태 번호(SetAct)로 같은 동작과 예고 표시(덮치기 자리 제외)를 보여 준다.
    public sealed partial class FieldWolf
    {
        // 패턴 사이 쉬는 시간(초)과 체력이 절반 아래일 때 곱하는 비율.
        const float SkillGapMin = 2.5f, SkillGapMax = 4.5f, EnragedGap = .6f;
        // 덮치기: 쓰는 거리, 웅크리는 시간, 나는 시간, 높이, 생존자 앞 어디에 내려앉는지, 맞는 둘레·피해.
        const float LeapNear = 6, LeapFar = 14, LeapAimSeconds = .6f, LeapSeconds = .55f, LeapArc = 1.4f, LeapShort = 1f;
        const float LeapRadius = 2.2f, LeapDamage = 20;
        // 휩쓸기: 쓰는 거리, 예고 시간, 도는 시간, 맞는 둘레·피해.
        // 맞는 둘레는 12-17 사용자 요청으로 두 배(3.6 → 7.2m).
        const float SpinNear = 6, SpinAimSeconds = .7f, SpinSeconds = .6f, SpinRadius = 7.2f, SpinDamage = 18;
        // 돌진: 쓰는 거리, 예고 시간(앞 DashTrackShare 동안은 생존자 쪽으로 돈다), 빠르기, 거리, 길 폭(반), 피해, 박았을 때 휘청이는 시간.
        const float DashNear = 8, DashFar = 22, DashAimSeconds = .9f, DashTrackShare = .55f, DashSpeed = 16, DashLength = 22;
        const float DashHalfWidth = 1.3f, DashDamage = 25, DashStun = 1.6f;

        // 돌진이 지은 것에 닿았다고 보는 거리(m, 몸 가운데에서).
        const float SmashTouch = .9f;

        float skillWait = SkillGapMax, skillTime;
        Vector3 leapFrom, leapTo;
        bool leapKnown, skillStruck;
        float dashLeft;
        readonly List<Vector3> bossTargets = new List<Vector3>();
        readonly bool[] dashHit = new bool[8];
        BossMarker marker;

        bool InSkill => state >= State.LeapAim && state <= State.Dash || state == State.Rally;

        // 하울링 소환(12-17 사용자): 그 자리에서 RallySeconds 동안 울부짖으면 순찰 무리(2마리)가 거들러 온다(WildlifeSpawner.TickBossHelp).
        // 거들던 무리가 모두 잡혀 부를 무리가 있을 때만(HelpReady) 쓴다.
        const float RallySeconds = 2.6f;
        bool helpCalled;

        /// <summary>방장: 부를 순찰 무리가 있다(스포너가 정함). 그때만 하울링 소환 패턴을 쓴다.</summary>
        public bool HelpReady { get; set; }

        /// <summary>방장: 하울링 소환을 마쳤으면 true를 한 번 돌려준다.</summary>
        public bool TakeHelpCall()
        {
            bool called = helpCalled;
            helpCalled = false;
            return called;
        }

        // 인원수에 따른 보스 체력 배율(12-18 기획: 1인 240, 한 명마다 +96 → 6인 720, 한 명마다 +0.4). 나올 때 정하고 싸우는 중에는 바꾸지 않는다.
        // 받는 피해를 이만큼 나눠 적용한다(체력 바는 비율이라 그대로 맞음).
        // 시트 GlobalConfig AlphaWolfHPPerExtraPlayer(4000 = 40%).
        static float BossHealthPerPlayer => (ProjectCE.Core.Tables.Config.AlphaWolfHPPerExtraPlayer ?? 4000) / 10000f;
        float bossHealthScale = 1;

        /// <summary>방장: 지금 인원(players)에 맞춰 보스 체력 배율을 정한다.</summary>
        public void ScaleBossHealth(int players) => bossHealthScale = 1 + BossHealthPerPlayer * Mathf.Max(0, players - 1);

        /// <summary>체력 비율(0~1). 보스 체력 바에 쓴다.</summary>
        public float HealthShare => Mathf.Clamp01(wound.Health / MaxHealth);

        // 방장: 굴에 들어온 사람을 스스로 쫓는 중(IslandField.BossTarget). 이때는 멀어져도 포기하지 않는다.
        bool hunting;

        /// <summary>지키는 구역에 사람이 들어왔다: 돌아다니던 중이면 바로 알아채고(울부짖고) 덤빈다.</summary>
        public void Provoke()
        {
            if (Dead || calm > 0) return;
            if (state == State.Wander || state == State.Track || state == State.Howl) Spotted();
        }

        /// <summary>굴 우두머리: 굴에 들어온 사람을 쫓게 한다(on). 돌아다니던 중이면 바로 알아챈다.</summary>
        public void Hunt(bool on)
        {
            hunting = on;
            if (!on || Dead || calm > 0) return;
            if (state == State.Wander || state == State.Track || state == State.Howl) Spotted();
        }

        /// <summary>굴에 들어온 사람과 싸우는 중(굴 순찰 늑대가 거들러 온다).</summary>
        public bool Fighting => hunting && !Dead;

        // 굴 안에 숨어 있다가(Lurk) 굴 도입 연출이 시작되면 입구까지 속보로 걸어 나와 울부짖는다(12-17 사용자). 사람이 굴 가까이 오면
        // 달려 나와 바로 덤빈다. 혼자면 연출 동안 시간이 멈추므로 IslandField가 연출 시간으로 부른다.
        // 굴 안은 지붕이 있어 땅을 아래로 재면 지붕에 닿으므로, 나올 때는 길 높이를 통 자리에서 입구까지 고르게 옮긴다.
        // 도입 연출에서는 굴 전경 컷(섬 생성 DenWideSeconds 2.2초)이 끝날 무렵 나오기 시작해 우두머리 컷에 걸어 나오는 모습이 담기게 한다.
        const float RushShare = .9f, IntroDelay = 2f;
        bool lurking, emerging, rushing;
        float emergeDelay;
        Vector3 emergeFrom, emergeTo;

        public bool Lurking => lurking && !Dead;
        public bool Emerging => emerging && !Dead;

        public void Lurk(Vector3 gate)
        {
            lurking = true;
            emergeTo = gate;
            state = State.Wander;
            moving = false;
        }

        // 굴 안에서 가만히 서 있는다.
        public void TickLurk(float dt)
        {
            flash.Tick(dt);
            wound.Tick(dt, body.position, !Dead);
            if (Dead) return;
            clock += dt;
            speed = travelSpeed = 0;
            velocity = Vector3.zero;
            Animate(dt);
        }

        /// <summary>굴 안에서 입구로 나온다. rush면 달려 나와 바로 쫓고, 아니면(도입 연출) 속보로 나와 울부짖는다.</summary>
        public void Emerge(bool rush)
        {
            if (!Lurking) return;
            lurking = false;
            emerging = true;
            rushing = rush;
            emergeDelay = rush ? 0 : IntroDelay;
            emergeFrom = body.position;
            state = State.Wander;
            moving = false;
            marker?.Hide();
        }

        public void TickEmerge(float dt)
        {
            flash.Tick(dt);
            wound.Tick(dt, body.position, !Dead);
            if (Dead)
            {
                emerging = false;
                return;
            }
            clock += dt;
            if (emergeDelay > 0)
            {
                emergeDelay -= dt;
                speed = travelSpeed = 0;
                Animate(dt);
                return;
            }
            var gap = emergeTo - body.position; gap.y = 0;
            var whole = emergeTo - emergeFrom; whole.y = 0;
            float pace = rushing ? ChaseSpeed * RushShare : TrotSpeed * Scale;
            float left = gap.magnitude, step = Mathf.Min(left, pace * dt);
            var way = Flat(gap);
            var next = body.position + way * step;
            float done = whole.magnitude > .01f ? 1 - (left - step) / whole.magnitude : 1;
            next.y = Mathf.Lerp(emergeFrom.y, emergeTo.y, done);
            body.position = next;
            Face(way, 540 * dt);
            speed = travelSpeed = dt > 0 ? step / dt : 0;
            velocity = way * speed;
            Advance(step);
            if (left - step <= .05f)
            {
                emerging = false;
                velocity = Vector3.zero;
                if (rushing) BeginChase();
                else
                {
                    // 입구에 서서 울부짖는다.
                    speed = travelSpeed = 0;
                    state = State.Howl;
                    timer = HowlSeconds;
                }
            }
            Animate(dt);
        }

        // 쫓는 중에 부른다. 패턴을 시작했으면 true.
        bool TryBossSkill(Vector3 player, float distance)
        {
            if (!Alpha || skillWait > 0 || island.Repels(player)) return false;
            if (HelpReady) BeginSkill(State.Rally, player);
            else if (distance < SpinNear) BeginSkill(State.SpinAim, player);
            else if (distance >= DashNear && distance <= DashFar && (distance > LeapFar || Random.value < .5f)) BeginSkill(State.DashAim, player);
            else if (distance >= LeapNear && distance <= LeapFar) BeginSkill(State.LeapAim, player);
            else return false;
            return true;
        }

        void BeginSkill(State next, Vector3 player)
        {
            state = next;
            skillTime = 0;
            skillStruck = false;
            speed = 0;
            moving = false;
            heading = Flat(player - body.position);
            if (next == State.LeapAim) AimLeap(player);
        }

        // 덮칠 자리가 바위 밑·속이면 우두머리 쪽으로 이만큼(m)씩 당겨 가며 내려앉을 땅을 찾는다.
        // 가는 길이 막혔는지 볼 높이(m, 몸통쯤).
        const float LeapPullBack = .5f, LeapSight = .6f;

        void AimLeap(Vector3 player)
        {
            leapFrom = body.position;
            var toward = Flat(player - body.position);
            var spot = player - toward * LeapShort;
            // 12-18 사용자: 우두머리가 늑대 굴에 계속 낌. 굴 옆 턱에 선 사람을 덮치면 그 밑 땅(굴 벽 속)에 내려앉아 한 걸음도 못 나왔다.
            // 내려앉을 수 있는 땅이 나올 때까지 우두머리 쪽으로 당기고, 끝까지 없으면 제자리에서 덮친다.
            // 굴 벽·바위 너머로는 뛰어 넘지 않는다(굴 밖에서 벽을 뚫고 굴 안에 내려앉지 않게).
            var gap = spot - body.position; gap.y = 0;
            float reach = gap.magnitude;
            var from = body.position + Vector3.up * LeapSight;
            leapTo = body.position;
            for (float back = 0; back < reach; back += LeapPullBack)
                if (island.LandingPoint(spot - toward * back, out var ground) && island.ClearLine(from, ground + Vector3.up * LeapSight)
                    && !island.WallBetween(body.position, ground))
                {
                    leapTo = ground;
                    break;
                }
            leapKnown = true;
        }

        void EndSkill()
        {
            float gap = Random.Range(SkillGapMin, SkillGapMax) * (HealthShare < .5f ? EnragedGap : 1);
            skillWait = gap;
            leapKnown = false;
            BeginChase();
        }

        // Tick(방장)에서 패턴 상태일 때 부른다.
        void BossTick(float dt, Vector3 player)
        {
            skillTime += dt;
            var toPlayer = Flat(player - body.position);
            switch (state)
            {
                case State.LeapAim:
                    // 웅크린 채 생존자 쪽을 본다. 내려앉을 자리는 끝까지 생존자를 따라간다(웅크리는 동안 비키면 피할 수 있게 마지막에 정함).
                    Face(toPlayer, GrowlTurn * dt);
                    if (skillTime < LeapAimSeconds * .7f) AimLeap(player);
                    if (skillTime < LeapAimSeconds) break;
                    state = State.Leap;
                    skillTime = 0;
                    leapFrom = body.position;
                    break;
                case State.Leap:
                {
                    float t = Mathf.Clamp01(skillTime / LeapSeconds);
                    var before = body.position;
                    body.position = Vector3.Lerp(leapFrom, leapTo, t) + Vector3.up * (LeapArc * 4 * t * (1 - t));
                    velocity = dt > 0 ? (body.position - before) / dt : Vector3.zero;
                    Face(leapTo - leapFrom, 720 * dt);
                    if (t < 1) break;
                    StrikeAround(leapTo, LeapRadius, LeapDamage, .8f);
                    velocity = Vector3.zero;
                    EndSkill();
                    break;
                }
                case State.SpinAim:
                    Face(toPlayer, GrowlTurn * dt);
                    if (skillTime < SpinAimSeconds) break;
                    state = State.Spin;
                    skillTime = 0;
                    break;
                case State.Spin:
                    // 한 바퀴 돌며 가운데쯤에서 둘레를 친다.
                    body.rotation = Quaternion.AngleAxis(360 / SpinSeconds * dt, Vector3.up) * body.rotation;
                    if (!skillStruck && skillTime >= SpinSeconds * .5f)
                    {
                        skillStruck = true;
                        StrikeAround(body.position, SpinRadius, SpinDamage, 1);
                    }
                    if (skillTime >= SpinSeconds) EndSkill();
                    break;
                case State.Rally:
                    Face(toPlayer, GrowlTurn * dt);
                    if (skillTime < RallySeconds) break;
                    helpCalled = true;
                    HelpReady = false;
                    EndSkill();
                    break;
                case State.DashAim:
                    if (skillTime < DashAimSeconds * DashTrackShare) Face(toPlayer, GrowlTurn * dt);
                    if (skillTime < DashAimSeconds) break;
                    state = State.Dash;
                    skillTime = 0;
                    dashLeft = DashLength;
                    heading = Flat(body.forward);
                    System.Array.Clear(dashHit, 0, dashHit.Length);
                    break;
                case State.Dash:
                {
                    speed = DashSpeed;
                    float step = Mathf.Min(dashLeft, DashSpeed * dt);
                    var from = body.position;
                    // 지은 것에 박으면 그것을 부수고 휘청인다(12-23 사용자).
                    if (IslandField.Smash(from, heading, SmashTouch + step) || !Move(heading, step, false))
                    {
                        // 나무·바위에 박았다: 휘청인다(때릴 틈).
                        leapKnown = false;
                        skillWait = Random.Range(SkillGapMin, SkillGapMax);
                        state = State.Thrown;
                        timer = DashStun;
                        speed = 0;
                        flash.Trigger(.22f);
                        break;
                    }
                    dashLeft -= step;
                    StrikeAlong(from, body.position);
                    if (dashLeft > .01f) break;
                    speed = 0;
                    EndSkill();
                    break;
                }
            }
        }

        // center 둘레 radius 안의 생존자를 모두 친다(바깥쪽으로 밀림).
        void StrikeAround(Vector3 center, float radius, float damage, float push)
        {
            island.GetPlayerPositions(bossTargets);
            foreach (var p in bossTargets)
            {
                var gap = p - center;
                if (Mathf.Abs(gap.y) > 2f) continue;
                gap.y = 0;
                if (gap.sqrMagnitude > radius * radius) continue;
                island.Gore(center, Flat(gap) * push, damage, p);
            }
        }

        // 돌진하며 지나간 길(from → to)의 폭 안에 있는 생존자를 친다. 한 번 돌진에 한 사람은 한 번만.
        void StrikeAlong(Vector3 from, Vector3 to)
        {
            island.GetPlayerPositions(bossTargets);
            var way = Flat(to - from);
            for (int i = 0; i < bossTargets.Count && i < dashHit.Length; i++)
            {
                if (dashHit[i]) continue;
                var p = bossTargets[i];
                if (Mathf.Abs(p.y - to.y) > 2f) continue;
                // 앞쪽 몸 길이만큼까지 본다(주둥이가 먼저 닿음).
                var nose = to + way * 1.2f;
                if (DistanceToSegment(p, from, nose) > DashHalfWidth) continue;
                dashHit[i] = true;
                var side = Vector3.Cross(Vector3.up, way);
                if (Vector3.Dot(p - to, side) < 0) side = -side;
                island.Gore(to, (way + side).normalized * .8f, DashDamage, p);
            }
        }

        static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            p.y = a.y = b.y = 0;
            var ab = b - a;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0;
            return Vector3.Distance(p, a + ab * t);
        }

        // 예고 표시. 방장·참가자 모두 매 프레임 부른다.
        void BossVisuals(float dt)
        {
            if (!Alpha) return;
            if (skillWait > 0) skillWait -= dt;
            bool show = !Dead && (state == State.SpinAim || state == State.DashAim || state == State.LeapAim && leapKnown);
            if (!show)
            {
                marker?.Hide();
                return;
            }
            if (marker == null) marker = new BossMarker(island);
            switch (state)
            {
                // 안을 채우는 빨간 면이 예고 시간에 맞춰 차오르고, 다 차면 스킬이 나간다(BossTick이 같은 시간으로 넘어감).
                case State.SpinAim: marker.Circle(body.position, SpinRadius, skillTime / SpinAimSeconds); break;
                case State.LeapAim: marker.Circle(leapTo, LeapRadius, skillTime / LeapAimSeconds, body.position); break;
                case State.DashAim: marker.Lane(body.position, Flat(body.forward), DashLength, DashHalfWidth, skillTime / DashAimSeconds); break;
            }
        }

        // 패턴 동작 클립. 없으면 -1.
        bool BossClip(out int clip, out float time)
        {
            clip = -1;
            time = 0;
            switch (state)
            {
                case State.LeapAim:
                case State.SpinAim:
                case State.DashAim:
                    clip = GrowlClip;
                    time = Mathf.Repeat(clock / growlLoop, 1);
                    return true;
                case State.Leap:
                    clip = AttackClip;
                    time = Mathf.Clamp01(skillTime / LeapSeconds) * .75f;
                    return true;
                case State.Spin:
                    clip = AttackClip;
                    time = Mathf.Clamp01(skillTime / SpinSeconds);
                    return true;
                case State.Rally:
                    clip = HowlClip;
                    time = Mathf.Clamp01(skillTime / RallySeconds);
                    return true;
            }
            return false;
        }

        void DisposeBoss() => marker?.Dispose();

        // 땅에 그리는 붉은 예고: 테두리 선(LineRenderer)과 안을 채우는 면(Mesh). 면은 스킬을 쓰기까지 남은 시간만큼 보스 쪽에서
        // 바깥 테두리까지 차오르고, 다 차는 순간 스킬이 나간다(12-17 사용자). 땅 높이를 따라 조금 띄운다.
        //  - 휩쓸기(보스 둘레 원): 가운데(보스)에서 바깥으로 둥글게 커진다.
        //  - 덮치기(내려앉을 자리 원): 보스 쪽 가장자리에서 반대쪽 가장자리로 쓸고 간다.
        //  - 돌진(길): 보스 자리에서 길 끝으로 뻗어 간다.
        sealed class BossMarker
        {
            const int CirclePoints = 48, Rings = 4, RingPoints = 24, Rows = 12;
            const float Lift = .12f, FillLift = .1f, Width = .14f;
            static readonly Color Warn = new Color(1f, .15f, .1f, .85f);
            static readonly Color Fill = new Color(1f, .1f, .05f, .42f);

            readonly IslandField island;
            readonly GameObject go;
            readonly LineRenderer line;
            readonly Mesh mesh;
            readonly Material material;
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<Color> colors = new List<Color>();
            readonly List<int> triangles = new List<int>();

            public BossMarker(IslandField island)
            {
                this.island = island;
                go = new GameObject("Boss wolf marker");
                line = go.AddComponent<LineRenderer>();
                var shader = Shader.Find("Sprites/Default");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
                material = new Material(shader);
                line.sharedMaterial = material;
                line.startColor = line.endColor = Warn;
                line.startWidth = line.endWidth = Width;
                line.useWorldSpace = true;
                line.loop = true;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                // 채우는 면은 월드 좌표로 만든다(오브젝트는 원점에 둠).
                var fill = new GameObject("Fill");
                fill.transform.SetParent(go.transform, false);
                mesh = new Mesh { name = "Boss wolf marker fill" };
                mesh.MarkDynamic();
                fill.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = fill.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                go.SetActive(false);
            }

            Vector3 OnGround(Vector3 p, float lift = Lift) => island.GroundPoint(p, out var g) ? g + Vector3.up * lift : p + Vector3.up * lift;

            /// <summary>원. from이 있으면 그쪽 가장자리에서 반대쪽으로 쓸며 차고, 없으면 가운데에서 바깥으로 찬다. fill 0~1.</summary>
            public void Circle(Vector3 center, float radius, float fill, Vector3? from = null)
            {
                go.SetActive(true);
                line.positionCount = CirclePoints;
                for (int i = 0; i < CirclePoints; i++)
                {
                    float a = i * Mathf.PI * 2 / CirclePoints;
                    line.SetPosition(i, OnGround(center + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius));
                }
                Begin();
                fill = Mathf.Clamp01(fill);
                if (fill <= 0) { End(); return; }
                if (from is Vector3 side)
                {
                    // 보스 쪽(-way) 가장자리에서 cut까지 가로줄을 쌓는다. 줄 폭은 원의 현.
                    var way = center - side; way.y = 0;
                    way = way.sqrMagnitude > 1e-4f ? way.normalized : Vector3.forward;
                    var across = Vector3.Cross(Vector3.up, way);
                    float cut = -radius + 2 * radius * fill;
                    for (int r = 0; r <= Rows; r++)
                    {
                        float d = Mathf.Lerp(-radius, cut, r / (float)Rows);
                        float half = Mathf.Sqrt(Mathf.Max(0, radius * radius - d * d));
                        Pair(center + way * d, across * half);
                    }
                    Strip(Rows);
                }
                else
                {
                    // 가운데 한 점과 둥근 고리들.
                    float size = radius * fill;
                    Add(center);
                    for (int r = 1; r <= Rings; r++)
                        for (int i = 0; i < RingPoints; i++)
                        {
                            float a = i * Mathf.PI * 2 / RingPoints;
                            Add(center + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (size * r / Rings));
                        }
                    for (int i = 0; i < RingPoints; i++)
                    {
                        int next = (i + 1) % RingPoints;
                        triangles.Add(0); triangles.Add(1 + next); triangles.Add(1 + i);
                    }
                    for (int r = 1; r < Rings; r++)
                    {
                        int inner = 1 + (r - 1) * RingPoints, outer = 1 + r * RingPoints;
                        for (int i = 0; i < RingPoints; i++)
                        {
                            int next = (i + 1) % RingPoints;
                            triangles.Add(inner + i); triangles.Add(inner + next); triangles.Add(outer + i);
                            triangles.Add(inner + next); triangles.Add(outer + next); triangles.Add(outer + i);
                        }
                    }
                }
                End();
            }

            /// <summary>보스 자리(from)에서 way로 length만큼 뻗는 길. 보스 쪽에서 길 끝으로 찬다. fill 0~1.</summary>
            public void Lane(Vector3 from, Vector3 way, float length, float halfWidth, float fill)
            {
                go.SetActive(true);
                var side = Vector3.Cross(Vector3.up, way) * halfWidth;
                var end = from + way * length;
                line.positionCount = 4;
                line.SetPosition(0, OnGround(from - side));
                line.SetPosition(1, OnGround(end - side));
                line.SetPosition(2, OnGround(end + side));
                line.SetPosition(3, OnGround(from + side));
                Begin();
                fill = Mathf.Clamp01(fill);
                if (fill > 0)
                {
                    for (int r = 0; r <= Rows; r++)
                        Pair(from + way * (length * fill * r / Rows), side);
                    Strip(Rows);
                }
                End();
            }

            void Begin()
            {
                vertices.Clear();
                colors.Clear();
                triangles.Clear();
            }

            void Add(Vector3 p)
            {
                vertices.Add(OnGround(p, FillLift));
                colors.Add(Fill);
            }

            // 가운데 p에서 양옆(±side) 두 점.
            void Pair(Vector3 p, Vector3 side)
            {
                Add(p - side);
                Add(p + side);
            }

            // Pair로 쌓은 rows+1 줄을 띠로 잇는다. 위에서 보든 아래에서 보든 보이게 양면으로.
            void Strip(int rows)
            {
                for (int r = 0; r < rows; r++)
                {
                    int a = r * 2, b = a + 1, c = a + 2, d = a + 3;
                    triangles.Add(a); triangles.Add(c); triangles.Add(b);
                    triangles.Add(b); triangles.Add(c); triangles.Add(d);
                    triangles.Add(a); triangles.Add(b); triangles.Add(c);
                    triangles.Add(b); triangles.Add(d); triangles.Add(c);
                }
            }

            void End()
            {
                mesh.Clear();
                mesh.SetVertices(vertices);
                mesh.SetColors(colors);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateBounds();
            }

            public void Hide()
            {
                if (go.activeSelf) go.SetActive(false);
            }

            public void Dispose()
            {
                Object.Destroy(go);
                Object.Destroy(mesh);
                Object.Destroy(material);
            }
        }
    }
}
