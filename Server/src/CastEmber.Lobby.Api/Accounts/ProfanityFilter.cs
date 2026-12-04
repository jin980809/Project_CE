using Microsoft.Extensions.Options;

namespace CastEmber.Lobby.Api.Accounts;

/// <summary>
/// 닉네임 금칙어 검사. 목록은 기획이 주는 파일을 서버에만 두고 읽는다. (클라이언트 빌드에 넣지 않는다)
/// 닉네임에는 공백·기호가 들어올 수 없으므로 "포함 여부"만 대소문자 무시로 본다.
/// </summary>
public sealed class ProfanityFilter
{
    private readonly string[] _words;

    public ProfanityFilter(IOptions<AccountOptions> options, IHostEnvironment environment, ILogger<ProfanityFilter> logger)
    {
        var file = options.Value.ProfanityListFile;
        if (string.IsNullOrWhiteSpace(file))
        {
            _words = [];
            return;
        }

        var path = Path.GetFullPath(file, environment.ContentRootPath);
        if (!File.Exists(path))
        {
            logger.LogWarning("금칙어 파일이 없어 금칙어 검사를 하지 않습니다: {Path}", path);
            _words = [];
            return;
        }

        _words = File.ReadAllLines(path)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.ToLowerInvariant())
            .Distinct()
            .ToArray();
        logger.LogInformation("금칙어 {Count}개를 불러왔습니다.", _words.Length);
    }

    public bool Contains(string nickname)
    {
        var lowered = nickname.ToLowerInvariant();
        return _words.Any(word => lowered.Contains(word, StringComparison.Ordinal));
    }
}
