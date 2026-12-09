using ProjectCE.Core.Api;

namespace ProjectCE.Core
{
    /// <summary>
    /// 아웃게임 → 섬 씬으로 넘겨주는 상자. 씬이 바뀌면 씬 오브젝트는 사라지므로 static으로 둔다.
    ///
    /// - 아웃게임(방장)이 방을 열 때 <see cref="SetHost"/>로 월드·seed·저장본을 담는다.
    /// - 섬 씬이 열리면 섬 시작 코드가 <see cref="Seed"/>로 섬을 만들고, <see cref="Save"/>가 있으면
    ///   <see cref="SaveRegistry.RestoreFrom"/>으로 되살린 뒤 <see cref="WorldSaveRunner.Begin"/>으로 저장 시계를 켠다.
    /// - 방에서 나오면 <see cref="Clear"/>.
    ///
    /// 기능끼리 직접 참조하지 않으려고 Core에 둔다. (아웃게임은 섬 생성기를, 섬은 아웃게임을 모른다)
    /// </summary>
    public static class WorldLaunch
    {
        /// <summary>
        /// 지금 게임의 섬 생성기 버전. 섬 생성기(WorldGen)가 시작할 때 채운다. 0이면 아직 모름.
        /// 저장본·월드의 버전과 다르면 그 월드는 열지 않는다.
        /// </summary>
        public static int GenVersion { get; set; }

        /// <summary>방장으로 열 월드. 없으면 null (참가자, 또는 아웃게임을 거치지 않고 섬을 바로 켬).</summary>
        public static WorldSummary World { get; private set; }

        /// <summary>섬 seed. 0이면 없음.</summary>
        public static long Seed { get; private set; }

        /// <summary>저장 흐름. 섬에서 <see cref="WorldSaveRunner.Begin"/>에 넘긴다.</summary>
        public static WorldSaveSession Session { get; private set; }

        /// <summary>되살릴 저장본. null이면 새 섬.</summary>
        public static WorldSaveData Save { get; private set; }

        public static bool HasWorld => World != null;

        public static void SetHost(WorldSummary world, WorldSaveSession session, WorldSaveData save)
        {
            World = world;
            Seed = world?.Seed ?? 0;
            Session = session;
            Save = save;
        }

        public static void Clear()
        {
            World = null;
            Seed = 0;
            Session = null;
            Save = null;
        }

#if UNITY_5_3_OR_NEWER
        // 도메인 리로드를 끈 에디터 설정에서도 이전 플레이의 월드가 남지 않게 한다. (GenVersion은 생성기가 다시 채움)
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => Clear();
#endif
    }
}
