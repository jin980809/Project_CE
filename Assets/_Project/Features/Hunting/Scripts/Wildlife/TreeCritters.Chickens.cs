using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 땅을 돌아다니는 야생 닭(12-23 사용자 요청, Animal pack 모델). 몇 마리가 둥지 자리(home) 둘레에서 모이를 쪼다가 사람이 다가오면 달아난다.
    // 날지 못하는 새라서 맞히기·쓰러짐·줍기·손질·멀티는 새(TreeCritters.Birds.cs)와 같은 길을 쓰고, 여기에는 움직임만 둔다.
    public sealed partial class TreeCritters
    {
        // 클립 순서(FieldMotion 입력): 0 IDLE, 1 WALK, 2 RUN(걸음 둘), 3 EAT, 4 DIE.
        const int ChickenEatClip = 3, ChickenDieClip = 4;
        // 모델 좌표(배율 1): 서 있는 몸 가운데, 쓰러진 몸 가운데와 발, 화살 판정 반지름.
        static readonly Vector3 ChickenMiddle = new Vector3(0, .36f, .02f), ChickenDeadMiddle = new Vector3(-.3f, .11f, 0),
            ChickenDeadFeet = new Vector3(-.03f, .10f, .08f);
        const float ChickenRadius = .19f;
        // 빠르기(m/s). 처음에는 생존자 전력질주(5.6)보다 조금 느리고, TireStart~TireEnd초 쫓기면 지쳐서 ChickenTired까지 느려진다.
        // 전력질주로 계속 쫓아야 겨우 잡게 맞췄다(12-23 사용자). 걸어서는 못 잡는다.
        const float ChickenWalk = .45f, ChickenRun = 5.1f, ChickenTired = 4.4f, TireStart = 6, TireEnd = 10, ChickenTurn = 420;
        // 푸드득 뛰기: 사람이 HopNear(m) 안까지 쫓아오면 날개를 치며 HopHeight(m)로 뛰어 빠져나간다. HopSeconds 동안 HopSpeed배로 빠르다.
        const float HopNear = 2.6f, HopSeconds = .7f, HopHeight = .8f, HopSpeed = 1.3f, HopEvery = 3.5f, WingRate = 9;
        // 한 걸음 주기에 나가는 거리(m, 배율 1). 달리기는 원래(.5m)대로면 다리가 너무 빨리 돌아 넉넉히 잡는다.
        const float WalkStride = .5f, RunStride = 1.3f;
        // 사람이 이만큼(m) 안에 오면 달아나고, 이만큼 멀어지면 멈춘다.
        const float ChickenAlarm = 5.5f, ChickenSafe = 12;
        // 평소 돌아다니는 범위(m)와, 막혔을 때 옆으로 비켜 달리는 시간(초).
        const float ChickenRoam = 6, VeerSeconds = .6f;
        // 동작 번호(멀티).
        const byte StandAct = 0, WalkAct = 1, RunAct = 2, EatAct = 3, HopAct = 4;
        // 닭들이 함께 쓰는 날개 메시(처음 쓸 때 만들고 meshes와 함께 치운다).
        Mesh wingMesh;

        /// <summary>방장(혼자): at(땅)에 닭 한 마리를 둔다. home 둘레를 돌아다닌다.</summary>
        internal bool AddChicken(Vector3 at, Vector3 home)
        {
            var c = MakeChicken(at, Quaternion.Euler(0, Random.Range(0f, 360f), 0));
            if (c == null) return false;
            c.home = home;
            c.netId = island.AnnounceBird(c);
            return true;
        }

        /// <summary>참가자: 방장이 만든 닭.</summary>
        internal Critter AddRemoteChicken(long id, Vector3 position, Quaternion rotation)
        {
            var c = MakeChicken(position, rotation);
            if (c == null) return null;
            c.netId = id;
            SetPose(c, position, rotation, StandAct);
            return c;
        }

        Critter MakeChicken(Vector3 at, Quaternion rotation)
        {
            if (!PackModels.Prefab(PackSpecies.Chicken))
            {
                Debug.LogWarning("닭 모델이 없습니다: Resources/Hunting/Models/" + PackModels.Folder(PackSpecies.Chicken));
                return null;
            }
            var root = new GameObject("Chicken " + (++birdCount)).transform;
            root.SetParent(group, false);
            root.SetPositionAndRotation(at, rotation);
            // 크기는 몸(root)에 준다. 판정·매달기 좌표가 모두 root 기준이다.
            root.localScale = Vector3.one * PackModels.Scale(PackSpecies.Chicken);
            // 뛸 때는 몸(root)은 땅에 두고 pose만 띄운다. 길 찾기와 멀티 위치가 땅 기준이라서다.
            var pose = new GameObject("Pose").transform;
            pose.SetParent(root, false);
            var model = Object.Instantiate(PackModels.Prefab(PackSpecies.Chicken), pose, false);
            var renderers = model.GetComponentsInChildren<Renderer>();
            if (!wingMesh) meshes.Add(wingMesh = ChickenWings.Build());
            // 동작을 틀기 전(기본 자세)에 붙여야 어깨 자리가 맞는다.
            var wings = new ChickenWings(model.transform, wingMesh, renderers.Length > 0 ? renderers[0].sharedMaterial : paint);
            var c = new Critter { bird = true, chicken = true, root = root, state = State.Perch, yaw = rotation.eulerAngles.y,
                timer = Random.Range(1f, 5f), clock = Random.value * 10, eat = -1, hop = -1, pose = pose, wings = wings, renderers = renderers,
                motion = new FieldMotion(model, PackModels.Folder(PackSpecies.Chicken), 2, "IDLE", "WALK", "RUN", "EAT", "DIE") };
            critters.Add(c);
            AnimateChicken(c, 0);
            return c;
        }

        void Chicken(Critter c, float dt, Vector3 camera)
        {
            if (dt <= 0) return;
            var before = c.root.position;
            if (island.RemoteWildlife) Follow(c, dt);
            else
            {
                var player = island.NearestPlayer(before);
                // 아무도 볼 수 없이 먼 닭은 쉬게 둔다(땅 찾기 비용).
                if (Flat(before, player) < BirdDraw)
                {
                    IslandField.PennedStep = c.tame != null;
                    Think(c, dt, player);
                    IslandField.PennedStep = false;
                }
            }
            if (c.hop >= 0 && (c.hop += dt) >= HopSeconds) c.hop = -1;
            float hop = Mathf.Max(0, c.hop) / HopSeconds;
            c.lift = 4 * hop * (1 - hop) * HopHeight;
            float moved = Flat(c.root.position, before);
            c.pace = Mathf.Lerp(c.pace, moved / dt, 1 - Mathf.Exp(-10 * dt));
            c.beat += moved / (Mathf.Lerp(WalkStride, RunStride, RunShare(c)) * c.root.lossyScale.z);
            if (c.eat >= 0 && (c.eat += dt) >= c.motion.Seconds(ChickenEatClip)) c.eat = -1;
            if (Show(c, camera)) AnimateChicken(c, dt);
        }

        static float RunShare(Critter c) => Mathf.InverseLerp(.8f, 1.8f, c.pace);

        static void AnimateChicken(Critter c, float dt)
        {
            // 먹다가 놀라면 고개를 바로 들지 않고 짧게 섞는다.
            c.eatWeight = Mathf.MoveTowards(c.eatWeight, c.eat >= 0 ? 1 : 0, 5 * dt);
            if (c.eat >= 0) c.eatShown = c.eat / c.motion.Seconds(ChickenEatClip);
            c.motion.Act(ChickenEatClip, c.eatShown, c.eatWeight);
            float run = RunShare(c);
            c.motion.Pose(c.clock, c.beat, Mathf.Clamp01(c.pace / .25f) * (1 - run), run);
            c.pose.localPosition = Vector3.up * (c.lift / c.root.lossyScale.y);
            // 내려앉기 조금 전에 날개를 접기 시작한다.
            c.open = Mathf.MoveTowards(c.open, c.hop >= 0 && c.hop < HopSeconds * .9f ? 1 : 0, WingRate * dt);
            c.wings.Pose(c.open, c.clock);
        }

        // 뛰는 중에 맞으면 떠 있던 높이에서 떨어지게 몸을 그 자리로 옮기고, 날개는 접는다.
        static void EndHop(Critter c)
        {
            c.root.position += Vector3.up * c.lift;
            c.lift = c.open = 0;
            c.hop = -1;
            c.pose.localPosition = Vector3.zero;
            c.wings.Pose(0, 0);
        }

        static void Hop(Critter c)
        {
            c.hop = 0;
            c.hopWait = HopEvery;
        }

        void Think(Critter c, float dt, Vector3 player)
        {
            var at = c.root.position;
            var threat = c.scare > 0 ? c.scareFrom : player;
            float gap = Flat(at, threat);
            c.timer -= dt;
            c.veerTime -= dt;
            c.hopWait -= dt;
            c.calm -= dt;
            if (!c.fleeing) c.corner.Reset();
            bool penned = c.fleeing && c.corner.Cornered(at, dt);
            // 쉬는 동안에는 두 배로 빨리 기운을 찾는다.
            c.chased = c.fleeing ? c.chased + dt : Mathf.Max(0, Mathf.Min(c.chased, TireEnd) - 2 * dt);
            if (!c.fleeing && c.tame == null && (c.scare > 0 || gap < ChickenAlarm && c.calm <= 0 && island.Aware(at, .3f, player)))
            {
                c.fleeing = true;
                c.eat = -1;
                c.state = State.Run;
                c.stuck = 0;
                // 놀라는 순간 푸드득 뛰며 달아난다.
                if (c.hopWait <= 0) Hop(c);
            }
            else if (c.fleeing && !penned && c.hop < 0 && c.hopWait <= 0 && Flat(at, player) < HopNear) Hop(c);
            // 멀어졌거나, 목책·벽 너머의 사람이거나, 갇혀서 더 못 달아나면 그만 뛴다(12-23 사용자).
            else if (c.fleeing && (penned || c.scare <= 0 && (gap > ChickenSafe || IslandField.Barred(at, player))))
            {
                c.scare = 0;
                if (gap <= ChickenSafe) c.calm = IslandField.CalmAfter;
                c.fleeing = false;
                c.state = State.Perch;
                c.timer = Random.Range(1.5f, 4f);
                // 멀리 달아났으면 거기서 다시 자리를 잡는다.
                if (Flat(at, c.home) > ChickenRoam * 2) c.home = at;
            }
            if (!c.fleeing && c.snack.HasValue) HeadFor(c, c.snack.Value);
            if (c.state == State.Run)
            {
                var way = c.fleeing ? at - threat : c.to - at;
                way.y = 0;
                if (!c.fleeing && (way.sqrMagnitude < .09f || c.timer <= 0)) Stand(c);
                else
                {
                    if (way.sqrMagnitude < 1e-4f) way = c.root.forward;
                    if (c.veerTime > 0) way = Quaternion.Euler(0, c.veer, 0) * way;
                    c.yaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
                    Step(c, dt);
                }
            }
            else if (c.timer <= 0)
            {
                if (c.eat < 0 && Random.value < .6f)
                {
                    c.eat = 0;
                    c.timer = c.motion.Seconds(ChickenEatClip) + Random.Range(.3f, 1.5f);
                }
                else
                {
                    var step = Random.insideUnitCircle * ChickenRoam;
                    c.to = c.home + new Vector3(step.x, 0, step.y);
                    c.state = State.Run;
                    c.eat = -1;
                    c.timer = 12;
                }
            }
            c.root.rotation = Quaternion.RotateTowards(c.root.rotation, Quaternion.Euler(0, c.yaw, 0), (c.fleeing ? ChickenTurn : ChickenTurn * .4f) * dt);
        }

        // 작물·미끼·먹이통으로 걸어가 쪼아 먹는다(IslandField.Livestock).
        static void HeadFor(Critter c, Vector3 goal)
        {
            c.timer = 2;
            if (IslandField.Arrived(c, goal))
            {
                c.state = State.Perch;
                if (c.eat < 0) c.eat = 0;
                return;
            }
            c.state = State.Run;
            c.eat = -1;
            c.to = goal;
        }

        static void Stand(Critter c)
        {
            c.state = State.Perch;
            c.timer = Random.Range(1f, 4f);
        }

        static float FleeSpeed(Critter c) =>
            Mathf.Lerp(ChickenRun, ChickenTired, Mathf.InverseLerp(TireStart, TireEnd, c.chased)) * (c.hop >= 0 ? HopSpeed : 1);

        // 보는 쪽으로 한 걸음. 나무·바위·물에 막히면 달아날 때는 옆으로 비키고, 평소에는 멈춘다.
        void Step(Critter c, float dt)
        {
            var ahead = c.root.forward;
            ahead.y = 0;
            // 아직 다른 쪽을 보고 있으면 천천히 돌아 나간다.
            float facing = Mathf.Clamp01(1 - Mathf.Abs(Mathf.DeltaAngle(c.root.eulerAngles.y, c.yaw)) / 120);
            if (facing <= 0) return;
            if (island.RatStep(c.root.position, ahead.normalized, (c.fleeing ? FleeSpeed(c) : ChickenWalk) * facing * dt, out var next, out _))
            {
                c.root.position = island.EaseStep(c.root, next);
                c.stuck = 0;
                return;
            }
            if (!c.fleeing && !c.snack.HasValue)
            {
                Stand(c);
                return;
            }
            c.stuck += dt;
            if (c.veerTime <= 0)
            {
                c.veer = Random.Range(60f, 130f) * (Random.value < .5f ? 1 : -1);
                c.veerTime = VeerSeconds;
            }
            if (c.stuck < StuckSeconds) return;
            c.stuck = 0;
            if (island.Unwedge(c.root.position, out var free, out _)) c.root.position = free;
        }

        static byte ChickenAct(Critter c) => c.hop >= 0 ? HopAct : c.eat >= 0 ? EatAct : c.state != State.Run ? StandAct : c.fleeing ? RunAct : WalkAct;

        static void SetChickenAct(Critter c, byte act)
        {
            c.state = act == WalkAct || act == RunAct || act == HopAct ? State.Run : State.Perch;
            if (act == HopAct && c.act != HopAct) c.hop = 0;
            if (act != EatAct) c.eat = -1;
            // 이미 다 먹은 것(-1)과 새로 먹기 시작한 것을 구분하려고 동작이 바뀔 때만 시작한다.
            else if (c.act != EatAct) c.eat = 0;
            c.act = act;
        }
    }
}
