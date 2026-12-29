using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ProjectCE.Core.Api
{
    /// <summary>
    /// 로비 서버(EC2)에 보내는 요청 목록. 게임 코드는 <see cref="LobbyApi.Current"/>로 이 인터페이스만 쓴다.
    /// 진짜 서버로 보낼지(<see cref="HttpLobbyApi"/>), 가짜로 답할지(<see cref="MockLobbyApi"/>)는 설정으로 바뀌고 부르는 코드는 같다.
    ///
    /// 모든 메서드는 실패하면 <see cref="ApiException"/>을 던진다. 메인 스레드에서 부른다.
    /// </summary>
    public interface ILobbyApi
    {
        /// <summary>로그인해서 세션이 있는지.</summary>
        bool IsLoggedIn { get; }

        /// <summary>마지막으로 받은 내 계정 정보. 로그인 전이면 null.</summary>
        AccountProfile Me { get; }

        /// <summary>
        /// 세션이 끊겼을 때 (다른 곳에서 로그인, 만료). 인자는 실패 코드.
        /// 로그인 화면으로 돌아가는 처리를 한곳에서 하려고 둔다. 해당 요청의 ApiException도 따로 던져진다.
        /// </summary>
        event Action<string> SessionLost;

        // ---- 계정 ----

        /// <summary>가입. 결과의 복구 코드는 이때 한 번만 받으므로 꼭 보여 준다. 가입만 하고 로그인은 따로 한다.</summary>
        Task<RegisterResult> RegisterAsync(string loginId, string password, CancellationToken ct = default);

        /// <summary>로그인. 성공하면 토큰을 보관해서 이후 요청에 붙인다. 같은 계정의 이전 로그인은 끊긴다.</summary>
        Task<LoginResult> LoginAsync(string loginId, string password, CancellationToken ct = default);

        /// <summary>
        /// 자동 로그인. 지난번에 받아 저장해 둔 토큰(<see cref="LoginResult.Token"/>)으로 이어서 쓰고, 만료를 지금부터 다시 센다.
        /// 실패하면 로그인 안 된 상태로 남는다. 토큰이 끊겼으면 <see cref="SessionLost"/>도 불린다.
        /// </summary>
        Task ResumeAsync(string token, CancellationToken ct = default);

        /// <summary>복구 코드로 비밀번호 재설정. 새 복구 코드를 돌려준다. (로그인 불필요)</summary>
        Task<string> ResetPasswordAsync(string loginId, string recoveryCode, string newPassword, CancellationToken ct = default);

        /// <summary>내 정보를 다시 받는다.</summary>
        Task<AccountProfile> GetMeAsync(CancellationToken ct = default);

        /// <summary>닉네임 사용 가능 여부. 쓸 수 없어도 예외가 아니라 Available = false로 온다.</summary>
        Task<NicknameCheckResult> CheckNicknameAsync(string nickname, CancellationToken ct = default);

        /// <summary>닉네임 설정·변경. 2글자 이상, 너비 16 이하 (한글 2, 영문·숫자 1).</summary>
        Task<AccountProfile> SetNicknameAsync(string nickname, CancellationToken ct = default);

        /// <summary>외형 저장. appearance는 JSON으로 바꿀 수 있는 아무 객체.</summary>
        Task<AccountProfile> SetAppearanceAsync(object appearance, CancellationToken ct = default);

        /// <summary>로그아웃. 서버에 실패해도 로컬 세션은 지운다.</summary>
        Task LogoutAsync(CancellationToken ct = default);

        /// <summary>계정 삭제 (비밀번호 재확인). 내 월드와 클라우드 저장본도 모두 지워진다.</summary>
        Task DeleteAccountAsync(string password, CancellationToken ct = default);

        // ---- 방 ----

        /// <summary>열린 방 목록.</summary>
        Task<IReadOnlyList<RoomSummary>> ListRoomsAsync(CancellationToken ct = default);

        /// <summary>
        /// 방 만들기. Mirror StartHost가 성공한 뒤 부른다.
        /// password가 null이면 공개 방. worldId는 이 방에서 플레이할 내 월드 (없으면 null).
        /// address는 같은 공유기용 IP, onlineAddress는 인터넷용 EOS 주소("eos:..."; EOS를 못 쓰면 null).
        /// </summary>
        Task<CreateRoomResult> CreateRoomAsync(string name, string password, string address, int port, long? worldId = null, string onlineAddress = null, CancellationToken ct = default);

        /// <summary>참가 허락을 받고 방장 주소와 참가표를 받는다. 받은 주소로 Mirror StartClient, 접속할 때 참가표를 방장에게 낸다.</summary>
        Task<JoinRoomResult> JoinRoomAsync(long roomId, string password = null, CancellationToken ct = default);

        /// <summary>
        /// 섬에서 끊긴 참가자: 놀던 방으로 돌아갈 수 있는지 묻는다(<see cref="RoomReturn.State"/>). Ready면 비밀번호 없이 주소와 참가표를 받는다.
        /// 방장이 게임을 다시 켜서 방 번호가 바뀌었어도 예전 번호로 물으면 이어 준다. 그 방에서 논 적이 없으면 ROOM_NOT_FOUND.
        /// </summary>
        Task<RoomReturn> ReturnToRoomAsync(long roomId, CancellationToken ct = default);

        /// <summary>방장: 접속해 온 사람이 낸 참가표를 확인하고 주인(계정 번호, 닉네임)을 받는다. 틀리거나 만료됐으면 ROOM_TICKET_INVALID.</summary>
        Task<JoinTicketOwner> VerifyJoinTicketAsync(long roomId, string ticket, CancellationToken ct = default);

        /// <summary>
        /// 방장이 주기적으로 보낸다. 끊기면 방 목록에서 빠진다.
        /// started가 true면 목록에 "진행 중"으로 보인다. 한 번 기록되면 방을 닫을 때까지 유지된다.
        /// </summary>
        Task HeartbeatAsync(long roomId, int currentPlayers, int daysSurvived, bool started, CancellationToken ct = default);

        /// <summary>방 닫기 (방장만).</summary>
        Task CloseRoomAsync(long roomId, CancellationToken ct = default);

        // ---- 월드 ----

        /// <summary>내 월드 목록 (최대 3개). 칸별 저장 정보가 같이 온다.</summary>
        Task<IReadOnlyList<WorldSummary>> ListWorldsAsync(CancellationToken ct = default);

        /// <summary>월드 만들기. 3개가 넘으면 WORLD_LIMIT_REACHED.</summary>
        Task<WorldSummary> CreateWorldAsync(string name, CancellationToken ct = default);

        /// <summary>월드 삭제. 클라우드 저장본도 지워지고, 이 월드로 열린 방은 닫힌다.</summary>
        Task DeleteWorldAsync(long worldId, CancellationToken ct = default);

        /// <summary>
        /// 저장본 올리기. gzip은 압축된 저장 파일 그대로.
        /// escaped가 true면 서버가 이 월드를 탈출한 섬으로 남긴다(다시 false로 바뀌지 않음).
        /// saveIndex는 서버에 있는 latest 칸보다 커야 한다 (아니면 SAVE_INDEX_STALE). Morning에 올리면 Latest도 같이 바뀐다.
        /// genVersion은 이 저장본의 섬을 만든 생성기 버전. 서버가 월드 정보에 남겨 두고, 버전이 다른 클라이언트는 그 월드를 열지 않는다.
        /// </summary>
        Task<SaveInfo> UploadSaveAsync(long worldId, SaveSlot slot, byte[] gzip, long saveIndex, int daysSurvived, int genVersion, bool escaped = false, CancellationToken ct = default);

        /// <summary>저장본 받기. 올린 적 없는 칸이면 SAVE_NOT_FOUND.</summary>
        Task<SaveDownload> DownloadSaveAsync(long worldId, SaveSlot slot, CancellationToken ct = default);

        // ---- 기획 수치표 (로그인 필요 없음) ----

        /// <summary>이 빌드의 구조(TableStructure.Lines)로 읽을 수 있는 가장 새 배포본. 없으면 null(빌드에 든 표를 쓴다).</summary>
        Task<TablePackage> GetLatestTablesAsync(IReadOnlyList<string> structure, CancellationToken ct = default);

        /// <summary>번호로 배포본 받기. 참가자가 방장과 같은 표를 쓸 때. 없으면 TABLES_NOT_FOUND.</summary>
        Task<TablePackage> GetTablesAsync(long version, CancellationToken ct = default);
    }
}
