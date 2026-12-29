using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace ProjectCE.Core.Api
{
    /// <summary>
    /// 서버 없이 가짜로 답하는 로비 API. 서버가 꺼져 있거나 아직 없는 기능의 UI를 만들 때 쓴다.
    /// 데이터는 메모리에만 있어서 플레이를 멈추면 사라진다.
    ///
    /// - 로그인: 아무 아이디·비밀번호나 성공한다. 처음 보는 아이디면 닉네임 없는 계정을 새로 만든다. (닉네임 설정 화면 확인용)
    /// - 방: 다른 사람이 만든 예시 방이 3개 있다. 잠긴 방의 비밀번호는 "1234".
    /// - 월드·저장본: 계정당 3개, 저장 번호 규칙 등 서버와 같은 규칙으로 막는다.
    /// - 오류 화면 확인: <see cref="FailNext"/>로 다음 요청을 원하는 코드로 실패시킨다.
    /// </summary>
    public sealed class MockLobbyApi : ILobbyApi
    {
        public const string LockedRoomPassword = "1234";
        private const int MaxWorlds = 3;

        /// <summary>응답을 늦추는 시간(밀리초). 로딩 표시를 확인할 때 늘린다.</summary>
        public int DelayMilliseconds { get; set; } = 300;

        private readonly Dictionary<string, MockAccount> _accounts = new Dictionary<string, MockAccount>();
        private readonly List<MockRoom> _rooms = new List<MockRoom>();
        private readonly Dictionary<long, MockWorld> _worlds = new Dictionary<long, MockWorld>();
        private MockAccount _session;
        private string _failNextCode;
        private long _nextId = 100;

        public bool IsLoggedIn => _session != null;
        public AccountProfile Me => _session?.Profile;
        public event Action<string> SessionLost;

        public MockLobbyApi()
        {
            // 진행 중 방, 대기 중 잠긴 방, 다 찬 방(목록에 안 보임) 하나씩
            var others = new[] { ("모닥불지기", 3, RoomLimits.MaxPlayers, 12, false, true), ("섬탈출단", 1, RoomLimits.MaxPlayers, 3, true, false), ("늦게자는곰", RoomLimits.MaxPlayers, RoomLimits.MaxPlayers, 27, false, true) };
            foreach (var (host, players, max, days, locked, inProgress) in others)
            {
                _rooms.Add(new MockRoom
                {
                    HostAccountId = -1,
                    Password = locked ? LockedRoomPassword : null,
                    Summary = new RoomSummary
                    {
                        RoomId = NextId(), Name = host + "의 섬", HostNickname = host,
                        CurrentPlayers = players, MaxPlayers = max, DaysSurvived = days, Locked = locked, InProgress = inProgress,
                    },
                });
            }
        }

        /// <summary>다음 요청 하나를 이 코드로 실패시킨다. 예: <c>mock.FailNext(ApiErrorCodes.SessionReplaced)</c></summary>
        public void FailNext(string code) => _failNextCode = code;

        // ---- 계정 ----

        public async Task<RegisterResult> RegisterAsync(string loginId, string password, CancellationToken ct = default)
        {
            await Begin(ct, needsLogin: false);
            if (_accounts.ContainsKey(loginId ?? ""))
            {
                throw Error(409, ApiErrorCodes.LoginIdTaken);
            }

            var account = AddAccount(loginId);
            return new RegisterResult { AccountId = account.Profile.AccountId, RecoveryCode = "MOCK-RECOVERY-CODE" };
        }

        public async Task<LoginResult> LoginAsync(string loginId, string password, CancellationToken ct = default)
        {
            await Begin(ct, needsLogin: false);
            if (string.IsNullOrEmpty(loginId) || string.IsNullOrEmpty(password))
            {
                throw Error(401, ApiErrorCodes.LoginFailed);
            }

            _session = _accounts.TryGetValue(loginId, out var account) ? account : AddAccount(loginId);
            return new LoginResult { Token = "mock-token", ExpiresAt = DateTimeOffset.UtcNow.AddDays(7), Account = _session.Profile };
        }

        // 목업 계정은 플레이를 멈추면 사라져서 이어서 쓸 수 없다. (목업일 때는 토큰을 저장하지도 않는다)
        public Task ResumeAsync(string token, CancellationToken ct = default) =>
            Task.FromException(Error(401, ApiErrorCodes.SessionExpired));

        public async Task<string> ResetPasswordAsync(string loginId, string recoveryCode, string newPassword, CancellationToken ct = default)
        {
            await Begin(ct, needsLogin: false);
            return "MOCK-RECOVERY-CODE-2";
        }

        public async Task<AccountProfile> GetMeAsync(CancellationToken ct = default)
        {
            await Begin(ct);
            return _session.Profile;
        }

        public async Task<NicknameCheckResult> CheckNicknameAsync(string nickname, CancellationToken ct = default)
        {
            await Begin(ct);
            return new NicknameCheckResult { Nickname = nickname, Available = NicknameProblem(nickname) == null, Reason = NicknameProblem(nickname) };
        }

        public async Task<AccountProfile> SetNicknameAsync(string nickname, CancellationToken ct = default)
        {
            await Begin(ct);
            var problem = NicknameProblem(nickname);
            if (problem != null)
            {
                throw Error(problem == ApiErrorCodes.NicknameTaken ? 409 : 400, problem);
            }

            _session.Profile.Nickname = nickname;
            return _session.Profile;
        }

        public async Task<AccountProfile> SetAppearanceAsync(object appearance, CancellationToken ct = default)
        {
            await Begin(ct);
            _session.Profile.Appearance = appearance == null ? null : JToken.FromObject(appearance);
            return _session.Profile;
        }

        public async Task LogoutAsync(CancellationToken ct = default)
        {
            await Begin(ct, needsLogin: false);
            _session = null;
        }

        public async Task DeleteAccountAsync(string password, CancellationToken ct = default)
        {
            await Begin(ct);
            foreach (var world in _worlds.Values.Where(w => w.OwnerId == _session.Profile.AccountId).ToList())
            {
                RemoveWorld(world);
            }

            _accounts.Remove(_session.Profile.LoginId);
            _session = null;
        }

        // ---- 방 ----

        public async Task<IReadOnlyList<RoomSummary>> ListRoomsAsync(CancellationToken ct = default)
        {
            await Begin(ct);
            // 서버와 같이 다 찬 방은 빼고 준다.
            return _rooms.Where(r => r.Summary.CurrentPlayers < r.Summary.MaxPlayers).Select(r => r.Summary).ToList();
        }

        public async Task<CreateRoomResult> CreateRoomAsync(string name, string password, string address, int port, long? worldId = null, string onlineAddress = null, CancellationToken ct = default)
        {
            await Begin(ct);
            if (!_session.Profile.HasNickname)
            {
                throw Error(409, ApiErrorCodes.NicknameRequired);
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                throw Error(400, ApiErrorCodes.RoomNameInvalid);
            }

            var days = 0;
            if (worldId != null)
            {
                days = OwnedWorld(worldId.Value).Summary.DaysSurvived;
            }

            var room = new MockRoom
            {
                HostAccountId = _session.Profile.AccountId,
                Password = string.IsNullOrEmpty(password) ? null : password,
                Summary = new RoomSummary
                {
                    RoomId = NextId(), Name = name, HostNickname = _session.Profile.Nickname,
                    CurrentPlayers = 1, MaxPlayers = RoomLimits.MaxPlayers, DaysSurvived = days, Locked = !string.IsNullOrEmpty(password),
                },
            };
            _rooms.Add(room);
            return new CreateRoomResult { RoomId = room.Summary.RoomId, HeartbeatIntervalSeconds = 15 };
        }

        public async Task<JoinRoomResult> JoinRoomAsync(long roomId, string password = null, CancellationToken ct = default)
        {
            await Begin(ct);
            var room = FindRoom(roomId);
            if (room.Password != null && room.Password != password)
            {
                throw Error(403, ApiErrorCodes.RoomPasswordWrong);
            }

            if (room.Summary.CurrentPlayers >= room.Summary.MaxPlayers)
            {
                throw Error(409, ApiErrorCodes.RoomFull);
            }

            room.Summary.Joined = true;
            room.Summary.LastPlayedAt = DateTimeOffset.UtcNow;
            return new JoinRoomResult { Address = "127.0.0.1", Port = 7777, Seed = 12345, Ticket = MockTicketPrefix + _session.Profile.AccountId + ":" + _session.Profile.Nickname };
        }

        // 목업에서는 방장이 튕긴 상황을 만들 수 없어 늘 닫힌 방으로 답한다(바로 타이틀로 돌아감).
        public async Task<RoomReturn> ReturnToRoomAsync(long roomId, CancellationToken ct = default)
        {
            await Begin(ct);
            return new RoomReturn { State = RoomReturn.Closed, RoomId = roomId };
        }

        // 목업은 PC마다 따로라 방장 쪽 목업이 참가자 쪽 목업의 표를 모른다. 그래서 표 안에 계정 번호·닉네임을 그대로 담는다.
        private const string MockTicketPrefix = "mock:";

        public async Task<JoinTicketOwner> VerifyJoinTicketAsync(long roomId, string ticket, CancellationToken ct = default)
        {
            await Begin(ct);
            var parts = ticket != null && ticket.StartsWith(MockTicketPrefix, StringComparison.Ordinal)
                ? ticket.Substring(MockTicketPrefix.Length).Split(new[] { ':' }, 2)
                : null;
            if (parts == null || parts.Length != 2 || !long.TryParse(parts[0], out var accountId))
            {
                throw Error(400, ApiErrorCodes.RoomTicketInvalid);
            }

            return new JoinTicketOwner { AccountId = accountId, Nickname = parts[1] };
        }

        public async Task HeartbeatAsync(long roomId, int currentPlayers, int daysSurvived, bool started, CancellationToken ct = default)
        {
            await Begin(ct);
            var room = HostedRoom(roomId);
            room.Summary.CurrentPlayers = currentPlayers;
            room.Summary.DaysSurvived = daysSurvived;
            room.Summary.InProgress |= started;
        }

        public async Task CloseRoomAsync(long roomId, CancellationToken ct = default)
        {
            await Begin(ct);
            _rooms.Remove(HostedRoom(roomId));
        }

        // ---- 기획 수치표 ---- (목업에는 배포본이 없어 늘 빌드에 든 표를 쓴다)

        public Task<TablePackage> GetLatestTablesAsync(IReadOnlyList<string> structure, CancellationToken ct = default) =>
            Task.FromResult<TablePackage>(null);

        public Task<TablePackage> GetTablesAsync(long version, CancellationToken ct = default) =>
            Task.FromResult<TablePackage>(null);

        // ---- 월드 ----

        public async Task<IReadOnlyList<WorldSummary>> ListWorldsAsync(CancellationToken ct = default)
        {
            await Begin(ct);
            return _worlds.Values.Where(w => w.OwnerId == _session.Profile.AccountId).Select(w => w.Summary).ToList();
        }

        public async Task<WorldSummary> CreateWorldAsync(string name, CancellationToken ct = default)
        {
            await Begin(ct);
            if (string.IsNullOrWhiteSpace(name) || name.Length > 24)
            {
                throw Error(400, ApiErrorCodes.WorldNameInvalid);
            }

            if (_worlds.Values.Count(w => w.OwnerId == _session.Profile.AccountId) >= MaxWorlds)
            {
                throw Error(409, ApiErrorCodes.WorldLimitReached);
            }

            var world = new MockWorld
            {
                OwnerId = _session.Profile.AccountId,
                // 서버 기본값과 같은 고정 시드(본 게임 씬 Island.unity와 같은 섬).
                Summary = new WorldSummary { WorldId = NextId(), Name = name, Seed = 12345, CreatedAt = DateTimeOffset.UtcNow },
            };
            _worlds.Add(world.Summary.WorldId, world);
            return world.Summary;
        }

        public async Task DeleteWorldAsync(long worldId, CancellationToken ct = default)
        {
            await Begin(ct);
            RemoveWorld(OwnedWorld(worldId));
        }

        public async Task<SaveInfo> UploadSaveAsync(long worldId, SaveSlot slot, byte[] gzip, long saveIndex, int daysSurvived, int genVersion, bool escaped = false, CancellationToken ct = default)
        {
            await Begin(ct);
            var world = OwnedWorld(worldId);
            // 서버와 같은 검사: gzip 파일인지(앞 2바이트), 저장 번호가 latest보다 큰지
            if (gzip == null || gzip.Length < 2 || gzip[0] != 0x1f || gzip[1] != 0x8b || saveIndex <= 0 || daysSurvived < 0 || genVersion < 1)
            {
                throw Error(400, ApiErrorCodes.SaveInvalid);
            }

            if (world.Summary.Latest != null && saveIndex <= world.Summary.Latest.SaveIndex)
            {
                throw Error(409, ApiErrorCodes.SaveIndexStale);
            }

            var info = new SaveInfo
            {
                SaveIndex = saveIndex, SizeBytes = gzip.Length, Sha256 = Sha256Hex(gzip),
                DaysSurvived = daysSurvived, SavedAt = DateTimeOffset.UtcNow,
            };
            var copy = (byte[])gzip.Clone();
            world.LatestContent = copy;
            world.Summary.Latest = info;
            // 아침 저장은 최신 칸도 같이 바꾼다. (서버 규칙)
            if (slot == SaveSlot.Morning)
            {
                world.MorningContent = copy;
                world.Summary.Morning = info;
            }

            world.Summary.DaysSurvived = daysSurvived;
            world.Summary.GenVersion = genVersion;
            world.Summary.Escaped |= escaped;
            return info;
        }

        public async Task<SaveDownload> DownloadSaveAsync(long worldId, SaveSlot slot, CancellationToken ct = default)
        {
            await Begin(ct);
            var world = OwnedWorld(worldId);
            var info = slot == SaveSlot.Morning ? world.Summary.Morning : world.Summary.Latest;
            var content = slot == SaveSlot.Morning ? world.MorningContent : world.LatestContent;
            if (info == null)
            {
                throw Error(404, ApiErrorCodes.SaveNotFound);
            }

            return new SaveDownload { Info = info, Content = (byte[])content.Clone() };
        }

        // ---- 내부 ----

        private sealed class MockAccount
        {
            public AccountProfile Profile;
        }

        private sealed class MockRoom
        {
            public long HostAccountId;
            public string Password;
            public RoomSummary Summary;
        }

        private sealed class MockWorld
        {
            public long OwnerId;
            public WorldSummary Summary;
            public byte[] LatestContent;
            public byte[] MorningContent;
        }

        /// <summary>모든 요청의 앞부분: 지연, FailNext, 로그인 확인.</summary>
        private async Task Begin(CancellationToken ct, bool needsLogin = true)
        {
            if (DelayMilliseconds > 0)
            {
                await Task.Delay(DelayMilliseconds, ct);
            }

            ct.ThrowIfCancellationRequested();

            if (_failNextCode != null)
            {
                var code = _failNextCode;
                _failNextCode = null;
                if (ApiErrorCodes.IsSessionLost(code) && _session != null)
                {
                    _session = null;
                    SessionLost?.Invoke(code);
                }

                throw Error(code == ApiErrorCodes.NetworkError ? 0 : 400, code);
            }

            if (needsLogin && _session == null)
            {
                throw Error(401, ApiErrorCodes.Unauthorized);
            }
        }

        private MockAccount AddAccount(string loginId)
        {
            var account = new MockAccount { Profile = new AccountProfile { AccountId = NextId(), LoginId = loginId } };
            _accounts[loginId] = account;
            return account;
        }

        private string NicknameProblem(string nickname)
        {
            if (!NicknameRules.IsValid(nickname))
            {
                return ApiErrorCodes.NicknameInvalid;
            }

            var taken = _accounts.Values.Any(a => a != _session && a.Profile.Nickname == nickname)
                || _rooms.Any(r => r.HostAccountId == -1 && r.Summary.HostNickname == nickname);
            return taken ? ApiErrorCodes.NicknameTaken : null;
        }

        private MockRoom FindRoom(long roomId) =>
            _rooms.FirstOrDefault(r => r.Summary.RoomId == roomId) ?? throw Error(404, ApiErrorCodes.RoomNotFound);

        private MockRoom HostedRoom(long roomId)
        {
            var room = FindRoom(roomId);
            return room.HostAccountId == _session.Profile.AccountId ? room : throw Error(403, ApiErrorCodes.RoomNotHost);
        }

        private MockWorld OwnedWorld(long worldId) =>
            _worlds.TryGetValue(worldId, out var world) && world.OwnerId == _session.Profile.AccountId
                ? world
                : throw Error(404, ApiErrorCodes.WorldNotFound);

        private void RemoveWorld(MockWorld world) => _worlds.Remove(world.Summary.WorldId);

        private long NextId() => _nextId++;

        private static ApiException Error(int status, string code) => new ApiException(status, code, "[목업] " + code);

        private static string Sha256Hex(byte[] data)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }
    }
}
