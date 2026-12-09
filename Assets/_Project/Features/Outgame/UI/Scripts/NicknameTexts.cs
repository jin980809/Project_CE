using ProjectCE.Core.Api;

namespace ProjectCE.Features.Outgame
{
    /// <summary>닉네임 확인 결과 문구. 닉네임 정하기·설정 화면이 같이 쓴다.</summary>
    public static class NicknameTexts
    {
        public const string Rule = "2글자 이상, 한글 8자(영문 16자) 이하";

        /// <summary>지금 입력한 닉네임에 대한 확인 결과. 확인한 뒤 고쳤으면 규칙 안내로 돌아간다.</summary>
        public static string Status(NicknameCheckResult check, string typed)
        {
            if (check == null || check.Nickname != (typed ?? "").Trim())
            {
                return Rule;
            }

            return check.Available ? "쓸 수 있는 닉네임이에요." : OutgameTexts.Error(check.Reason);
        }
    }
}
