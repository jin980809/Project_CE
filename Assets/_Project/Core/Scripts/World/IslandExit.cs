using System;

namespace ProjectCE.Core
{
    /// <summary>
    /// 섬에서 나가기. ESC 메뉴(UI는 김표진 담당)의 "나가기 → 타이틀로" 버튼이 부른다.
    ///
    /// - 아웃게임에서 들어온 섬이면 섬에서 나와 아웃게임 타이틀로 간다. 방장이면 나가기 전에 섬을 저장한다.
    /// - 방장이 나가면 섬이 닫히므로 참가자도 모두 타이틀로 돌아간다("방장이 게임을 종료했어요" 안내).
    /// - 임시 로비로 들어온 섬이면 임시 로비 씬으로 돌아간다(지금과 같음).
    ///
    /// 실제 나가기는 섬 접속 쪽(LocalMulti)이 <see cref="Register"/>로 붙인다. 기능끼리 직접 참조하지 않으려고 Core에 둔다.
    /// </summary>
    public static class IslandExit
    {
        private static Action _leave;
        private static Func<bool> _isHost;
        private static Func<bool> _inIsland;

        /// <summary>섬에 있어서 나갈 수 있는지. false면 버튼을 막는다.</summary>
        public static bool CanLeave => _leave != null && _inIsland != null && _inIsland();

        /// <summary>내가 방장인지. true면 "나가면 모두의 게임이 끝나요" 확인 창을 띄운다(와이어프레임 11p).</summary>
        public static bool IsHost => _isHost != null && _isHost();

        /// <summary>섬에서 나가 타이틀로 간다. 섬에 있지 않으면 아무것도 하지 않는다.</summary>
        public static void LeaveToTitle()
        {
            if (CanLeave) _leave();
        }

        /// <summary>섬 접속 쪽이 시작할 때 한 번 붙인다.</summary>
        public static void Register(Action leave, Func<bool> isHost, Func<bool> inIsland)
        {
            _leave = leave;
            _isHost = isHost;
            _inIsland = inIsland;
        }

#if UNITY_5_3_OR_NEWER
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            _leave = null;
            _isHost = null;
            _inIsland = null;
        }
#endif
    }
}
