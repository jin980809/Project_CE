namespace ProjectCE.Core
{
    /// <summary>
    /// 새 HUD가 어떤 칸을 그리고 있는지. 예전 기능별 표시(낮밤 글자 상자 등)가 같은 정보를 겹쳐 그리지 않게 확인용으로 둔다.
    /// 기능끼리 직접 참조하지 않으려고 Core에 둔다.
    /// </summary>
    public static class HudPresence
    {
        /// <summary>왼쪽 위 시간 다이얼(ClockHud)이 떠 있다.</summary>
        public static bool Clock { get; set; }

#if UNITY_5_3_OR_NEWER
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => Clock = false;
#endif
    }
}
