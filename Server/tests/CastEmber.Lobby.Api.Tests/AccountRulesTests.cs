using CastEmber.Lobby.Api.Accounts;

namespace CastEmber.Lobby.Api.Tests;

public class AccountRulesTests
{
    private static readonly AccountOptions Defaults = new();

    [Theory]
    [InlineData("testpass1234", true)]
    [InlineData("Pa$$w0rd!~{}", true)]          // 기호
    [InlineData("12345678", true)]              // 8자
    [InlineData("ㅅㄷㄴ셈ㄴㄴ1234", false)]      // 한/영이 한글인 채로 친 testpass1234
    [InlineData("비밀번호12345678", false)]
    [InlineData("pass word123", false)]         // 공백
    [InlineData("pässword123", false)]          // ASCII 밖 문자
    [InlineData("short1!", false)]              // 7자
    public void 비밀번호는_영문숫자기호_8자이상(string password, bool expected)
    {
        Assert.Equal(expected, AccountRules.IsValidPassword(password));
    }

    [Fact]
    public void 비밀번호는_64자까지()
    {
        Assert.True(AccountRules.IsValidPassword(new string('a', 64)));
        Assert.False(AccountRules.IsValidPassword(new string('a', 65)));
        Assert.False(AccountRules.IsValidPassword(null));
    }

    [Theory]
    [InlineData("가나다", 6)]
    [InlineData("ab12", 4)]
    [InlineData("가a", 3)]
    public void 닉네임_너비는_한글2_영문숫자1(string nickname, int expected)
    {
        Assert.Equal(expected, AccountRules.NicknameWidth(nickname));
    }

    [Theory]
    [InlineData("가 나")]   // 공백
    [InlineData("가_나")]   // 기호
    [InlineData("ㄱㄴㄷ")]  // 자모만
    [InlineData("가나😀")]  // 이모지
    public void 허용하지_않는_글자가_있으면_너비는_null(string nickname)
    {
        Assert.Null(AccountRules.NicknameWidth(nickname));
    }

    [Theory]
    [InlineData("가나", true)]                 // 2글자, 너비 4
    [InlineData("ab", true)]
    [InlineData("가나다라마바사아", true)]     // 8글자, 너비 16
    [InlineData("abcdefghijklmnop", true)]     // 16글자, 너비 16
    [InlineData("가", false)]                  // 1글자
    [InlineData("가나다라마바사아자", false)]  // 너비 18
    [InlineData("abcdefghijklmnopq", false)]   // 너비 17
    public void 닉네임은_2글자이상_너비16이하(string nickname, bool expected)
    {
        Assert.Equal(expected, AccountRules.IsValidNickname(nickname, Defaults));
    }

    [Fact]
    public void 기획이_최대너비를_바꾸면_설정만으로_반영된다()
    {
        var options = new AccountOptions { NicknameMaxWidth = 14 };
        Assert.True(AccountRules.IsValidNickname("가나다라마바사", options));    // 너비 14
        Assert.False(AccountRules.IsValidNickname("가나다라마바사아", options)); // 너비 16
    }

    [Theory]
    [InlineData("user01", true)]
    [InlineData("  User01 ", true)]   // 앞뒤 공백 제거, 소문자로 바꿈
    [InlineData("abc", false)]        // 너무 짧음
    [InlineData("1user", false)]      // 숫자로 시작
    [InlineData("user-01", false)]    // 하이픈
    [InlineData("유저01", false)]
    public void 아이디_형식(string loginId, bool expected)
    {
        Assert.Equal(expected, AccountRules.IsValidLoginId(AccountRules.NormalizeLoginId(loginId)));
    }

    [Fact]
    public void 복구코드는_하이픈_공백_대소문자를_무시한다()
    {
        var code = SecretTokens.CreateRecoveryCode();
        Assert.Matches("^[A-Z0-9]{4}-[A-Z0-9]{4}-[A-Z0-9]{4}-[A-Z0-9]{4}$", code);
        Assert.Equal(
            SecretTokens.NormalizeRecoveryCode(code),
            SecretTokens.NormalizeRecoveryCode(" " + code.ToLowerInvariant().Replace("-", " ") + " "));
    }
}
