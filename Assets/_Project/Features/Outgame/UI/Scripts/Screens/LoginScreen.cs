using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>로그인 화면(= 타이틀). 아이디·비밀번호, 로그인, 회원가입, 비밀번호 찾기.</summary>
    public sealed class LoginScreen : OutgameScreen
    {
        [SerializeField] private InputField _loginId;
        [SerializeField] private InputField _password;
        [SerializeField] private Button _login;
        [SerializeField] private Button _register;
        [SerializeField] private Button _forgot;

        public override OutgameStep Step => OutgameStep.Login;

        protected override void OnBind()
        {
            Click(_login, () => Flow.Run(() => Flow.Login.LoginAsync(Value(_loginId), Value(_password))));
            Click(_register, () => Flow.Run(() => Flow.Login.RegisterAsync(Value(_loginId), Value(_password))));
            Click(_forgot, Flow.OpenPasswordReset);
            if (_password != null)
            {
                // 비밀번호 칸에서 Enter = 로그인
                _password.onSubmit.AddListener(_ => Flow.Run(() => Flow.Login.LoginAsync(Value(_loginId), Value(_password))));
            }
        }

        public override void OnShow()
        {
            if (_loginId != null && string.IsNullOrEmpty(_loginId.text))
            {
                _loginId.text = Flow.Login.LastLoginId;
            }

            if (_password != null)
            {
                _password.text = "";
            }
        }

        public override void Refresh()
        {
        }
    }
}
