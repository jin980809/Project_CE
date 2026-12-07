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
            await _flow.AfterNickname();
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
