using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 한 기능 안에서 같은 종류 여럿(상자 두 개 등) 중 E 대상을 고른다. 규칙은 <see cref="InteractArbiter"/>와 같다:
    /// 정면 각이 가장 작은 것, 그것과 비슷한 각이면 가까운 것. 대상을 하나씩 <see cref="Take"/>에 넣고 true면 그것으로 바꾼다.
    /// </summary>
    public struct InteractPick
    {
        private bool _any;
        private float _front, _angle, _gap;

        /// <summary>gap은 대상까지 거리(같은 pick 안에서 재는 법이 같으면 제곱이어도 된다).</summary>
        public bool Take(Vector3 target, float gap) => Take(InteractFacing.AngleTo(target), gap);

        public bool Take(float angle, float gap)
        {
            _front = _any ? Mathf.Min(_front, angle) : angle;
            if (angle > _front + InteractArbiter.TieAngle) return false;
            if (_any && _angle <= _front + InteractArbiter.TieAngle && gap >= _gap) return false;
            _any = true;
            _angle = angle;
            _gap = gap;
            return true;
        }
    }
}
