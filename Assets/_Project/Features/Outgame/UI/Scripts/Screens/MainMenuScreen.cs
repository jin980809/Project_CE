using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>메인화면: 싱글플레이(나중에), 멀티플레이, 설정, 로그아웃, 게임 종료.</summary>
    public sealed class MainMenuScreen : OutgameScreen
    {
        [SerializeField] private Text _account;
        [SerializeField] private Button _single;
        [SerializeField] private Button _multi;
        [SerializeField] private Button _settings;
        [SerializeField] private Button _logout;
        [SerializeField] private Button _quit;

        public override OutgameStep Step => OutgameStep.MainMenu;

        protected override void OnBind()
        {
            // 싱글플레이는 아직 없다. 자리만 두고 누를 수 없게 한다.
            if (_single != null)
            {
                _single.interactable = false;
            }

            Click(_multi, Flow.OpenMultiplayer);
            Click(_settings, Flow.OpenSettings);
            Click(_logout, () => Flow.Run(Flow.Login.LogoutAsync));
            Click(_quit, Flow.Quit);
        }

        public override void Refresh()
        {
            SetText(_account, Flow.Me != null ? $"{Flow.Me.Nickname} 님" : "");
        }
    }
}
