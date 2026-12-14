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
    // - 매달린 동안은 걷기·점프·조준·공격·줍기·채집·제작을 하지 않는다. 연료통을 든 채로도 오를 수 있지만 걷기처럼 느려진다(6-5).
    // - 오르는 클립이 아직 없어 서 있는 자세로 오르내린다.
    public sealed partial class IslandField
    {
        const float ClimbSpeed = 1.6f;
        // 사다리를 잡을 수 있는 거리(m, 평면)와 높이 차.
        const float LadderReach = 1.1f, LadderReachHeight = .8f;
        // 맨 위 칸: 발이 꼭대기 면보다 이만큼 아래. 여기서 W를 더 누르면 올라선다.
        const float LadderTopGap = .4f;

        LadderBuilder ladderBuilder;
        FieldLadder nearLadder, climbLadder;
        bool nearLadderTop;
        float climbHeight;

        /// <summary>사다리에 매달려 있으면 true.</summary>
        internal bool Climbing => climbLadder != null;

        void RegisterLadder()
        {
            ladderBuilder = new LadderBuilder();
            Facilities.Register(FacilityKind.Ladder, ladderBuilder);
        }

        void UnregisterLadder()
        {
            if (ladderBuilder != null) Facilities.Unregister(FacilityKind.Ladder, ladderBuilder);
            if (ladderPreview != null) Destroy(ladderPreview);
        }

        // UpdateTent 바로 뒤에서: 매달려 있으면 오르내리고, 아니면 가까운 사다리를 찾아 E를 받는다.
        void UpdateLadder(float dt)
        {
            nearLadder = null;
            nearLadderSpot = null;
            if (climbLadder != null)
            {
                Climb(dt);
                return;
            }
            bool free = Application.isFocused && !PlayerFocus.CursorWanted && !PlayerFocus.AllyHeld && !Resting && !swimming
                && !Health.Fainted && !Effects.Stiff && !Picking && !butchering && !treating && !MovementLocked && !Stunned
                && !Airborne && !ActionBusy;
            if (!free) return;
            nearLadder = NearestLadder(out nearLadderTop);
            if (nearLadder == null)
            {
                UpdateLadderSpot();
                return;
            }
            if (!HuntInput.InteractTapped) return;
            GrabLadder(nearLadder, nearLadderTop);
            HuntInput.ConsumeInteract();
        }

        FieldLadder NearestLadder(out bool fromTop)
        {
            FieldLadder best = null;
            float bestGap = float.MaxValue;
            fromTop = false;
            var feet = _player.position;
            foreach (var ladder in FieldLadder.All)
            {
                if (ladder == null) continue;
                // 아래: 발치 앞에 서 있을 때. 위: 꼭대기 면에서 사다리 쪽 가장자리 근처에 서 있을 때.
                if (Mathf.Abs(feet.y - ladder.Foot.y) < LadderReachHeight)
                {
                    float gap = FlatGap(ladder.BottomStand, feet);
                    if (gap < LadderReach && gap < bestGap && Facing(ladder.Foot, gap))
                    {
                        bestGap = gap;
                        best = ladder;
                        fromTop = false;
                    }
                }
                if (Mathf.Abs(feet.y - ladder.Landing.y) < LadderReachHeight)
                {
                    float gap = FlatGap(ladder.Landing, feet);
                    if (gap < LadderReach + .3f && gap < bestGap)
                    {
                        bestGap = gap;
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
            IgnoreLadder(ladder, true);
            climbHeight = fromTop ? Mathf.Max(0f, ladder.Length - LadderTopGap) : 0f;
            HoldLadder();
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
            // 손을 놓친다: 맞아 비틀거림·기절·경직·물.
            if (Stunned || Effects.Stiff || swimming || Resting)
            {
                LetGoLadder();
                return;
            }
            if (HuntInput.InteractTapped)
            {
                HuntInput.ConsumeInteract();
                LetGoLadder();
                return;
            }
            float input = Application.isFocused && !PlayerFocus.CursorWanted ? HuntInput.Move.y : 0f;
            float top = Mathf.Max(0f, ladder.Length - LadderTopGap);
            climbHeight += input * ClimbSpeed * Vitals.MoveSpeedScale(PlayerFocus.FuelCanHeld) * dt;
            if (climbHeight >= top && input > .1f)
            {
                StepOffLadder(ladder.Landing, ladder);
                return;
            }
            if (climbHeight <= 0f && input < -.1f)
            {
                StepOffLadder(ladder.BottomStand, ladder);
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

        // 꼭대기 면 또는 발치 앞에 내려선다. 위에서는 벽 안쪽(사다리 반대쪽)을, 아래에서는 사다리를 본 채로.
        void StepOffLadder(Vector3 point, FieldLadder ladder)
        {
            IgnoreLadder(ladder, false);
            climbLadder = null;
            TeleportPlayer(point);
            _player.rotation = Quaternion.LookRotation(-ladder.Front);
        }

        // 그 자리에서 손을 놓는다. 다음 프레임부터 점프와 같은 중력으로 떨어진다.
        void LetGoLadder()
        {
            if (climbLadder != null) IgnoreLadder(climbLadder, false);
            climbLadder = null;
            bodyGrounded = false;
        }

        // 매달린 동안은 사다리 기둥과 몸이 부딪히지 않게 한다(사다리 바로 앞에 붙어 있으므로).
        void IgnoreLadder(FieldLadder ladder, bool ignore)
        {
            if (ladder.Colliders == null) return;
            foreach (var c in ladder.Colliders)
                if (c != null) Physics.IgnoreCollision(body, c, ignore);
        }

        string LadderHint()
        {
            if (Climbing)
            {
                float top = Mathf.Max(0f, climbLadder.Length - LadderTopGap);
                string up = climbHeight >= top - .01f ? "[W] 올라서기" : "[W] 오르기";
                string down = climbHeight <= .01f ? "[S] 내려서기" : "[S] 내려가기";
                return up + "   " + down + "   [E] 손 놓기";
            }
            if (nearLadder == null) return null;
            return nearLadderTop ? "[E] 사다리 잡고 내려가기" : "[E] 사다리 잡기";
        }
    }
}
