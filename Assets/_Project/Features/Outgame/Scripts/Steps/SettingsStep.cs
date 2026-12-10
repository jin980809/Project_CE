using System.Threading.Tasks;
using ProjectCE.Core.Api;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 설정 단계: 닉네임 바꾸기, 계정 삭제. (소리·화면 설정은 기획이 정해지면 추가)
    /// </summary>
    public sealed class SettingsStep
    {
        private readonly OutgameFlow _flow;

        /// <summary>마지막 중복·금칙어 확인 결과. 확인 전이면 null.</summary>
        public NicknameCheckResult LastCheck { get; private set; }

        /// <summary>방금 닉네임을 바꿨다. 화면이 "바꿨어요"를 보여 준다.</summary>
        public bool Renamed { get; private set; }

        internal SettingsStep(OutgameFlow flow)
        {
            _flow = flow;
        }

        internal void Reset()
        {
            LastCheck = null;
            Renamed = false;
        }

        public async Task CheckNicknameAsync(string nickname)
        {
            RequireNickname(nickname);
            Renamed = false;
            LastCheck = await _flow.Api.CheckNicknameAsync(nickname.Trim());
            _flow.NotifyChanged();
        }

        public async Task RenameAsync(string nickname)
        {
            RequireNickname(nickname);
            await _flow.Api.SetNicknameAsync(nickname.Trim());
            LastCheck = null;
            Renamed = true;
            _flow.NotifyChanged();
        }

        /// <summary>계정 삭제. 비밀번호를 한 번 더 받는다. 지우면 로그인 화면으로.</summary>
        public async Task DeleteAccountAsync(string password)
        {
            if (string.IsNullOrEmpty(password))
            {
                throw new OutgameException(OutgameErrors.InputRequired, "비밀번호를 입력하세요.");
            }

            _flow.Room.LeaveWithoutWaiting();
            await _flow.Api.DeleteAccountAsync(password);
            await _flow.AfterLogout();
        }

        private static void RequireNickname(string nickname)
        {
            if (string.IsNullOrWhiteSpace(nickname))
            {
                throw new OutgameException(OutgameErrors.InputRequired, "닉네임을 입력하세요.");
            }
        }
    }
}
