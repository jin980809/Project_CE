using System.Threading.Tasks;
using ProjectCE.Core.Api;
using UnityEngine;

namespace ProjectCE.Features.Outgame
{
    /// <summary>로그인·가입 단계.</summary>
    public sealed class LoginStep
    {
        private const string LastLoginIdKey = "ProjectCE.Outgame.LastLoginId";

        private const string RememberKey = "ProjectCE.Outgame.AutoLogin";

        private readonly OutgameFlow _flow;

        /// <summary>가입 직후 받은 복구 코드. 화면은 이 값이 있으면 꼭 보여 준다. (이때 한 번만 받음)</summary>
        public string RecoveryCode { get; private set; }

        /// <summary>
        /// 이번에 가입한 계정의 복구 코드. 가입 완료 팝업을 닫은 뒤에도 닉네임을 정할 때까지 닉네임 화면 옆에 한 번 더 보여 준다
        /// (와이어프레임 14p, 복구 코드 반복 강조). 닉네임을 정하거나 로그아웃하면 지운다.
        /// </summary>
        public string NewAccountRecoveryCode { get; private set; }

        /// <summary>지난번에 로그인한 아이디. 입력칸 기본값으로 쓴다.</summary>
        public string LastLoginId => PlayerPrefs.GetString(LastLoginIdKey, "");

        /// <summary>자동 로그인 체크박스. 켜 둔 채 로그인(가입)하면 다음에 게임을 켤 때 저절로 로그인된다. 처음에는 켜져 있다.</summary>
        public bool Remember
        {
            get => PlayerPrefs.GetInt(RememberKey, 1) != 0;
            set => PlayerPrefs.SetInt(RememberKey, value ? 1 : 0);
        }

        internal LoginStep(OutgameFlow flow)
        {
            _flow = flow;
        }

        public async Task LoginAsync(string loginId, string password)
        {
            Require(loginId, password);
            await SignInAsync(loginId.Trim(), password);
            RecoveryCode = null;
            await _flow.AfterLogin();
        }

        /// <summary>자동 로그인. 끊긴 로그인이면 로그인 화면에 이유가 보이고, 서버에 닿지 못했으면 저장해 둔 것을 남겨 다음에 다시 쓴다.</summary>
        internal async Task ResumeAsync(string token)
        {
            await _flow.Api.ResumeAsync(token);
            await _flow.AfterLogin();
        }

        private async Task SignInAsync(string loginId, string password)
        {
            var result = await _flow.Api.LoginAsync(loginId, password);
            PlayerPrefs.SetString(LastLoginIdKey, loginId);
            if (LobbyApi.IsMock)
            {
                return;
            }

            if (Remember)
            {
                SavedLogin.Save(result.Token);
            }
            else
            {
                SavedLogin.Clear();
            }
        }

        /// <summary>가입하고 바로 로그인한다. 복구 코드는 <see cref="RecoveryCode"/>에 남는다.</summary>
        /// <param name="passwordConfirm">비밀번호 확인 칸. null이면 확인하지 않는다(개발용 화면).</param>
        public async Task RegisterAsync(string loginId, string password, string passwordConfirm = null)
        {
            Require(loginId, password);
            if (passwordConfirm != null && passwordConfirm != password)
            {
                throw new OutgameException(OutgameErrors.PasswordMismatch, "비밀번호 확인이 다릅니다.");
            }

            var result = await _flow.Api.RegisterAsync(loginId.Trim(), password);
            RecoveryCode = result.RecoveryCode;
            NewAccountRecoveryCode = result.RecoveryCode;
            _flow.NotifyChanged();
            await SignInAsync(loginId.Trim(), password);
            await _flow.AfterLogin();
        }

        /// <summary>복구 코드를 사용자가 확인했다. (화면에서 "확인" 버튼)</summary>
        public void DismissRecoveryCode()
        {
            RecoveryCode = null;
            _flow.NotifyChanged();
        }

        /// <summary>닉네임을 정했다. 닉네임 화면 옆 복구 코드를 치운다.</summary>
        internal void ForgetNewAccountCode() => NewAccountRecoveryCode = null;

        public async Task LogoutAsync()
        {
            _flow.Room.LeaveWithoutWaiting();
            RecoveryCode = null;
            NewAccountRecoveryCode = null;
            SavedLogin.Clear();
            try
            {
                await _flow.Api.LogoutAsync();
            }
            finally
            {
                // 서버에 닿지 못해도 이 PC에서는 로그아웃됐으므로 로그인 화면으로 간다.
                await _flow.AfterLogout();
            }
        }

        /// <summary>서버 설정이 없는 빌드면 막는다. 그대로 두면 목업이 아무 비밀번호나 받아 줘 닉네임 화면으로 넘어간다.</summary>
        internal static void RequireServer()
        {
            if (LobbyApi.ServerConfigMissing)
            {
                throw new OutgameException(OutgameErrors.ServerConfigMissing, "Config/client.secret.json이 없습니다.");
            }
        }

        private static void Require(string loginId, string password)
        {
            RequireServer();
            if (string.IsNullOrWhiteSpace(loginId) || string.IsNullOrEmpty(password))
            {
                throw new OutgameException(OutgameErrors.InputRequired, "아이디와 비밀번호를 입력하세요.");
            }
        }
    }
}
