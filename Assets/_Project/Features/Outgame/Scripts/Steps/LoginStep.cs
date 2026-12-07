using System.Threading.Tasks;
using UnityEngine;

namespace ProjectCE.Features.Outgame
{
    /// <summary>로그인·가입 단계.</summary>
    public sealed class LoginStep
    {
        private const string LastLoginIdKey = "ProjectCE.Outgame.LastLoginId";

        private readonly OutgameFlow _flow;

        /// <summary>가입 직후 받은 복구 코드. 화면은 이 값이 있으면 꼭 보여 준다. (이때 한 번만 받음)</summary>
        public string RecoveryCode { get; private set; }

        /// <summary>지난번에 로그인한 아이디. 입력칸 기본값으로 쓴다.</summary>
        public string LastLoginId => PlayerPrefs.GetString(LastLoginIdKey, "");

        internal LoginStep(OutgameFlow flow)
        {
            _flow = flow;
        }

        public async Task LoginAsync(string loginId, string password)
        {
            Require(loginId, password);
            await _flow.Api.LoginAsync(loginId.Trim(), password);
            PlayerPrefs.SetString(LastLoginIdKey, loginId.Trim());
            RecoveryCode = null;
            await _flow.AfterLogin();
        }

        /// <summary>가입하고 바로 로그인한다. 복구 코드는 <see cref="RecoveryCode"/>에 남는다.</summary>
        public async Task RegisterAsync(string loginId, string password)
        {
            Require(loginId, password);
            var result = await _flow.Api.RegisterAsync(loginId.Trim(), password);
            RecoveryCode = result.RecoveryCode;
            _flow.NotifyChanged();
            await _flow.Api.LoginAsync(loginId.Trim(), password);
            PlayerPrefs.SetString(LastLoginIdKey, loginId.Trim());
            await _flow.AfterLogin();
        }

        /// <summary>복구 코드를 사용자가 확인했다. (화면에서 "확인" 버튼)</summary>
        public void DismissRecoveryCode()
        {
            RecoveryCode = null;
            _flow.NotifyChanged();
        }

        public async Task LogoutAsync()
        {
            _flow.Room.LeaveWithoutWaiting();
            await _flow.Api.LogoutAsync();
            await _flow.AfterLogout();
        }

        private static void Require(string loginId, string password)
        {
            if (string.IsNullOrWhiteSpace(loginId) || string.IsNullOrEmpty(password))
            {
                throw new OutgameException(OutgameErrors.InputRequired, "아이디와 비밀번호를 입력하세요.");
            }
        }
    }
}
