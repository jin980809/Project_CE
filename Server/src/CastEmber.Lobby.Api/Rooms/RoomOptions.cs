namespace CastEmber.Lobby.Api.Rooms;

/// <summary>
/// 방 규칙 중 기획이 바꿀 수 있는 값. appsettings.json의 "Room" 구역에서 읽는다.
/// </summary>
public sealed class RoomOptions
{
    public const string SectionName = "Room";

    /// <summary>방 최대 인원. 게임 쪽 RoomLimits.MaxPlayers와 같아야 한다. (12/17 4 → 6)</summary>
    public int MaxPlayers { get; set; } = 6;

    /// <summary>방 이름 최대 글자 수.</summary>
    public int NameMaxChars { get; set; } = 24;

    /// <summary>비공개방 비밀번호 최대 길이.</summary>
    public int PasswordMaxLength { get; set; } = 32;

    /// <summary>방장 클라이언트가 하트비트를 보내는 주기. 방을 만들 때 응답으로 알려 준다.</summary>
    public int HeartbeatIntervalSeconds { get; set; } = 10;

    /// <summary>마지막 하트비트 뒤 이 시간이 지나면 방장이 꺼진 것으로 보고 목록에서 뺀다.</summary>
    public int HeartbeatTimeoutSeconds { get; set; } = 30;

    /// <summary>참가표가 살아 있는 시간(초). 대기실에서 기다리다 섬으로 넘어갈 때까지 쓸 수 있을 만큼.</summary>
    public int TicketSeconds { get; set; } = 1800;

    /// <summary>닫히거나 방장이 사라진 방 기록을 남겨 두는 날 수. 지나면 지운다. 1보다 작게 적어도 1일은 남긴다.</summary>
    public int KeepDays { get; set; } = 7;

    /// <summary>방 목록 한 번에 돌려줄 최대 개수.</summary>
    public int ListLimit { get; set; } = 100;
}
