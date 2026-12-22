namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 전원 기절(H-04) 판정. 두 명 이상이 모두 쓰러진 채 잠깐(delay) 지나고 ready(모두 부활을 누름)이면 한 번만 true.
    /// 되돌린 뒤 "일어났다"는 보고가 올 때까지 시간이 걸리므로, 누가 일어날 때까지는 다시 true가 되지 않는다.
    /// 혼자면 늘 false(솔로 기절 H-05: 처음 자리에서 깨어남).
    /// </summary>
    public sealed class AllFaintRule
    {
        private float _since = -1f;
        private bool _done;

        public bool Tick(int players, int down, float now, float delay, bool ready = true)
        {
            if (players < 2 || down < players)
            {
                _since = -1f;
                _done = false;
                return false;
            }
            if (_done) return false;
            if (_since < 0f) _since = now;
            if (now - _since < delay || !ready) return false;
            _done = true;
            return true;
        }

        public void Reset()
        {
            _since = -1f;
            _done = false;
        }
    }
}
