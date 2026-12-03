using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace CastEmber.Lobby.Api.Accounts;

/// <summary>
/// 로그인 토큰과 복구 코드를 만든다. 둘 다 원문은 클라이언트에 한 번만 주고, DB에는 해시만 저장한다.
/// </summary>
public static class SecretTokens
{
    // 헷갈리는 글자(0/O, 1/I/L)를 뺐다. 사람이 종이에 적어 두었다가 입력하는 값이라서.
    private const string RecoveryAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int RecoveryLength = 16;

    /// <summary>로그인 토큰: 32바이트 난수. 추측이 불가능하므로 느린 해시 대신 SHA-256으로 충분하다.</summary>
    public static string CreateSessionToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    public static byte[] HashSessionToken(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    /// <summary>복구 코드: XXXX-XXXX-XXXX-XXXX 형식.</summary>
    public static string CreateRecoveryCode()
    {
        var chars = RandomNumberGenerator.GetString(RecoveryAlphabet, RecoveryLength);
        return string.Join('-', Enumerable.Range(0, RecoveryLength / 4).Select(i => chars.Substring(i * 4, 4)));
    }

    /// <summary>입력한 복구 코드에서 하이픈·공백을 빼고 대문자로 맞춘다. 해시는 이 값으로 만든다.</summary>
    public static string NormalizeRecoveryCode(string? code) =>
        new((code ?? string.Empty).Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
}
