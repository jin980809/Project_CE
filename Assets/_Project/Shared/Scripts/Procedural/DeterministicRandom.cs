namespace ProjectCE.Shared.Procedural
{
    /// <summary>
    /// 맵 생성 전용 난수. UnityEngine.Random·System.Random은 구현이 바뀌거나 전역 상태를 공유해서
    /// 서버와 클라이언트가 같은 섬을 만든다는 보장이 없으므로, 생성 코드는 이것만 씁니다. (SplitMix64)
    /// </summary>
    public sealed class DeterministicRandom
    {
        private ulong _state;

        public DeterministicRandom(ulong seed)
        {
            _state = seed;
        }

        public ulong NextULong()
        {
            _state += 0x9E3779B97F4A7C15UL;
            ulong z = _state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public uint NextUInt() => (uint)(NextULong() >> 32);

        /// <summary>[0, 1) 범위. 24비트만 써서 float로 정확히 표현되는 값만 나옵니다.</summary>
        public float NextFloat() => (NextULong() >> 40) * (1f / 16777216f);

        public float Range(float min, float max) => min + (max - min) * NextFloat();

        /// <summary>[min, max) 범위의 정수.</summary>
        public int Range(int min, int max)
        {
            if (max <= min) return min;
            return min + (int)(NextULong() % (ulong)(max - min));
        }
    }
}
