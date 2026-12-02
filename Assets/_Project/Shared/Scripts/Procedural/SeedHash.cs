namespace ProjectCE.Shared.Procedural
{
    /// <summary>
    /// 시드에서 하위 시드를 뽑는 해시. 서버·클라이언트가 같은 값을 얻어야 하므로
    /// string.GetHashCode()(실행마다 달라질 수 있음) 대신 고정된 정수 연산만 씁니다.
    /// </summary>
    public static class SeedHash
    {
        /// <summary>SplitMix64 마무리 함수. 비슷한 입력도 전혀 다른 값으로 흩어 줍니다.</summary>
        public static ulong Mix(ulong z)
        {
            z += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public static ulong Combine(ulong seed, ulong a) => Mix(seed ^ Mix(a));

        public static ulong Combine(ulong seed, ulong a, ulong b) => Combine(Combine(seed, a), b);

        public static ulong Combine(ulong seed, ulong a, ulong b, ulong c) => Combine(Combine(seed, a, b), c);

        /// <summary>단계 이름("height" 등)을 고정된 숫자로 바꿉니다. FNV-1a 64비트.</summary>
        public static ulong Id(string name)
        {
            ulong h = 0xCBF29CE484222325UL;
            foreach (char c in name)
            {
                h ^= c;
                h *= 0x100000001B3UL;
            }
            return h;
        }

        /// <summary>정수 격자 좌표 → 32비트 해시. 노이즈 격자점의 난수로 씁니다.</summary>
        public static uint Lattice(ulong seed, int x, int y)
        {
            ulong h = Mix(seed ^ ((ulong)(uint)x * 0x9E3779B1UL) ^ ((ulong)(uint)y * 0x85EBCA77UL << 32));
            return (uint)(h >> 32);
        }
    }
}
