namespace ProjectCE.Core
{
    /// <summary>
    /// 대기실에 있는 동안 섬 데이터를 미리 계산해 두라고 부탁하는 창구.
    ///
    /// 섬 씬을 열 때 섬 만들기의 절반쯤이 seed로 섬 데이터를 계산하는 시간이다. 이 계산은 Unity 오브젝트를 쓰지 않아
    /// 대기실에서 다른 스레드로 먼저 돌려 둘 수 있다. 방장은 대기실에 들어가자마자, 참가자는 방장에게 seed를 받자마자 부탁한다.
    /// 섬 씬이 같은 seed로 섬을 만들면 계산해 둔 것을 꺼내 쓴다(덜 끝났으면 끝날 때까지 기다린다).
    ///
    /// 계산하는 법은 WorldGen이 알고 부르는 곳은 아웃게임이라, 서로 직접 참조하지 않게 Core에 둔다.
    /// </summary>
    public static class IslandPrebuild
    {
        /// <summary>계산하는 쪽이 켜질 때 채운다. 씬에 없으면 null(부탁해도 아무 일 없음).</summary>
        public static IIslandPrebuilder Builder { get; set; }

        /// <summary>
        /// 이 seed의 섬 데이터를 미리 계산해 둔다. 같은 seed를 여러 번 불러도 한 번만 계산한다. 메인 스레드에서 부른다.
        /// seed가 0 이하면 섬 씬이 seed를 따로 고르므로 아무것도 하지 않는다.
        /// </summary>
        public static void Request(long seed)
        {
            if (seed <= 0) return;
            Builder?.Prebuild(seed);
        }

        /// <summary>
        /// 미리 계산이 얼마나 됐는지(0~1). 계산하고 있지 않거나 실패했으면 1이다(기다려도 달라지지 않으니 출발을 막지 않게).
        /// </summary>
        public static float Progress(long seed) => seed <= 0 || Builder == null ? 1f : Builder.Progress(seed);
    }

    public interface IIslandPrebuilder
    {
        /// <summary>seed의 섬 데이터를 다른 스레드에서 계산하기 시작한다. 메인 스레드에서 부른다.</summary>
        void Prebuild(long seed);

        /// <summary>이 seed의 계산 진행률(0~1). 하고 있지 않으면 1.</summary>
        float Progress(long seed);
    }
}
