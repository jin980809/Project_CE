namespace ProjectCE.Core
{
    /// <summary>
    /// 섬 씬에서 섬을 만드는 동안의 진행 상황. 출발 로딩 화면(아웃게임)이 읽고, 섬 만들기(WorldGen·LocalMulti)가 적는다.
    ///
    /// 섬 만들기는 여러 프레임에 나눠 돌아서 그 사이 화면이 그려진다. 만드는 동안(<see cref="Building"/>)에는
    /// 접속 준비(Ready)를 미루고 참가자 접속을 받지 않는다. 섬이 다 되기 전에 섬 상태를 주고받으면 받을 곳이 없어서다.
    ///
    /// 기능끼리 직접 참조하지 않으려고 Core에 둔다.
    /// </summary>
    public static class IslandLoadProgress
    {
        /// <summary>섬을 만드는 중. 섬 씬이 열릴 때 켜지고 섬이 다 되면 꺼진다.</summary>
        public static bool Building { get; private set; }

        /// <summary>섬 만들기 진행률 0~1.</summary>
        public static float Fraction { get; private set; }

        /// <summary>지금 하는 일(화면에 그대로 보여 줌). 예: "나무와 바위를 심는 중".</summary>
        public static string Step { get; private set; } = "";

        /// <summary>마지막으로 섬을 다 만든 시각(Time.realtimeSinceStartup). 아직 없으면 -1.</summary>
        public static float FinishedAt { get; private set; } = -1f;

        public static void Begin()
        {
            Building = true;
            Fraction = 0f;
            Step = "섬으로 들어가는 중";
        }

        /// <summary>진행률은 뒤로 가지 않는다.</summary>
        public static void Report(float fraction, string step)
        {
            if (fraction > Fraction) Fraction = fraction > 1f ? 1f : fraction;
            if (!string.IsNullOrEmpty(step)) Step = step;
        }

        /// <summary>
        /// 섬을 다 만들었다. 섬을 만드는 동안 꺼 두었던 기능(사냥·생존자 등)이 이제 켜져 있다.
        /// 씬이 열릴 때(sceneLoaded) 그 기능들을 찾던 코드는 그때 못 찾으므로 여기서 다시 찾는다.
        /// </summary>
        public static event System.Action Finished;

        public static void Finish()
        {
            bool wasBuilding = Building;
            Building = false;
            Fraction = 1f;
            Step = "생존자를 깨우는 중";
#if UNITY_5_3_OR_NEWER
            FinishedAt = UnityEngine.Time.realtimeSinceStartup;
#endif
            if (wasBuilding) Finished?.Invoke();
        }

#if UNITY_5_3_OR_NEWER
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            Building = false;
            Fraction = 0f;
            Step = "";
            FinishedAt = -1f;
            // 도메인 다시 읽기를 끄고 Play하면 지난 Play의 구독이 남는다.
            Finished = null;
        }
#endif
    }
}
