namespace ProjectCE.Features.DayNight
{
    /// <summary>
    /// 다른 곳(BK_EnvironmentManager 등)이 매 프레임 다시 적기도 하고 한 번만 적기도 하는 값에 날씨를 덧칠할 때 쓴다.
    /// 내가 적은 값이 그대로 남아 있으면 기억해 둔 원래 값에서 다시 계산해, 덧칠이 쌓이지 않게 한다.
    /// </summary>
    internal struct Kept<T> where T : struct
    {
        private T _original, _written;
        private bool _has;

        public T Original(T now)
        {
            if (!_has || !now.Equals(_written)) _original = now;
            _has = true;
            return _original;
        }

        public T Written(T value) => _written = value;

        /// <summary>아직 내가 적은 값이면 true와 원래 값. 덧칠을 걷을 때 쓴다.</summary>
        public bool Restore(T now, out T original)
        {
            original = _original;
            bool mine = _has && now.Equals(_written);
            _has = false;
            return mine;
        }
    }
}
