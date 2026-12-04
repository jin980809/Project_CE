using System.Text;
using System.Text.RegularExpressions;

namespace CastEmber.Lobby.Api.Accounts;

/// <summary>
/// 아이디·비밀번호·닉네임 형식 규칙. DB를 보지 않는 순수 검사만 모아 둬서 단위 테스트하기 쉽게 한다.
/// </summary>
public static partial class AccountRules
{
    public const int PasswordMinLength = 8;
    public const int PasswordMaxLength = 64;

    // 영문 소문자로 시작, 소문자·숫자·밑줄 4~20자. 대문자는 받아서 소문자로 바꾼다.
    [GeneratedRegex("^[a-z][a-z0-9_]{3,19}$", RegexOptions.CultureInvariant)]
    private static partial Regex LoginIdPattern();

    public static string NormalizeLoginId(string? loginId) => (loginId ?? string.Empty).Trim().ToLowerInvariant();

    public static bool IsValidLoginId(string normalizedLoginId) => LoginIdPattern().IsMatch(normalizedLoginId);

    public static bool IsValidPassword(string? password) =>
        password is { Length: >= PasswordMinLength and <= PasswordMaxLength };

    // 한글 자모를 조합형으로 맞춘다. 맥 등에서 "가"가 "ㄱ+ㅏ" 두 글자로 들어오는 경우가 있다.
    public static string NormalizeNickname(string? nickname) =>
        (nickname ?? string.Empty).Trim().Normalize(NormalizationForm.FormC);

    /// <summary>
    /// 닉네임 너비. 완성형 한글은 2, 영문·숫자는 1. 그 밖의 글자(공백, 기호, 이모지, 자모만 있는 글자)가 있으면 null.
    /// </summary>
    public static int? NicknameWidth(string nickname)
    {
        var width = 0;
        foreach (var ch in nickname)
        {
            if (ch is >= '가' and <= '힣')
            {
                width += 2;
            }
            else if (char.IsAsciiLetterOrDigit(ch))
            {
                width += 1;
            }
            else
            {
                return null;
            }
        }

        return width;
    }

    public static bool IsValidNickname(string normalizedNickname, AccountOptions options) =>
        normalizedNickname.Length >= options.NicknameMinChars
        && NicknameWidth(normalizedNickname) is { } width
        && width <= options.NicknameMaxWidth;
}
