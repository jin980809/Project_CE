namespace CastEmber.Lobby.Api.Rooms;

// 방 API 요청·응답 형식. JSON 이름은 camelCase로 나간다.

/// <param name="Password">비우면 공개방. 넣으면 비공개방(참가할 때 같은 비밀번호 필요).</param>
/// <param name="Address">방장 PC의 같은 공유기용 IP(예: 192.168.0.12). (예전 클라이언트는 여기에 EOS 주소를 넣기도 해서 그것도 받는다)</param>
/// <param name="Port">Mirror 포트. 기본 KCP Transport는 7777.</param>
/// <param name="WorldId">이 방에서 여는 내 월드. 넣으면 목록에 그 월드의 버틴 일수가 보이고 참여 기록이 남는다.
/// 지금은 비워도 된다(임시 로비 테스트용). 정식 클라이언트는 항상 넣는다.</param>
/// <param name="OnlineAddress">방장 PC의 인터넷용 EOS 주소("eos:" + ProductUserId 32자). 방장이 EOS를 못 쓰면 비운다.</param>
public sealed record CreateRoomRequest(string? Name, string? Password, string? Address, int? Port, long? WorldId = null, string? OnlineAddress = null);

/// <param name="HeartbeatIntervalSeconds">방장 클라이언트는 이 주기로 heartbeat를 보내야 한다. 끊기면 방이 목록에서 빠진다.</param>
public sealed record CreateRoomResponse(long RoomId, int HeartbeatIntervalSeconds);

/// <param name="Locked">비공개방이면 true. 참가할 때 비밀번호를 받는다.</param>
/// <param name="Joined">내가 이 방의 월드에서 플레이한 적이 있으면 true. (방을 만들거나 참가한 기록 기준)</param>
/// <param name="LastPlayedAt">내가 이 월드에서 마지막으로 플레이한 시각. 처음이면 null.</param>
/// <param name="InProgress">방장이 출발했으면 true(진행 중, 중도 참여). false면 대기실에서 출발을 기다리는 중.</param>
public sealed record RoomSummary(
    long RoomId,
    string Name,
    string HostNickname,
    int CurrentPlayers,
    int MaxPlayers,
    int DaysSurvived,
    bool Locked,
    bool Joined,
    DateTimeOffset? LastPlayedAt,
    bool InProgress);

public sealed record JoinRoomRequest(string? Password);

/// <param name="Address">방장의 같은 공유기용 IP. Mirror NetworkManager.networkAddress에 넣을 값.</param>
/// <param name="OnlineAddress">방장의 인터넷용 EOS 주소. 없으면 null. 참가자 PC가 EOS를 쓸 수 있으면 이쪽으로 접속한다(다른 공유기에서도 됨).</param>
/// <param name="Ticket">참가표. 방장 PC에 접속할 때 내밀면 방장이 로비 API로 확인한다(RoomOptions.TicketSeconds 동안).</param>
/// <param name="Seed">방장 월드의 섬 시드. 이미 출발한 방에 온 사람이 방장에게 접속하기 전에 섬을 미리 계산하는 데 쓴다. 월드 없이 만든 방이면 0.</param>
public sealed record JoinRoomResponse(string Address, int Port, string Ticket, string? OnlineAddress = null, long Seed = 0);

/// <summary>
/// 섬에서 끊긴 참가자가 "돌아가도 되나요?"를 물었을 때의 답. 방장이 돌아올 때까지 몇 초마다 다시 묻는다.
/// </summary>
/// <param name="State">closed: 방장이 방을 닫았다(메인 화면으로). host_lost: 방장 소식이 끊겼다(기다린다).
/// waiting: 방장이 같은 월드로 방을 다시 열었지만 아직 출발 전(기다린다). ready: 아래 주소와 참가표로 바로 접속한다.</param>
/// <param name="RoomId">지금 방 번호. 방장이 게임을 다시 켜서 방이 바뀌었으면 새 방 번호다.</param>
/// <param name="Address">ready일 때만. 나머지 값의 뜻은 JoinRoomResponse와 같다.</param>
public sealed record ReturnRoomResponse(
    string State,
    long RoomId,
    string? Address = null,
    int Port = 0,
    string? OnlineAddress = null,
    string? Ticket = null);

public sealed record VerifyTicketRequest(string? Ticket);

/// <summary>방장이 확인한 참가표의 주인.</summary>
public sealed record VerifyTicketResponse(long AccountId, string Nickname);

/// <param name="CurrentPlayers">방장 포함 현재 인원.</param>
/// <param name="DaysSurvived">버틴 일수. 방 목록에 표시된다.</param>
/// <param name="Started">방장이 출발했으면 true. 한 번 기록되면 방을 닫을 때까지 "진행 중"이다. (false를 보내도 되돌리지 않음)</param>
public sealed record RoomHeartbeatRequest(int? CurrentPlayers, int? DaysSurvived, bool Started = false);
