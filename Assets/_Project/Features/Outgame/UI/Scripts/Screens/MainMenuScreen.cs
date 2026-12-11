using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 타이틀(와이어프레임 7p): 닉네임, 플레이, 설정, 로그아웃, 게임종료.
    /// 싱글·멀티를 합쳐서 "플레이"는 플레이 로비로 간다(혼자 하려면 방을 만들어 바로 출발).
    /// </summary>
    public sealed class MainMenuScreen : OutgameScreen
    {
        [SerializeField] private Text _nickname;
        [SerializeField] private Button _play;
        [SerializeField] private Button _settings;
        [SerializeField] private Button _logout;
        [SerializeField] private Button _quit;

        public override OutgameStep Step => OutgameStep.MainMenu;

        protected override void OnBind()
        {
            Click(_play, Flow.OpenLobby);
            Click(_settings, Flow.OpenSettings);
            Click(_logout, () => Flow.Run(Flow.Login.LogoutAsync));
            Click(_quit, Flow.Quit);
        }

        public override void Refresh()
        {
            SetText(_nickname, Flow.Me?.Nickname ?? "");
        }
    }
}
