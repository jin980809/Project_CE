using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 회원가입(와이어프레임 13p): 아이디, 비밀번호, 비밀번호 확인, 가입하기, ← 로그인으로.
    /// 가입하면 바로 로그인되고, 복구 코드를 "가입 완료" 팝업(<see cref="OutgameView"/>)으로 한 번 보여 준다.
    /// 아이디 중복·형식 같은 실패는 아래 알림 줄에 나온다.
    /// </summary>
    public sealed class RegisterScreen : OutgameScreen
    {
        [SerializeField] private InputField _loginId;
        [SerializeField] private InputField _password;
        [SerializeField] private InputField _passwordConfirm;
        [SerializeField] private Button _register;
        [SerializeField] private Button _back;

        public override OutgameStep Step => OutgameStep.Register;

        protected override void OnBind()
        {
            Click(_register, Submit);
            Click(_back, Flow.BackToLogin);
            if (_passwordConfirm != null)
            {
                // 비밀번호 확인 칸에서 Enter = 가입하기
                _passwordConfirm.onSubmit.AddListener(_ => Submit());
            }
        }

        public override void OnShow()
        {
            if (_loginId != null)
            {
                _loginId.text = "";
            }

            if (_password != null)
            {
                _password.text = "";
            }

            if (_passwordConfirm != null)
            {
                _passwordConfirm.text = "";
            }
        }

        public override void Refresh()
        {
        }

        private void Submit() =>
            Flow.Run(() => Flow.Login.RegisterAsync(Value(_loginId), Value(_password), Value(_passwordConfirm)));
    }
}
