using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 로그인(와이어프레임 12p): 제목 로고, 아이디·비밀번호, 자동 로그인, 로그인, 회원가입, 비밀번호 재설정.
    /// 비밀번호 재설정은 이 화면 위에 팝업으로 뜨므로(<see cref="PasswordResetScreen"/>) 그때도 이 화면을 켜 둔다.
    /// </summary>
    public sealed class LoginScreen : OutgameScreen
    {
        [SerializeField] private InputField _loginId;
        [SerializeField] private InputField _password;
        [SerializeField] private Toggle _remember;
        [SerializeField] private Button _login;
        [SerializeField] private Button _register;
        [SerializeField] private Button _forgot;

        public override OutgameStep Step => OutgameStep.Login;

        public override bool Shows(OutgameStep step) => step == OutgameStep.Login || step == OutgameStep.PasswordReset;

        protected override void OnBind()
        {
            Click(_login, Submit);
            Click(_register, Flow.OpenRegister);
            Click(_forgot, Flow.OpenPasswordReset);
            if (_remember != null)
            {
                _remember.onValueChanged.AddListener(on => Flow.Login.Remember = on);
            }

            if (_password != null)
            {
                // 비밀번호 칸에서 Enter = 로그인
                _password.onSubmit.AddListener(_ => Submit());
            }
        }

        public override void OnShow()
        {
            if (_loginId != null && string.IsNullOrEmpty(_loginId.text))
            {
                _loginId.text = Flow.Login.LastLoginId;
            }

            if (_remember != null)
            {
                _remember.SetIsOnWithoutNotify(Flow.Login.Remember);
            }

            if (_password != null)
            {
                _password.text = "";
            }
        }

        public override void Refresh()
        {
            // 재설정 팝업이 떠 있는 동안 뒤의 로그인 칸은 누를 수 없게 한다(팝업 뒤 가림막이 막지만 Enter 키도 막으려고).
            var active = Flow.Current == OutgameStep.Login;
            if (_login != null)
            {
                _login.interactable = active;
            }
        }

        private void Submit()
        {
            if (Flow.Current == OutgameStep.Login)
            {
                Flow.Run(() => Flow.Login.LoginAsync(Value(_loginId), Value(_password)));
            }
        }
    }
}
