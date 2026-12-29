using ProjectCE.Features.Hunting;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Dock
{
    // 벤치에 앉아 쉬기(기획 배치도 13번): 가까이서 [E]로 앉고, 움직이거나 [E]를 누르면 일어난다.
    public sealed partial class DockWalker
    {
        // 벤치 모델: 길이 4m(X), 앞은 +Z. 한 사람에 1m씩 네 자리.
        private const int BenchSeats = 4;
        private const float BenchSeatGap = 1f, BenchReach = 1.3f, BenchStandOff = .7f, BenchMoveSeconds = .35f;
        // 앉은 자세의 엉덩이가 벤치 윗면(0.47m)에 놓이게 몸을 이만큼 올린다(m).
        private const float BenchLift = .05f;
        // 이 안에 다른 사람이 있으면 찬 자리로 본다.
        private const float BenchTaken = .5f;

        [Tooltip("앉을 수 있는 벤치")]
        [SerializeField] private Transform _bench;

        private int _seatSlot = -1, _nearSlot = -1;
        private bool _standing;
        private float _benchTime;
        private Vector3 _benchFrom;
        private Quaternion _benchTurn;

        public bool Sitting => _seatSlot >= 0;

        private SurvivorMotion.Activity BenchMotion =>
            Sitting && !_standing ? SurvivorMotion.Activity.SitBench : SurvivorMotion.Activity.None;

        // 이번 프레임을 벤치가 맡았으면 true(걷기·점프·사다리를 하지 않는다).
        private bool TickBench(bool control, float dt)
        {
            if (!Sitting)
            {
                _nearSlot = _bench == null || Climbing || _swimming || !_grounded ? -1 : NearestSeat();
                if (_nearSlot < 0 || !control || !HuntInput.InteractPressed) return false;
                _seatSlot = _nearSlot;
                _nearSlot = -1;
                BeginBench(false);
                return true;
            }

            if (!_standing && _benchTime >= BenchMoveSeconds && control
                && (HuntInput.InteractPressed || HuntInput.JumpPressed || HuntInput.Move.sqrMagnitude > .01f)) BeginBench(true);

            _benchTime += dt;
            float t = Mathf.SmoothStep(0f, 1f, _benchTime / BenchMoveSeconds);
            var to = _standing ? SeatPoint(_seatSlot, BenchStandOff) : SeatPoint(_seatSlot, 0f) + Vector3.up * BenchLift;
            Teleport(Vector3.Lerp(_benchFrom, to, t), Quaternion.Slerp(_benchTurn, Quaternion.Euler(0f, _bench.eulerAngles.y, 0f), t));
            if (_standing && _benchTime >= BenchMoveSeconds) _seatSlot = -1;
            return true;
        }

        private void BeginBench(bool standing)
        {
            _standing = standing;
            _benchTime = 0f;
            _benchFrom = transform.position;
            _benchTurn = transform.rotation;
        }

        private Vector3 SeatPoint(int slot, float forward) =>
            _bench.TransformPoint((slot - (BenchSeats - 1) * .5f) * BenchSeatGap, 0f, forward);

        // 가장 가까운 빈 자리. 닿는 곳에 없으면 -1.
        private int NearestSeat()
        {
            int best = -1;
            float bestGap = BenchReach * BenchReach;
            for (int i = 0; i < BenchSeats; i++)
            {
                var gap = SeatPoint(i, 0f) - transform.position;
                float flat = gap.x * gap.x + gap.z * gap.z;
                if (Mathf.Abs(gap.y) > .3f || flat >= bestGap || Taken(i)) continue;
                best = i;
                bestGap = flat;
            }

            return best;
        }

        private bool Taken(int slot)
        {
            var seat = SeatPoint(slot, 0f);
            foreach (var person in DockFloater.People)
            {
                if (person == null || person == transform) continue;
                var gap = person.position - seat;
                if (Mathf.Abs(gap.y) < 1f && gap.x * gap.x + gap.z * gap.z < BenchTaken * BenchTaken) return true;
            }

            return false;
        }

        // 그렸으면 true.
        private bool DrawBenchHint()
        {
            if (Sitting)
            {
                if (!_standing) GameUi.Prompt(new Vector2(Screen.width * .5f, Screen.height * .72f + 16f * Mathf.Max(1f, Screen.height / 720f)), "[E] 일어나기");
                return true;
            }

            if (_nearSlot < 0) return false;
            GameUi.WorldKey(SeatPoint(_nearSlot, 0f) + Vector3.up * .8f, "E", false, "앉기");
            return true;
        }
    }
}
