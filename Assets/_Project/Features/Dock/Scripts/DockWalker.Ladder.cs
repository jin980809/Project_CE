using ProjectCE.Features.Hunting;
using UnityEngine;

namespace ProjectCE.Features.Dock
{
    // 사다리 오르내리기. 조작·속도·단계는 섬(IslandField.Ladder)과 같다: [E] 잡기·놓기, W 오르기, S 내리기.
    // 사냥·부상·회수와 얽힌 부분만 뺐다. 섬 쪽을 바꾸면 여기도 맞춘다.
    public sealed partial class DockWalker
    {
        private const float ClimbSpeed = 1.6f, LadderReach = 1.1f, LadderTopReach = 1.4f, LadderReachHeight = .8f;
        private const float LadderMoveSeconds = .3f, LadderWalkSpeed = 2.6f, LadderTopLimit = 4f;

        private enum LadderStep { Hold, Grab, TopStand, TopEnter, TopExit, Leave }

        private FieldLadder _ladder, _nearLadder;
        private bool _nearTop;
        private LadderStep _step;
        private Vector3 _stepFrom, _stepTo;
        private Quaternion _stepTurn;
        private float _stepSeconds, _stepTime, _climbHeight, _climbWay = 1f;

        public bool Climbing => _ladder != null;

        private SurvivorMotion.Activity LadderMotion
        {
            get
            {
                if (!Climbing) return SurvivorMotion.Activity.None;
                switch (_step)
                {
                    case LadderStep.Hold: return SurvivorMotion.Activity.Climb;
                    case LadderStep.Grab: return _stepTime > _stepSeconds * .3f ? SurvivorMotion.Activity.Climb : SurvivorMotion.Activity.None;
                    case LadderStep.TopEnter: return SurvivorMotion.Activity.ClimbEnter;
                    case LadderStep.TopExit: return SurvivorMotion.Activity.ClimbExit;
                    default: return SurvivorMotion.Activity.None;
                }
            }
        }

        /// <summary>지금 사다리로 할 수 있는 조작 안내. 없으면 null.</summary>
        private string LadderHint =>
            Climbing ? _step == LadderStep.Hold ? "[W] 오르기   [S] 내려가기   [E] 손 놓기" : null
            : _nearLadder == null ? null : _nearTop ? "[E] 사다리 내려가기" : "[E] 사다리 타기";

        // 이번 프레임을 사다리가 맡았으면 true(걷기·점프·헤엄을 하지 않는다).
        private bool TickLadder(bool control, float dt)
        {
            if (Climbing)
            {
                Climb(control, dt);
                return true;
            }

            // 없어진 사다리(Destroy)를 쥐고 있던 흔적을 지운다.
            _ladder = null;
            _nearLadder = _swimming || Airborne ? null : NearestLadder(out _nearTop);
            if (_nearLadder == null || !control || !HuntInput.InteractPressed) return false;
            _ladder = _nearLadder;
            _nearLadder = null;
            _climbWay = _nearTop ? -1f : 1f;
            _climbHeight = _nearTop ? _ladder.TopHold : Mathf.Repeat(_ladder.TopHold, FieldLadder.RungStep);
            if (_nearTop) Begin(LadderStep.TopStand, _ladder.Landing, Mathf.Max(.25f, Vector3.Distance(transform.position, _ladder.Landing) / LadderWalkSpeed));
            else Begin(LadderStep.Grab, _ladder.ClimbPoint(_climbHeight), LadderMoveSeconds);
            return true;
        }

        private FieldLadder NearestLadder(out bool fromTop)
        {
            FieldLadder best = null;
            float bestGap = float.MaxValue;
            fromTop = false;
            var feet = transform.position;
            foreach (var ladder in FieldLadder.All)
            {
                if (ladder == null) continue;
                Consider(ladder, ladder.BottomStand, ladder.Foot.y, LadderReach, false, ref fromTop);
                Consider(ladder, ladder.Landing, ladder.Landing.y, LadderTopReach, true, ref fromTop);
            }

            return best;

            void Consider(FieldLadder ladder, Vector3 stand, float floor, float reach, bool top, ref bool picked)
            {
                float gap = new Vector2(stand.x - feet.x, stand.z - feet.z).magnitude;
                if (gap >= reach || gap >= bestGap || Mathf.Abs(feet.y - floor) >= LadderReachHeight) return;
                best = ladder;
                bestGap = gap;
                picked = top;
            }
        }

