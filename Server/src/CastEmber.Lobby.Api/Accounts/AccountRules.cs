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

    /// <summary>
    /// 비밀번호: 8~64자, 영문·숫자·기호(공백 없는 ASCII '!'~'~')만.
    /// 왜: 한/영이 한글인 채로 치면 "testpass"가 "ㅅㄷㄴ셈ㄴㄴ"로 들어가는데 별표라 보이지 않아서, 본인도 모르는 비밀번호로 가입됐다.
    /// 로그인은 이 규칙을 보지 않는다(이미 한글로 가입된 계정도 그대로 로그인할 수 있게).
    /// </summary>
    public static bool IsValidPassword(string? password) =>
        password is { Length: >= PasswordMinLength and <= PasswordMaxLength } && password.All(ch => ch is >= '!' and <= '~');

    /// <summary>비밀번호 규칙을 어겼을 때 보내는 문구.</summary>
    public static string PasswordRuleMessage => $"비밀번호는 영문·숫자·기호 {PasswordMinLength}~{PasswordMaxLength}자여야 합니다. (한글·공백 불가)";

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
