namespace CastEmber.Lobby.Api.Accounts;

/// <summary>
/// 계정 규칙 중 기획이 바꿀 수 있는 값. appsettings.json의 "Account" 구역에서 읽는다.
/// 예: 닉네임 최대 너비를 16 → 14로 바꾸려면 코드 수정 없이 설정만 바꾸고 재시작한다.
/// </summary>
public sealed class AccountOptions
{
    public const string SectionName = "Account";

    /// <summary>닉네임 최소 글자 수. 한글·영문 모두 1글자로 센다.</summary>
    public int NicknameMinChars { get; set; } = 2;

    /// <summary>닉네임 최대 너비. 한글 2, 영문·숫자 1로 센다. (기획 답변 12/02)</summary>
    public int NicknameMaxWidth { get; set; } = 16;

    /// <summary>로그인 세션 유지 시간.</summary>
    public int SessionLifetimeHours { get; set; } = 24 * 7;

    /// <summary>
    /// 만료되거나 끊긴 로그인 기록을 남겨 두는 날 수. 지나면 지운다. 1보다 작게 적어도 1일은 남긴다.
    /// 남아 있는 동안은 이전 기기가 "다른 곳에서 로그인했습니다" 안내를 받을 수 있다.
    /// </summary>
    public int SessionKeepDays { get; set; } = 7;

    /// <summary>외형 데이터(JSON) 최대 길이. 클라이언트가 실수로 큰 값을 보내 DB를 채우는 것을 막는다.</summary>
    public int AppearanceMaxLength { get; set; } = 4096;

    /// <summary>가입·로그인·비밀번호 재설정 요청을 IP 하나당 1분에 몇 번까지 받을지. 비밀번호 대입 공격을 늦춘다.</summary>
    public int AuthRequestsPerMinute { get; set; } = 20;

    /// <summary>
    /// 금칙어 목록 파일 경로 (한 줄에 한 단어). 서버에만 두고 저장소에는 올리지 않는다.
    /// 상대 경로면 실행 폴더 기준. 비어 있거나 파일이 없으면 금칙어 검사를 하지 않는다.
    /// </summary>
    public string? ProfanityListFile { get; set; }
}
