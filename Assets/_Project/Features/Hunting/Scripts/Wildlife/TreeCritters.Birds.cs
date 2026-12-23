using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 나뭇가지에 앉고 날아다니는 새(파랑새 모델, 12-22 기획 C36). 섬에서는 WorldGen이 준 가지 자리(Core IBirdPerches)에,
    // 그 밖의 씬(HuntingTest)에서는 CritterTree 자리에 앉는다. 움직임은 방장(혼자)이 정하고, 참가자 화면은 Follow로 따라간다.
    // 맞으면 물리로 구르지 않고 정한 자리로 떨어진다: 가지에 걸려 손이 닿지 않는 일이 없고, 모든 PC에서 같은 곳에 눕는다.
    public sealed partial class TreeCritters
    {
        const string BirdModel = "BlueBird/CE_BlueBird";
        // 원본 길이가 약 .57m라 .7배면 40cm쯤이다. 기획의 23cm(.4배)는 플레이해 보니 너무 작았다(12-22 사용자).
        const float BirdScale = .7f;
        // 클립 순서(FieldMotion 입력): 0 IDLE, 1 FLY, 2 DIE.
        const int DieClip = 2;
        // FLY 클립 한 번에 날개를 두 번 친다. 작은 새라 원래 빠르기(초당 2.5번)보다 빨리 돌린다.
        const float FlyRate = 1.7f, AirRate = 6, TurnRate = 9, PerchTurn = 200;
        // 모델 좌표(배율 1): 앉은 몸 가운데, 나는 몸 가운데(FLY는 몸이 떠 있다), 쓰러진 몸 가운데와 발.
        static readonly Vector3 PerchedMiddle = new Vector3(0, .16f, .08f), FlyingMiddle = new Vector3(0, .43f, .10f),
            DeadMiddle = new Vector3(.08f, .10f, .07f), DeadFeet = new Vector3(-.02f, .10f, .05f);
        // 화살 판정 반지름(배율 1). 몸이 작아 겨누기 어렵지 않게 조금 넉넉하다.
        const float BirdRadius = .2f;
        // 섬 가지 자리는 나무마다 한두 곳이라 HuntingTest보다 멀리 옮겨 다닌다. 놀라 달아날 때도 이보다 먼 나무로는 가지 않는다.
        const float IslandWander = 45, IslandFlee = 150;
        // 나는 길 가운데는 땅에서 이만큼(m) 위로 지나간다.
        const float FlyClear = 3;
        // 이보다 멀면(m) 너무 작아 보이지 않으므로 그리지도 움직이지도 않는다.
        const float BirdDraw = 110;
        // 떨어지기: 맞은 쪽으로 밀리는 거리(m), 나는 중이면 가던 쪽으로 더 가는 거리, 중력, 쓰러지는 동작 시간.
        const float FallPush = .6f, FallCarry = 1.2f, FallGravity = 9.8f, DieSeconds = .8f;
        // 떨어질 곳이 지금보다 이만큼(m) 넘게 높으면 머리 위 절벽·바위 윗면을 찾은 것이라 쓰지 않는다.
        const float FallRise = .3f;
        // 처음 채울 때 시작 자리에서 NearStart(m) 안에 둘 마릿수. 섬이 넓어 고르게만 흩으면 첫날 한 마리도 못 만난다.
        const int StartBirds = 4;
        const float NearStart = 120, StartClear = 20, BirdApart = 25;
        // 아침에 다시 채울 때 사람에게서 이만큼(m) 떨어진 자리에 둔다(눈앞에서 튀어나오지 않게).
        const float RefillClear = 40;
        // 참가자 화면이 방장 위치를 따라가는 빠르기와, 바로 옮기는 거리.
        const float FollowSharpness = 12, FollowSnap = 8;

        bool islandPerches, birdModelMissing;
        int birdCount;

        /// <summary>섬 생성이 준 가지 자리를 쓴다. 섬에는 다람쥐를 두지 않는다(기획 C36).</summary>
        internal void UseIslandPerches(IReadOnlyList<BirdPerch> list)
        {
            islandPerches = true;
            foreach (var p in list) perches.Add(new Perch { seat = p.Seat, island = p });
        }

        internal bool HasPerches => perches.Count > 0;

        internal int LivingBirds
        {
            get
            {
                int n = 0;
                foreach (var c in critters) if (c.bird && !c.chicken && !c.Dead) n++;
                return n;
            }
        }

        /// <summary>새 count마리를 빈 자리에 앉힌다. first: 섬에 처음 두는 것(몇 마리는 시작 자리 근처). 앉힌 마릿수.</summary>
        internal int FillBirds(int count, bool first, Vector3 start, List<Vector3> players)
        {
            int placed = 0;
            for (int i = 0; i < count; i++)
            {
                bool near = first && i < StartBirds;
                var perch = PickSeat(p =>
                {
                    float fromStart = Flat(p.seat, start);
                    if (first) return fromStart > StartClear && (!near || fromStart < NearStart);
                    foreach (var at in players) if (Flat(p.seat, at) < RefillClear) return false;
                    return true;
                });
                // 시작 자리 근처에 판다누스가 없는 섬이면 아무 데나 둔다.
                if (perch == null && near) perch = PickSeat(p => Flat(p.seat, start) > StartClear);
                if (perch == null || AddBird(perch) == null) break;
                placed++;
            }
            return placed;
        }

        /// <summary>테스트 소환: point에서 가까운 빈 자리부터 count마리.</summary>
        internal int FillBirdsNear(Vector3 point, int count, float range)
        {
            int placed = 0;
            for (int i = 0; i < count; i++)
            {
                Perch best = null;
                float gap = range;
                foreach (var p in perches)
                {
                    if (!p.Free || Flat(p.seat, point) >= gap) continue;
                    gap = Flat(p.seat, point);
                    best = p;
                }
                if (best == null || AddBird(best) == null) break;
                placed++;
            }
            return placed;
        }

        // 조건에 맞는 빈 자리 가운데 하나. 다른 새와 BirdApart보다 가까운 자리는 되도록 피한다.
        Perch PickSeat(System.Predicate<Perch> fits)
        {
            Perch any = null, apart = null;
            int seen = 0, seenApart = 0;
            foreach (var p in perches)
            {
                if (!p.Free || !fits(p)) continue;
                if (Random.Range(0, ++seen) == 0) any = p;
                bool crowded = false;
                foreach (var c in critters)
                    if (c.bird && !c.Dead && Flat(c.root.position, p.seat) < BirdApart) { crowded = true; break; }
                if (!crowded && Random.Range(0, ++seenApart) == 0) apart = p;
            }
            return apart ?? any;
        }

        Critter AddBird(Perch perch)
        {
            var c = MakeBird(perch.seat, Quaternion.Euler(0, Random.Range(0f, 360f), 0));
            if (c == null) return null;
            c.perch = perch;
            perch.taken = c;
            c.netId = island.AnnounceBird(c);
            return c;
        }

        /// <summary>참가자: 방장이 만든 새.</summary>
        internal Critter AddRemoteBird(long id, Vector3 position, Quaternion rotation)
        {
            var c = MakeBird(position, rotation);
            if (c == null) return null;
            c.netId = id;
            SetPose(c, position, rotation, 0);
            return c;
        }

        Critter MakeBird(Vector3 at, Quaternion rotation)
        {
            if (birdModelMissing) return null;
            var prefab = Resources.Load<GameObject>("Hunting/Models/" + BirdModel);
            if (!prefab)
            {
                birdModelMissing = true;
                Debug.LogWarning("새 모델이 없습니다: Resources/Hunting/Models/" + BirdModel);
                return null;
            }
            var root = new GameObject("Bird " + (++birdCount)).transform;
            root.SetParent(group, false);
            root.SetPositionAndRotation(at, rotation);
            root.localScale = Vector3.one * BirdScale;
            var model = Object.Instantiate(prefab, root, false);
            var c = new Critter { bird = true, root = root, state = State.Perch, yaw = rotation.eulerAngles.y,
                timer = Random.Range(6f, 18f), clock = Random.value * 10, renderers = model.GetComponentsInChildren<Renderer>(),
                motion = new FieldMotion(model, BirdModel, 1, "IDLE", "FLY", "DIE") };
            critters.Add(c);
            Animate(c, 0);
            return c;
        }

        // ---- 움직임

        void Bird(Critter c, float dt, Vector3 camera)
        {
            var before = c.root.position;
            if (island.RemoteWildlife) Follow(c, dt);
            else if (c.state == State.Perch) Sit(c, dt);
            else Fly(c, dt);
            c.air = Mathf.MoveTowards(c.air, c.state == State.Fly && c.flight < .93f ? 1 : 0, AirRate * dt);
            // 날 때만 가는 쪽을 본다. 참가자는 방장이 보낸 방향을 쓴다.
            if (!island.RemoteWildlife && c.state == State.Fly)
            {
                var way = c.root.position - before;
                way.y *= .3f;
                if (way.sqrMagnitude > 1e-8f)
                    c.root.rotation = Quaternion.Slerp(c.root.rotation, Quaternion.LookRotation(way), 1 - Mathf.Exp(-TurnRate * dt));
            }
            if (Show(c, camera)) Animate(c, dt);
        }

        // 너무 멀면 끈다. 보이는지 돌려준다.
        static bool Show(Critter c, Vector3 camera)
        {
            bool near = (c.root.position - camera).sqrMagnitude < BirdDraw * BirdDraw;
            if (near != c.hidden) return near;
            c.hidden = !near;
            foreach (var r in c.renderers) if (r) r.enabled = near;
            return near;
        }

        static void Animate(Critter c, float dt)
        {
            c.beat += dt * FlyRate / c.motion.Seconds(1);
            c.motion.Pose(c.clock, c.beat, c.air);
        }

        void Sit(Critter c, float dt)
        {
            // 가끔 몸을 조금 돌린다.
            if (Mathf.Repeat(c.clock, 2.9f) < dt) c.yaw += Random.Range(-40f, 40f);
            c.root.rotation = Quaternion.RotateTowards(c.root.rotation, Quaternion.Euler(0, c.yaw, 0), PerchTurn * dt);
            c.root.position = c.perch.seat;
            c.timer -= dt;
            // 앉은 나무가 도끼에 찍히거나 베였으면 바로 떠난다.
            if (!c.perch.Standing) TakeOff(c, c.root.position, true, true);
            else
            {
                var threat = c.scare > 0 ? c.scareFrom : island.NearestPlayer(c.root.position);
                if (c.scare > 0 || Flat(c.root.position, threat) < BirdAlarm && !Walled(c, threat)) TakeOff(c, threat, true);
                else if (c.timer <= 0) TakeOff(c, c.root.position, false);
            }
        }

        // 다음 자리까지 호를 그리며 난다.
        void Fly(Critter c, float dt)
        {
            c.flight = Mathf.Min(1, c.flight + dt / c.flightTime);
            float t = c.flight;
            c.root.position = (1 - t) * (1 - t) * c.from + 2 * (1 - t) * t * c.mid + t * t * c.to;
            if (t < 1) return;
            c.state = State.Perch;
            c.perch = c.target;
            c.target = null;
            c.yaw = c.root.eulerAngles.y;
            c.timer = Random.Range(8f, 20f);
        }

        // anywhere: 앉은 나무가 없어져 꼭 떠나야 한다(거리를 보지 않음).
        void TakeOff(Critter c, Vector3 threat, bool flee, bool anywhere = false)
        {
            Perch best = null;
            float bestScore = float.MinValue, wander = islandPerches ? IslandWander : WanderReach;
            foreach (var p in perches)
            {
                if (!p.Free) continue;
                float fromThreat = Flat(p.seat, threat), away = Flat(p.seat, c.root.position);
                if (!anywhere && (flee ? fromThreat < FleeDistance || away > IslandFlee : away > wander || away < 2)) continue;
                float score = (flee ? -away : 0) + Random.value * 6;
                if (score <= bestScore) continue;
                bestScore = score;
                best = p;
            }
            if (best == null)
            {
                c.timer = Random.Range(3f, 6f);
                return;
            }
            c.perch.taken = null;
            c.perch = null;
            best.taken = c;
            c.target = best;
            c.from = c.root.position;
            c.to = best.seat;
            float far = Vector3.Distance(c.from, c.to);
            c.mid = (c.from + c.to) * .5f + Vector3.up * (FlyLift + .1f * far);
            // 사이에 언덕이 있으면 그 위로 넘는다. 곡선 가운데는 from·to 평균과 mid의 중간 높이다.
            if (island.GroundPoint(c.mid, out var ground))
                c.mid.y = Mathf.Max(c.mid.y, 2 * (ground.y + FlyClear) - (c.from.y + c.to.y) * .5f);
            c.flight = 0;
            c.flightTime = Mathf.Max(.6f, far * 1.25f / FlySpeed);
            c.state = State.Fly;
        }

        // ---- 참가자 화면

        /// <summary>방장: 참가자에게 보낼 지금 동작(새는 1 = 나는 중, 닭은 ChickenAct).</summary>
        internal static byte ActOf(Critter c) => c.chicken ? ChickenAct(c) : (byte)(c.state == State.Fly ? 1 : 0);

        /// <summary>참가자: 방장이 보낸 위치·방향·동작.</summary>
        internal static void SetPose(Critter c, Vector3 position, Quaternion rotation, byte act)
        {
            if (c.Dead) return;
            c.netPos = position;
            c.netRot = rotation;
            if (c.chicken)
            {
                SetChickenAct(c, act);
                return;
            }
            c.flight = 0;
            c.state = act == 1 ? State.Fly : State.Perch;
        }

        static void Follow(Critter c, float dt)
        {
            float k = 1 - Mathf.Exp(-FollowSharpness * dt);
            var at = c.root.position;
            bool jump = (c.netPos - at).sqrMagnitude > FollowSnap * FollowSnap;
            c.root.SetPositionAndRotation(jump ? c.netPos : Vector3.Lerp(at, c.netPos, k), Quaternion.Slerp(c.root.rotation, c.netRot, k));
        }

        // ---- 쓰러짐

        // land: 방장이 정한 누울 자리(참가자). 없으면 여기서 정한다.
        void KillBird(Critter c, Vector3 blow, Vector3? land)
        {
            if (c.chicken) EndHop(c);
            var push = new Vector3(blow.x, 0, blow.z);
            push = push.sqrMagnitude > .01f ? push.normalized * FallPush : Vector3.zero;
            if (c.state == State.Fly) push += Vector3.ProjectOnPlane(c.root.forward, Vector3.up).normalized * FallCarry;
            else c.from = c.to = c.root.position;
            c.state = State.Dead;
            c.dead = 0;
            foreach (var r in c.renderers) if (r) r.enabled = true;
            c.hidden = false;
            Drop(c, push, land);
        }

        // 땅에 누울 자리를 정하고 떨어지기 시작한다.
        void Drop(Critter c, Vector3 push, Vector3? land = null)
        {
            var at = c.root.position;
            var normal = Vector3.up;
            if (land is Vector3 given)
            {
                c.land = given;
                if (!island.LandingAt(given, out _, out normal)) normal = Vector3.up;
            }
            // 민 쪽 땅 → 바로 밑 → 날던 길의 양 끝 나무 밑. 물 위를 날다 맞아도 주울 수 있는 뭍에 떨어진다.
            else if (!Landing(c, at + push, out c.land, out normal) && !Landing(c, at, out c.land, out normal)
                && !Landing(c, c.from, out c.land, out normal) && !Landing(c, c.to, out c.land, out normal))
            {
                c.land = at;
                normal = Vector3.up;
            }
            c.fallFrom = at;
            c.fall = 0;
            c.fallTime = Mathf.Max(.12f, Mathf.Sqrt(2 * Mathf.Max(0, at.y - c.land.y) / FallGravity));
            c.landRot = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0, c.root.eulerAngles.y, 0);
            c.falling = true;
        }

        bool Landing(Critter c, Vector3 at, out Vector3 point, out Vector3 normal) =>
            island.LandingAt(at, out point, out normal) && point.y < c.root.position.y + FallRise;

        void LieBird(Critter c, float dt)
        {
            if (!c.stopped)
            {
                c.dead += dt;
                c.air = Mathf.MoveTowards(c.air, 0, AirRate * dt);
                c.motion.Act(c.chicken ? ChickenDieClip : DieClip, c.dead / DieSeconds, Mathf.Clamp01(c.dead * 8));
                if (c.chicken) c.motion.Pose(c.clock, c.beat, 0, 0);
                else Animate(c, dt);
                // 마지막 자세로 굳힌다.
                if (c.dead >= DieSeconds)
                {
                    c.motion.Stop();
                    c.stopped = true;
                }
            }
            if (!c.falling || c.carried) return;
            c.fall += dt;
            float t = Mathf.Clamp01(c.fall / c.fallTime);
            var at = Vector3.Lerp(c.fallFrom, c.land, t);
            at.y = Mathf.Lerp(c.fallFrom.y, c.land.y, t * t);
            c.root.SetPositionAndRotation(at, Quaternion.Slerp(c.root.rotation, c.landRot, t));
            if (t >= 1) c.falling = false;
        }

        /// <summary>쓰러진 새의 밑을 팠을 때: 구덩이 바닥으로 다시 떨어뜨린다.</summary>
        internal void UnsettleBirds(System.Predicate<Vector3> dugUnder)
        {
            foreach (var c in critters)
                if (c.bird && c.Dead && !c.carried && !c.falling && dugUnder(Middle(c))) Drop(c, Vector3.zero);
        }
    }
}
