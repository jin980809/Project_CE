using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>비밀번호 찾기: 아이디 + 복구 코드 + 새 비밀번호. 바꾸면 새 복구 코드를 한 번 보여 준다.</summary>
    public sealed class PasswordResetScreen : OutgameScreen
    {
        [Header("입력")]
        [SerializeField] private GameObject _form;
        [SerializeField] private InputField _loginId;
        [SerializeField] private InputField _recoveryCode;
        [SerializeField] private InputField _newPassword;
        [SerializeField] private Button _reset;
        [SerializeField] private Button _back;

        [Header("바꾼 뒤")]
        [SerializeField] private GameObject _done;
        [SerializeField] private InputField _newCode;
        [SerializeField] private Button _doneButton;

        public override OutgameStep Step => OutgameStep.PasswordReset;

        protected override void OnBind()
        {
            Click(_reset, () => Flow.Run(() => Flow.PasswordReset.ResetAsync(Value(_loginId), Value(_recoveryCode), Value(_newPassword))));
            Click(_back, Flow.BackToLogin);
            Click(_doneButton, Flow.PasswordReset.Done);
        }

        public override void OnShow()
        {
            if (_loginId != null)
            {
                _loginId.text = Flow.Login.LastLoginId;
            }

            if (_recoveryCode != null)
            {
                _recoveryCode.text = "";
            }

            if (_newPassword != null)
            {
                _newPassword.text = "";
            }
        }

        public override void Refresh()
        {
            var code = Flow.PasswordReset.NewRecoveryCode;
            var done = !string.IsNullOrEmpty(code);
            SetActive(_form, !done);
            SetActive(_done, done);
            if (done && _newCode != null)
            {
                _newCode.text = code;
            }
        }
    }
}
