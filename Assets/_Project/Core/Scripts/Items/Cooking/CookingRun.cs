using System;
using System.Collections.Generic;

namespace ProjectCE.Core
{
    /// <summary>
    /// 조리 미니게임 한 판의 진행과 점수. 단계마다 바늘이 0에서 1로 가고, 알맞은 때에 그 단계의 카드를 누르면 점수가 높다.
    /// 못해도 요리는 나온다. 바늘이 끝까지 가면 아쉬움으로 넘어가고, 다른 카드를 누를 때마다 그 단계의 가장 높은 점수가 한 칸씩 낮아진다.
    /// </summary>
    public sealed class CookingRun
    {
        public enum Grade { Bad, Good, Perfect }

        /// <summary>알맞은 때(Center)에서 이만큼 안이면 완벽, 좋음(바늘 길이 1 기준).</summary>
        public const float PerfectHalf = .06f, GoodHalf = .16f;
        // 단계 사이에 넣는 모습을 보여 주는 시간과, 처음 준비하는 시간(초).
        private const float RestSeconds = .7f, ReadySeconds = 1f;
        // 알맞은 때가 놓이는 범위. 매번 달라 박자를 외워 누를 수 없다.
        private const double CenterFrom = .5, CenterTo = .8;
        private const float ThreeStars = .8f, TwoStars = .45f;

        private readonly Random _random;
        private readonly List<Grade> _grades = new List<Grade>();
        private int _wrong;
        private float _rest = ReadySeconds;

        public IReadOnlyList<CookingStep> Steps { get; }
        public IReadOnlyList<Grade> Grades => _grades;
        public int Index => _grades.Count;
        public bool Done => Index >= Steps.Count;
        public CookingStep Now => Done ? null : Steps[Index];
        /// <summary>바늘 자리(0~1). 단계 사이에 쉬는 동안은 0.</summary>
        public float At { get; private set; }
        public float Center { get; private set; }
        public bool Resting => _rest > 0f;

        /// <summary>한 단계가 끝났다(방금 끝난 단계, 점수).</summary>
        public event Action<CookingStep, Grade> Finished;

        public CookingRun(IReadOnlyList<CookingStep> steps, int seed)
        {
            Steps = steps;
            _random = new Random(seed);
            NextCenter();
        }

        public void Tick(float dt)
        {
            if (Done) return;
            if (_rest > 0f)
            {
                _rest -= dt;
                return;
            }
            At += dt / Now.Seconds;
            if (At < 1f) return;
            At = 1f;
            Finish(Grade.Bad);
        }

        /// <summary>카드를 눌렀다. 지금 할 일이 아니면 false.</summary>
        public bool Press(CookingStep.Act act)
        {
            if (Done || Resting) return true;
            if (act != Now.Do)
            {
                _wrong++;
                return false;
            }
            float off = Math.Abs(At - Center);
            int grade = off <= PerfectHalf ? (int)Grade.Perfect : off <= GoodHalf ? (int)Grade.Good : (int)Grade.Bad;
            Finish((Grade)Math.Max(0, Math.Min(grade, (int)Grade.Perfect - _wrong)));
            return true;
        }

        /// <summary>별 1~3.</summary>
        public int Stars
        {
            get
            {
                float sum = 0f;
                foreach (var grade in _grades) sum += grade == Grade.Perfect ? 1f : grade == Grade.Good ? .6f : 0f;
                float share = _grades.Count > 0 ? sum / _grades.Count : 0f;
                return share >= ThreeStars ? 3 : share >= TwoStars ? 2 : 1;
            }
        }

        private void Finish(Grade grade)
        {
            var step = Now;
            _grades.Add(grade);
            _wrong = 0;
            _rest = RestSeconds;
            At = 0f;
            NextCenter();
            Finished?.Invoke(step, grade);
        }

        private void NextCenter() => Center = (float)(CenterFrom + _random.NextDouble() * (CenterTo - CenterFrom));
    }
}
