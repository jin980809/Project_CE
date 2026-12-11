using System.Threading.Tasks;
using ProjectCE.Core.Api;

namespace ProjectCE.Features.Outgame
{
    /// <summary>닉네임 설정 단계. 닉네임이 없는 계정만 거친다.</summary>
    public sealed class NicknameStep
    {
        private readonly OutgameFlow _flow;

        /// <summary>마지막 중복·금칙어 확인 결과. 확인 전이면 null.</summary>
        public NicknameCheckResult LastCheck { get; private set; }

        internal NicknameStep(OutgameFlow flow)
        {
            _flow = flow;
        }

        /// <summary>쓸 수 있는지 미리 확인. 쓸 수 없어도 실패가 아니라 LastCheck.Available = false.</summary>
        public async Task CheckAsync(string nickname)
        {
            Require(nickname);
            LastCheck = await _flow.Api.CheckNicknameAsync(nickname.Trim());
            _flow.NotifyChanged();
        }

        public async Task SubmitAsync(string nickname)
        {
            Require(nickname);
            await _flow.Api.SetNicknameAsync(nickname.Trim());
            LastCheck = null;
            _flow.Login.ForgetNewAccountCode();
            await _flow.AfterNickname();
        }

        /// <summary>
        /// 닉네임 화면의 "확인"(와이어프레임 14p): 중복·금칙어를 확인해 쓸 수 있으면 바로 정하고 넘어간다.
        /// 쓸 수 없으면 넘어가지 않고 <see cref="LastCheck"/>에 이유를 남긴다(화면이 "이미 사용 중" 등을 보여 줌).
        /// </summary>
        public async Task ConfirmAsync(string nickname)
        {
            await CheckAsync(nickname);
            if (LastCheck == null || !LastCheck.Available)
            {
                return;
            }

            // 확인과 정하기 사이에 다른 사람이 먼저 가져가면 서버가 NicknameTaken으로 거절한다(실패 문구로 보임).
            await SubmitAsync(nickname);
        }

        private static void Require(string nickname)
        {
            if (string.IsNullOrWhiteSpace(nickname))
            {
                throw new OutgameException(OutgameErrors.InputRequired, "닉네임을 입력하세요.");
            }
        }
    }
}
