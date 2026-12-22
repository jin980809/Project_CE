using System.Threading.Tasks;

namespace ProjectCE.Features.Outgame
{
    /// <summary>비밀번호 찾기 단계: 아이디 + 복구 코드로 새 비밀번호를 정한다. 새 복구 코드가 다시 발급된다.</summary>
    public sealed class PasswordResetStep
    {
        private readonly OutgameFlow _flow;

        /// <summary>재설정 뒤 새로 받은 복구 코드. 화면은 꼭 보여 준다. (예전 코드는 더 이상 못 씀)</summary>
        public string NewRecoveryCode { get; private set; }

        internal PasswordResetStep(OutgameFlow flow)
        {
            _flow = flow;
        }

        public async Task ResetAsync(string loginId, string recoveryCode, string newPassword)
        {
            LoginStep.RequireServer();
            if (string.IsNullOrWhiteSpace(loginId) || string.IsNullOrWhiteSpace(recoveryCode) || string.IsNullOrEmpty(newPassword))
            {
                throw new OutgameException(OutgameErrors.InputRequired, "아이디, 복구 코드, 새 비밀번호를 모두 입력하세요.");
            }

            NewRecoveryCode = await _flow.Api.ResetPasswordAsync(loginId.Trim(), recoveryCode.Trim(), newPassword);
            _flow.NotifyChanged();
        }

        /// <summary>새 복구 코드를 확인하고 로그인으로 돌아간다.</summary>
        public void Done()
        {
            NewRecoveryCode = null;
            _flow.BackToLogin();
        }
    }
}
