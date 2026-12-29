using System.Threading.Tasks;
using ProjectCE.Core.Api;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 설정 단계: 닉네임 바꾸기(타이틀의 닉네임을 누르면 뜨는 창), 계정 삭제. (소리·화면 설정은 기획이 정해지면 추가)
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

        /// <summary>닉네임 바꾸기 창을 새로 열 때. 지난 확인 결과를 지운다.</summary>
        public void BeginRename()
        {
            Reset();
            _flow.NotifyChanged();
        }

        /// <summary>
        /// 닉네임 바꾸기 창의 "바꾸기": 처음 닉네임 정할 때처럼 중복·금칙어를 확인해 쓸 수 있으면 바로 바꾼다.
        /// 쓸 수 없으면 바꾸지 않고 <see cref="LastCheck"/>에 이유를 남긴다(창이 "이미 사용 중" 등을 보여 줌).
        /// </summary>
        public async Task ConfirmRenameAsync(string nickname)
        {
            RequireNickname(nickname);
            if (_flow.Me != null && _flow.Me.Nickname == nickname.Trim())
            {
                throw new OutgameException(OutgameErrors.NicknameSame, "지금 쓰는 닉네임과 같습니다.");
            }

            await CheckNicknameAsync(nickname);
            if (LastCheck == null || !LastCheck.Available)
            {
                return;
            }

            // 확인과 바꾸기 사이에 다른 사람이 먼저 가져가면 서버가 NicknameTaken으로 거절한다(창 안에 문구로 보임).
            await RenameAsync(nickname);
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
            SavedLogin.Clear();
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