        private void Begin(LadderStep step, Vector3 to, float seconds)
        {
            _step = step;
            _stepFrom = transform.position;
            _stepTo = to;
            _stepTurn = transform.rotation;
            _stepSeconds = seconds;
            _stepTime = 0f;
        }

        private void Climb(bool control, float dt)
        {
            if (_step != LadderStep.Hold)
            {
                TickStep(dt);
                return;
            }

            if (control && HuntInput.InteractPressed)
            {
                // 다음 프레임부터 점프와 같은 중력으로 떨어진다.
                _ladder = null;
                _grounded = false;
                return;
            }

            float input = control ? HuntInput.Move.y : 0f, top = _ladder.TopHold;
            if (Mathf.Abs(input) > .1f)
            {
                _climbWay = Mathf.Sign(input);
                _climbHeight += input * ClimbSpeed * dt;
            }
            else _climbHeight = Mathf.MoveTowards(_climbHeight, RestRung(top), ClimbSpeed * dt);

            if (_climbHeight >= top && input > .1f) Begin(LadderStep.TopExit, _ladder.Landing, SurvivorMotion.LadderTopSeconds);
            else if (_climbHeight <= 0f && input < -.1f) Begin(LadderStep.Leave, BottomOf(_ladder), LadderMoveSeconds);
            else
            {
                _climbHeight = Mathf.Clamp(_climbHeight, 0f, top);
                Teleport(_ladder.ClimbPoint(_climbHeight), Quaternion.LookRotation(-_ladder.Front));
            }
        }

        private void TickStep(float dt)
        {
            _stepTime += dt;
            float t = Mathf.Clamp01(_stepTime / _stepSeconds);
            // 꼭대기 동작은 클립의 진행을 따른다(다른 자세와 섞이는 동안 클립이 기다려서 시계로 재면 어긋난다).
            bool clip = _step == LadderStep.TopEnter || _step == LadderStep.TopExit;
            if (clip && _stepTime < LadderTopLimit && _motion != null && _motion.Has(LadderMotion)) t = _motion.LadderTop;

            // 오를 때는 먼저 위로 나온 다음 앞으로, 내려갈 때는 먼저 뒤로 나간 다음 아래로 간다.
            float up = t, across = t;
            if (_step == LadderStep.TopExit)
            {
                up = Mathf.InverseLerp(.1f, .6f, t);
                across = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.45f, .8f, t));
            }
            else if (_step == LadderStep.TopEnter)
            {
                across = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.12f, .5f, t));
                up = Mathf.InverseLerp(.3f, .9f, t);
            }

            var at = Vector3.Lerp(_stepFrom, _stepTo, across);
            at.y = Mathf.Lerp(_stepFrom.y, _stepTo.y, up);
            Teleport(at, Quaternion.Slerp(_stepTurn, Quaternion.LookRotation(-_ladder.Front), _stepTime / Mathf.Min(_stepSeconds, LadderMoveSeconds)));
            if (t < 1f) return;
            if (_step == LadderStep.TopStand) Begin(LadderStep.TopEnter, _ladder.ClimbPoint(_ladder.TopHold), SurvivorMotion.LadderTopSeconds);
            else if (_step == LadderStep.TopExit || _step == LadderStep.Leave) _ladder = null;
            else _step = LadderStep.Hold;
        }

        // 멈출 때 설 높이: 가던 쪽의 가로대. 그래야 딛는 자세의 손발이 가로대에 놓인다.
        private float RestRung(float top)
        {
            float below = (top - _climbHeight) / FieldLadder.RungStep;
            int rung = _climbWay > 0f ? Mathf.FloorToInt(below + .01f) : Mathf.CeilToInt(below - .01f);
            float rest = top - rung * FieldLadder.RungStep;
            return rest >= 0f ? rest : rest + FieldLadder.RungStep;
        }

        // 사다리 앞이 허공이면(부두 끝) 사다리에 바짝 붙어 내려선다.
        private static Vector3 BottomOf(FieldLadder ladder)
        {
            var stand = ladder.BottomStand;
            return Physics.Raycast(stand + Vector3.up * .8f, Vector3.down, 1.4f, ~0, QueryTriggerInteraction.Ignore) ? stand : ladder.ClimbPoint(0f);
        }

        private void Teleport(Vector3 position, Quaternion rotation)
        {
            // CharacterController가 켜진 채 위치를 바꾸면 다음 Move에서 예전 자리로 돌아간다.
            _body.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            _body.enabled = true;
            _liftSpeed = 0f;
            _jumpBase = null;
            _grounded = true;
            _sliding = false;
        }
    }
}
