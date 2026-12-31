using ProjectCE.Core;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 사다리 오르내리기(통합기획서 8-1 "사다리를 E로 잡고 W, S로 오르내린다").
    // - 사다리 발치 앞이나 꼭대기(올라설 면)에서 [E]: 벽을 보고 사다리에 매달린다. 꼭대기에서 잡으면 맨 위 칸에서 시작한다.
    // - 사다리는 벽 쪽으로 기울어 있어 몸도 사다리를 따라 비스듬히 올라간다(climbHeight는 사다리를 따라 잰 거리).
    // - 매달린 동안 W 오르기, S 내리기. 맨 위에서 W를 계속 누르면 꼭대기 면에 올라서고, 맨 아래에서 S면 땅에 내려선다.
    // - [E]를 다시 누르면 손을 놓아 그 자리에서 떨어진다. 맞아서 비틀거리거나 기절·경직되거나 물에 빠져도 손을 놓친다.
    // - 매달린 동안은 걷기·점프·조준·공격·줍기·채집·제작을 하지 않는다. 연료통을 든 채로는 탈 수 없다(GDD 4-1).
    // - 오르기 클립은 움직인 높이만큼 돈다(SurvivorMotion.Climb). 멈추면 가던 쪽 다음 가로대까지 가서 손발을 딛고 선다.
    // - 꼭대기에 올라서고 꼭대기에서 잡을 때는 전용 클립(SurvivorMotion의 ClimbExit·ClimbEnter)을 틀고, 몸은 그 클립의 진행에 맞춰 옮긴다.
    //   바닥에서 잡고 내려설 때는 잠깐 옮겨 간다(ladderMove).
    public sealed partial class IslandField
    {
        const float ClimbSpeed = 1.6f;
        // 사다리를 잡을 수 있는 거리(m, 평면)와 높이 차.
        const float LadderReach = 1.1f, LadderReachHeight = .8f;
        // 바닥에서 잡기·내려서기에 걸리는 시간(초), 꼭대기에서 잡을 자리로 옮겨 서는 속도(m/s).
        const float LadderMoveSeconds = .3f, LadderWalkSpeed = 2.6f;
        // 올라서는 클립이 이보다(초) 늦어지면 기다리지 않고 끝낸다.
        const float LadderTopLimit = 4f;

        LadderBuilder ladderBuilder;
        LookoutBuilder lookoutBuilder;
        RaftBuilder raftBuilder;
        RaftSailBuilder raftSailBuilder;
        FieldLadder nearLadder, climbLadder;
        bool nearLadderTop;
        float climbHeight;
        // 마지막으로 움직인 쪽(+1 위, -1 아래). 멈출 때 그쪽 가로대에서 선다.
        float climbWay = 1f;

        // 사다리를 잡거나 떠나는 중의 단계: 바닥에서 잡기, 꼭대기에서 잡을 자리에 서기 → 잡고 매달리기, 꼭대기로 올라서기, 바닥에 내려서기.
        enum LadderStep { Grab, TopStand, TopEnter, TopExit, Leave }

        struct LadderMove
        {
            public LadderStep Step;
            public Vector3 From, To;
            public Quaternion Turn;
            public float Seconds, Time;
        }

        LadderMove? ladderMove;
        float climbWeight;

        // 우클릭을 이만큼(초) 누르고 있으면 회수한다. 다른 시설 회수(건설)와 같은 시간.
        const float LadderReclaimSeconds = .5f;
        // 사다리 앞에서 누른 우클릭을 아직 떼지 않음. 그동안 활·창은 겨누지 않는다.
        bool ladderGrip;
        float ladderReclaim;
        FieldLadder reclaimLadder;

        /// <summary>사다리에 매달려 있으면 true.</summary>
        internal bool Climbing => climbLadder != null;

        void RegisterLadder()
        {
            ladderBuilder = new LadderBuilder();
            Facilities.Register(FacilityKind.Ladder, ladderBuilder);
            lookoutBuilder = new LookoutBuilder(this);
            raftBuilder = new RaftBuilder(this);
            Facilities.Register(FacilityKind.Lookout, lookoutBuilder);
            Facilities.Register(FacilityKind.Raft, raftBuilder);
            raftSailBuilder = new RaftSailBuilder();
            Facilities.Register(FacilityKind.RaftSail, raftSailBuilder);
        }

        void UnregisterLadder()
        {
            if (ladderBuilder != null) Facilities.Unregister(FacilityKind.Ladder, ladderBuilder);
            if (lookoutBuilder != null) Facilities.Unregister(FacilityKind.Lookout, lookoutBuilder);
            if (raftBuilder != null) Facilities.Unregister(FacilityKind.Raft, raftBuilder);
            if (raftSailBuilder != null) Facilities.Unregister(FacilityKind.RaftSail, raftSailBuilder);
            if (ladderPreview != null) Destroy(ladderPreview);
        }

        // UpdateTent 바로 뒤에서: 매달려 있으면 오르내리고, 아니면 가까운 사다리를 찾아 E를 받는다.
        void UpdateLadder(float dt)
        {
            nearLadder = null;
            nearLadderSpot = null;
            // 우클릭을 떼기 전까지는 회수하던 손으로 본다(회수하자마자 활을 겨누지 않게).
            if (!HuntInput.AimHeld) ladderGrip = false;
            if (climbLadder != null)
            {
                Climb(dt);
                return;
            }
            bool free = Application.isFocused && !PlayerFocus.CursorWanted && !PlayerFocus.HandsFull && !Resting && !swimming
                && !Health.Fainted && !Picking && !butchering && !treating && !MovementLocked && !Stunned
                && !Airborne && !ActionBusy;
            TellFuelLadder();
            if (!free) return;
            nearLadder = NearestLadder(out nearLadderTop);
            if (nearLadder == null)
            {
                // 누른 채 멀어지면 회수는 처음부터 다시 한다.
                reclaimLadder = null;
                UpdateLadderSpot();
                return;
            }
            // 위에서는 사다리 발 자리가 곧 내려갈 가장자리 쪽이다.
            ladderOffer.Show(nearLadder.Foot);
            if (UpdateLadderReclaim(dt) || !ladderOffer.Wins || !HuntInput.InteractTapped) return;
            GrabLadder(nearLadder, nearLadderTop);
            HuntInput.ConsumeInteract();
        }

        // 연료통이나 요리를 든 채 사다리에 다가서면 왜 못 타는지 한 번 알린다. 멀어졌다 다시 오면 또 알린다.
        bool fuelLadderTold;

        void TellFuelLadder()
        {
            bool blocked = PlayerFocus.LoadHeld && !Health.Fainted && NearestLadder(out _) != null;
            if (blocked && !fuelLadderTold) camp.Notify((PlayerFocus.DishHeld ? "요리를" : "연료통을") + " 들고는 사다리를 탈 수 없어요");
            fuelLadderTold = blocked;
        }

        FieldLadder NearestLadder(out bool fromTop)
        {
            FieldLadder best = null;
            var pick = new InteractPick();
            fromTop = false;
            var feet = _player.position;
            foreach (var ladder in FieldLadder.All)
            {
                if (ladder == null) continue;
                // 아래: 발치 앞에 서 있을 때. 위: 꼭대기 면에서 사다리 쪽 가장자리 근처에 서 있을 때.
                if (Mathf.Abs(feet.y - ladder.Foot.y) < LadderReachHeight)
                {
                    float gap = FlatGap(ladder.BottomStand, feet);
                    if (gap < LadderReach && Facing(ladder.Foot, gap) && pick.Take(ladder.Foot, gap))
                    {
                        best = ladder;
                        fromTop = false;
                    }
                }
                if (Mathf.Abs(feet.y - ladder.Landing.y) < LadderReachHeight)
                {
                    float gap = FlatGap(ladder.Landing, feet);
                    if (gap < LadderReach + .3f && pick.Take(ladder.Foot, gap))
                    {
                        best = ladder;
                        fromTop = true;
                    }
                }
            }
            return best;
        }

        void GrabLadder(FieldLadder ladder, bool fromTop)
        {
            if (aiming) SetAiming(false);
            climbLadder = ladder;
            climbWay = fromTop ? -1f : 1f;
            // 꼭대기에서는 올라서는 자리에 벽 쪽을 보고 선 다음, 뒤로 내려가며 잡는다. 바닥에서는 가장 낮은 가로대에 발을 올린다.
            climbHeight = fromTop ? ladder.TopHold : Mathf.Repeat(ladder.TopHold, FieldLadder.RungStep);
            if (fromTop) StartLadderMove(LadderStep.TopStand, ladder.Landing, Mathf.Max(.25f, Vector3.Distance(_player.position, ladder.Landing) / LadderWalkSpeed));
            else StartLadderMove(LadderStep.Grab, ladder.ClimbPoint(climbHeight), LadderMoveSeconds);
        }

        void StartLadderMove(LadderStep step, Vector3 to, float seconds)
        {
            ladderMove = new LadderMove { Step = step, From = _player.position, To = to, Turn = _player.rotation, Seconds = seconds };
        }

        void TickLadderMove(float dt)
        {
            var move = ladderMove.Value;
            move.Time += dt;
            ladderMove = move;
            float t = Mathf.Clamp01(move.Time / move.Seconds);
            // 클립이 있으면 그 진행을 따른다(다른 자세와 섞이는 동안 클립이 기다리므로 시계로 재면 어긋남).
            bool top = move.Step == LadderStep.TopEnter || move.Step == LadderStep.TopExit;
            if (top && move.Time < LadderTopLimit && playerMotion.Has(LadderMotion)) t = playerMotion.LadderTop;

            // 오를 때는 먼저 위로 나온 다음 앞으로, 내려갈 때는 먼저 뒤로 나간 다음 아래로 간다(몸이 바위를 지나지 않게).
            float up = t, across = t;
            if (move.Step == LadderStep.TopExit) { up = Mathf.InverseLerp(.1f, .6f, t); across = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.45f, .8f, t)); }
            else if (move.Step == LadderStep.TopEnter) { across = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.12f, .5f, t)); up = Mathf.InverseLerp(.3f, .9f, t); }
            var at = Vector3.Lerp(move.From, move.To, across);
            at.y = Mathf.Lerp(move.From.y, move.To.y, up);
            TeleportPlayer(at);
            _player.rotation = Quaternion.Slerp(move.Turn, Quaternion.LookRotation(-climbLadder.Front), move.Time / Mathf.Min(move.Seconds, LadderMoveSeconds));
            if (t < 1f) return;
            ladderMove = null;
            if (move.Step == LadderStep.TopStand) StartLadderMove(LadderStep.TopEnter, climbLadder.ClimbPoint(climbLadder.TopHold), SurvivorMotion.LadderTopSeconds);
            else if (move.Step == LadderStep.TopExit || move.Step == LadderStep.Leave)
            {
                if (move.Step == LadderStep.TopExit && climbLadder.IsLookout)
                    MapReveal.Reveal(climbLadder.Landing, MapReveal.WalkRadius * 2f);
                climbLadder = null;
            }
        }

        // 사다리에서 지금 보일 동작. 사다리 앞에서 자리를 잡거나 바닥에 내려서는 동안은 선 자세라 None.
        SurvivorMotion.Activity LadderMotion
        {
            get
            {
                if (climbLadder == null) return SurvivorMotion.Activity.None;
                if (!ladderMove.HasValue) return SurvivorMotion.Activity.Climb;
                var move = ladderMove.Value;
                switch (move.Step)
                {
                    case LadderStep.Grab: return move.Time > move.Seconds * .3f ? SurvivorMotion.Activity.Climb : SurvivorMotion.Activity.None;
                    case LadderStep.TopEnter: return SurvivorMotion.Activity.ClimbEnter;
                    case LadderStep.TopExit: return SurvivorMotion.Activity.ClimbExit;
                    default: return SurvivorMotion.Activity.None;
                }
            }
        }

        // playerMotion.Tick 앞에서: 지금 높이와 기울기를 클립에 알린다.
        void PoseLadder(float dt)
        {
            climbWeight = Mathf.MoveTowards(climbWeight, climbLadder != null ? 1f : 0f, dt * 5f);
            if (climbLadder != null) playerMotion.SetLadder(climbLadder, _player.position, dt);
        }

        void Climb(float dt)
        {
            var ladder = climbLadder;
            // 다른 사람이 철거했다.
            if (ladder == null)
            {
                LetGoLadder();
                return;
            }
            // 손을 놓친다: 맞아 비틀거림·기절·경직·물. 잡는 순간 연료통을 들게 됐을 때도.
            if (Stunned || swimming || Resting || PlayerFocus.LoadHeld)
            {
                LetGoLadder();
                return;
            }
            if (ladderMove.HasValue)
            {
                TickLadderMove(dt);
                return;
            }
            if (HuntInput.PoseTapped)
            {
                HuntInput.ConsumeInteract();
                LetGoLadder();
                return;
            }
            float input = Application.isFocused && !PlayerFocus.MoveBlocked ? HuntInput.Move.y : 0f;
            float top = ladder.TopHold;
            float step = ClimbSpeed * Vitals.MoveSpeedScale(false) * dt;
            if (Mathf.Abs(input) > .1f)
            {
                climbWay = Mathf.Sign(input);
                climbHeight += input * step;
            }
            else climbHeight = Mathf.MoveTowards(climbHeight, RestRung(top), step);
            if (climbHeight >= top && input > .1f)
            {
                StartLadderMove(LadderStep.TopExit, ladder.Landing, SurvivorMotion.LadderTopSeconds);
                return;
            }
            if (climbHeight <= 0f && input < -.1f)
            {
                var stand = BottomOf(ladder);
                StartLadderMove(LadderStep.Leave, stand, LadderMoveSeconds);
                return;
            }
            climbHeight = Mathf.Clamp(climbHeight, 0f, top);
            HoldLadder();
        }

        // 사다리 앞 그 높이에 붙고 벽을 본다. 몸(CharacterController)은 벽에 걸리지 않게 옮기기만 한다.
        void HoldLadder()
        {
            TeleportPlayer(climbLadder.ClimbPoint(climbHeight));
            _player.rotation = Quaternion.LookRotation(-climbLadder.Front);
        }

        // 멈출 때 설 높이: 가던 쪽의 가로대. 가로대에 맞는 높이라야 딛는 자세의 손발이 가로대에 놓인다.
        float RestRung(float top)
        {
            float below = (top - climbHeight) / FieldLadder.RungStep;
            int rung = climbWay > 0f ? Mathf.FloorToInt(below + .01f) : Mathf.CeilToInt(below - .01f);
            float rest = top - rung * FieldLadder.RungStep;
            return rest >= 0f ? rest : rest + FieldLadder.RungStep;
        }

        // 그 자리에서 손을 놓는다. 다음 프레임부터 점프와 같은 중력으로 떨어진다.
        void LetGoLadder()
        {
            climbLadder = null;
            ladderMove = null;
            bodyGrounded = false;
        }

        // 사다리 앞이나 꼭대기에서 우클릭을 길게: 무엇을 들고 있든 사다리를 그대로 가방에 넣어 다시 쓴다(12-14 사용자). 회수했으면 true.
        // 이미 활·창을 겨누거나 낚싯줄을 던져 둔 채 사다리 곁을 지나갈 때는 그 우클릭을 빼앗지 않는다.
        bool UpdateLadderReclaim(float dt)
        {
            if (nearLadder.IsLookout) return false;
            if (HuntInput.AimPressed && !aiming && !SpearAimView && !RodLineOut)
            {
                ladderGrip = true;
                reclaimLadder = nearLadder;
                ladderReclaim = 0f;
            }
            if (!ladderGrip || reclaimLadder != nearLadder || supplies == null)
            {
                ladderReclaim = 0f;
                reclaimLadder = null;
                return false;
            }
            ladderReclaim += dt;
            if (ladderReclaim < LadderReclaimSeconds) return false;
            ladderReclaim = 0f;
            reclaimLadder = null;
            if (supplies.Add(ResourceType.LadderKit, 1) < 1)
            {
                camp.Notify("가방이 가득 차 사다리를 챙길 수 없어요");
                return false;
            }
            nearLadder.Demolish();
            nearLadder = null;
            camp.Notify("+사다리 1");
            return true;
        }

        // 맨 아래에서 내려설 자리. 좁은 턱에서는 사다리 앞이 허공일 수 있어, 그러면 사다리 발 자리에 선다.
        static Vector3 BottomOf(FieldLadder ladder)
        {
            var stand = ladder.BottomStand;
            const int mask = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);
            return Physics.Raycast(stand + Vector3.up * .8f, Vector3.down, 1.4f, mask, QueryTriggerInteraction.Ignore) ? stand : ladder.Foot;
        }

        string LadderHint()
        {
            if (Climbing)
            {
                string up = climbHeight >= climbLadder.TopHold - FieldLadder.RungStep ? "[W] 올라서기" : "[W] 오르기";
                string down = climbHeight <= .01f ? "[S] 내려서기" : "[S] 내려가기";
                return up + "   " + down + "   [E] 손 놓기";
            }
            if (nearLadder == null) return null;
            if (!ladderOffer.Wins) return null;
            return (nearLadderTop ? "[E] 사다리 내려가기" : "[E] 사다리 타기") + (nearLadder.IsLookout ? "" : "   [우클릭 길게] 챙기기");
        }

        // E는 다른 대상 몫일 때도 우클릭 회수는 되므로, 그 안내만 옆에 덧붙인다.
        string LadderSideHint() =>
            !Climbing && nearLadder != null && !nearLadder.IsLookout && !ladderOffer.Wins ? "[우클릭 길게] 사다리 챙기기" : null;
    }
}
