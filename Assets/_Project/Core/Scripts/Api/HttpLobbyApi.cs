using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using UnityEngine;
using UnityEngine.Networking;

namespace ProjectCE.Core.Api
{
    /// <summary>
    /// 진짜 로비 서버(ASP.NET, EC2)로 요청을 보내는 구현. 직접 만들지 말고 <see cref="LobbyApi.Current"/>를 쓴다.
    ///
    /// JSON은 JsonUtility 대신 Newtonsoft를 쓴다. JsonUtility는 null을 빈 객체로 읽고, 맨 바깥 배열과 long? 같은 값을 못 읽는다.
    /// </summary>
    public sealed class HttpLobbyApi : ILobbyApi
    {
        // 서버(ASP.NET)는 camelCase JSON을 주고받는다.
        private static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            DateParseHandling = DateParseHandling.DateTimeOffset,
            NullValueHandling = NullValueHandling.Include,
        };

        private const int DefaultTimeoutSeconds = 10;
        // 저장본은 최대 50MB라 느린 회선에서도 끝나도록 넉넉히 둔다.
        private const int SaveTimeoutSeconds = 120;

        private readonly string _baseUrl;
        private string _token;

        public bool IsLoggedIn => _token != null;
        public AccountProfile Me { get; private set; }
        public event Action<string> SessionLost;

        public HttpLobbyApi(string baseUrl)
        {
            _baseUrl = baseUrl.TrimEnd('/');
        }

        // ---- 계정 ----

        public Task<RegisterResult> RegisterAsync(string loginId, string password, CancellationToken ct = default) =>
            SendJsonAsync<RegisterResult>("POST", "/api/v1/auth/register", new { loginId, password }, ct);

        public async Task<LoginResult> LoginAsync(string loginId, string password, CancellationToken ct = default)
        {
            var result = await SendJsonAsync<LoginResult>("POST", "/api/v1/auth/login", new { loginId, password }, ct);
            _token = result.Token;
            Me = result.Account;
            return result;
        }

        public async Task ResumeAsync(string token, CancellationToken ct = default)
        {
            _token = token;
            try
            {
                try
                {
                    Me = await SendJsonAsync<AccountProfile>("POST", "/api/v1/me/extend", null, ct);
                }
                catch (ApiException e) when (e.Status == 404)
                {
                    // 만료 늘리기가 없는 예전 서버: 로그인만 이어서 쓴다.
                    await GetMeAsync(ct);
                }
            }
            catch
            {
                ClearSession();
                throw;
            }
        }

        public async Task<string> ResetPasswordAsync(string loginId, string recoveryCode, string newPassword, CancellationToken ct = default)
        {
            var result = await SendJsonAsync<RecoveryCodeBody>("POST", "/api/v1/auth/reset-password", new { loginId, recoveryCode, newPassword }, ct);
            return result.RecoveryCode;
        }

        public async Task<AccountProfile> GetMeAsync(CancellationToken ct = default) =>
            Me = await SendJsonAsync<AccountProfile>("GET", "/api/v1/me", null, ct);

        public Task<NicknameCheckResult> CheckNicknameAsync(string nickname, CancellationToken ct = default) =>
            SendJsonAsync<NicknameCheckResult>("GET", "/api/v1/me/nickname/check?nickname=" + Uri.EscapeDataString(nickname ?? ""), null, ct);

        public async Task<AccountProfile> SetNicknameAsync(string nickname, CancellationToken ct = default) =>
            Me = await SendJsonAsync<AccountProfile>("PUT", "/api/v1/me/nickname", new { nickname }, ct);

        public async Task<AccountProfile> SetAppearanceAsync(object appearance, CancellationToken ct = default) =>
            Me = await SendJsonAsync<AccountProfile>("PUT", "/api/v1/me/appearance", new { appearance }, ct);

        public async Task LogoutAsync(CancellationToken ct = default)
        {
            try
            {
                await SendAsync("POST", "/api/v1/me/logout", null, null, null, DefaultTimeoutSeconds, ct);
            }
            finally
            {
                // 서버가 꺼져 있어도 이 PC에서는 로그아웃된 상태로 만든다. (서버 세션은 시간이 지나면 만료됨)
                ClearSession();
            }
        }

        public async Task DeleteAccountAsync(string password, CancellationToken ct = default)
        {
            await SendJsonAsync<object>("POST", "/api/v1/me/delete", new { password }, ct);
            ClearSession();
        }

        // ---- 방 ----

        public async Task<IReadOnlyList<RoomSummary>> ListRoomsAsync(CancellationToken ct = default) =>
            await SendJsonAsync<List<RoomSummary>>("GET", "/api/v1/rooms", null, ct);

        public Task<CreateRoomResult> CreateRoomAsync(string name, string password, string address, int port, long? worldId = null, string onlineAddress = null, CancellationToken ct = default) =>
            SendJsonAsync<CreateRoomResult>("POST", "/api/v1/rooms", new { name, password, address, port, worldId, onlineAddress }, ct);

        public Task<JoinRoomResult> JoinRoomAsync(long roomId, string password = null, CancellationToken ct = default) =>
            SendJsonAsync<JoinRoomResult>("POST", $"/api/v1/rooms/{roomId}/join", new { password }, ct);

        public Task<RoomReturn> ReturnToRoomAsync(long roomId, CancellationToken ct = default) =>
            SendJsonAsync<RoomReturn>("POST", $"/api/v1/rooms/{roomId}/return", null, ct);

        public Task<JoinTicketOwner> VerifyJoinTicketAsync(long roomId, string ticket, CancellationToken ct = default) =>
            SendJsonAsync<JoinTicketOwner>("POST", $"/api/v1/rooms/{roomId}/tickets/verify", new { ticket }, ct);

        public Task HeartbeatAsync(long roomId, int currentPlayers, int daysSurvived, bool started, CancellationToken ct = default) =>
            SendJsonAsync<object>("POST", $"/api/v1/rooms/{roomId}/heartbeat", new { currentPlayers, daysSurvived, started }, ct);

        public Task CloseRoomAsync(long roomId, CancellationToken ct = default) =>
            SendAsync("POST", $"/api/v1/rooms/{roomId}/close", null, null, null, DefaultTimeoutSeconds, ct);

        // ---- 월드 ----

        public async Task<IReadOnlyList<WorldSummary>> ListWorldsAsync(CancellationToken ct = default) =>
            await SendJsonAsync<List<WorldSummary>>("GET", "/api/v1/worlds", null, ct);

        public Task<WorldSummary> CreateWorldAsync(string name, CancellationToken ct = default) =>
            SendJsonAsync<WorldSummary>("POST", "/api/v1/worlds", new { name }, ct);

        public Task DeleteWorldAsync(long worldId, CancellationToken ct = default) =>
            SendAsync("DELETE", $"/api/v1/worlds/{worldId}", null, null, null, DefaultTimeoutSeconds, ct);

        public async Task<SaveInfo> UploadSaveAsync(long worldId, SaveSlot slot, byte[] gzip, long saveIndex, int daysSurvived, int genVersion, bool escaped = false, CancellationToken ct = default)
        {
            if (gzip == null || gzip.Length == 0)
            {
                throw new ArgumentException("저장 파일이 비어 있습니다.", nameof(gzip));
            }

            var headers = new Dictionary<string, string>
            {
                ["X-Save-Index"] = saveIndex.ToString(CultureInfo.InvariantCulture),
                ["X-Days-Survived"] = daysSurvived.ToString(CultureInfo.InvariantCulture),
                ["X-Gen-Version"] = genVersion.ToString(CultureInfo.InvariantCulture),
            };
            if (escaped) headers["X-Escaped"] = "true";
            var response = await SendAsync("PUT", SavePath(worldId, slot), gzip, "application/gzip", headers, SaveTimeoutSeconds, ct);
            return Parse<SaveInfo>(response.Body);
        }

        public async Task<SaveDownload> DownloadSaveAsync(long worldId, SaveSlot slot, CancellationToken ct = default)
        {
            var response = await SendAsync("GET", SavePath(worldId, slot), null, null, null, SaveTimeoutSeconds, ct);
            // 파일 정보는 응답 본문이 아니라 헤더로 온다. (본문은 gzip 파일 그대로)
            return new SaveDownload
            {
                Content = response.Body,
                Info = new SaveInfo
                {
                    SaveIndex = long.Parse(response.Header("X-Save-Index") ?? "0", CultureInfo.InvariantCulture),
                    DaysSurvived = int.Parse(response.Header("X-Days-Survived") ?? "0", CultureInfo.InvariantCulture),
                    Sha256 = response.Header("X-Save-Sha256"),
                    SizeBytes = response.Body.Length,
                    SavedAt = DateTimeOffset.UtcNow,
                },
            };
        }

        private static string SavePath(long worldId, SaveSlot slot) =>
            $"/api/v1/worlds/{worldId}/saves/{(slot == SaveSlot.Morning ? "morning" : "latest")}";

        // ---- 기획 수치표 ----

        public async Task<TablePackage> GetLatestTablesAsync(IReadOnlyList<string> structure, CancellationToken ct = default)
        {
            var body = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new { structure }, Json));
            return ReadTables(await SendAsync("POST", "/api/v1/tables/current", body, "application/json", null, DefaultTimeoutSeconds, ct));
        }

        public async Task<TablePackage> GetTablesAsync(long version, CancellationToken ct = default) =>
            ReadTables(await SendAsync("GET", $"/api/v1/tables/versions/{version}", null, null, null, DefaultTimeoutSeconds, ct));

        // 204(이 빌드에 맞는 배포본 없음)면 본문이 비어 있다.
        private static TablePackage ReadTables(Response response) =>
            response.Body.Length == 0 ? null : TablePackage.Parse(Encoding.UTF8.GetString(response.Body));

        // ---- 공통 ----

        private sealed class RecoveryCodeBody
        {
            public string RecoveryCode { get; set; }
        }

        private sealed class ErrorBody
        {
            public string Code { get; set; }
            public string Message { get; set; }
        }

        private readonly struct Response
        {
            public readonly byte[] Body;
            private readonly Dictionary<string, string> _headers;

            public Response(byte[] body, Dictionary<string, string> headers)
            {
                Body = body ?? Array.Empty<byte>();
                _headers = headers;
            }

            public string Header(string name) => _headers != null && _headers.TryGetValue(name, out var v) ? v : null;
        }

        private async Task<T> SendJsonAsync<T>(string method, string path, object body, CancellationToken ct)
        {
            var bytes = body == null ? null : Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(body, Json));
            var response = await SendAsync(method, path, bytes, "application/json", null, DefaultTimeoutSeconds, ct);
            return Parse<T>(response.Body);
        }

        private static T Parse<T>(byte[] body)
        {
            if (body.Length == 0)
            {
                return default;
            }

            try
            {
                return JsonConvert.DeserializeObject<T>(Encoding.UTF8.GetString(body), Json);
            }
            catch (JsonException e)
            {
                throw new ApiException(0, ApiErrorCodes.BadResponse, "서버 응답을 읽지 못했습니다: " + e.Message);
            }
        }

        private async Task<Response> SendAsync(
            string method, string path, byte[] body, string contentType,
            Dictionary<string, string> headers, int timeoutSeconds, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();

            using var request = new UnityWebRequest(_baseUrl + path, method)
            {
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = timeoutSeconds,
            };
            if (body != null)
            {
                request.uploadHandler = new UploadHandlerRaw(body) { contentType = contentType };
                request.SetRequestHeader("Content-Type", contentType);
            }

            var sentToken = _token;
            if (sentToken != null)
            {
                request.SetRequestHeader("Authorization", "Bearer " + sentToken);
            }

            if (headers != null)
            {
                foreach (var pair in headers)
                {
                    request.SetRequestHeader(pair.Key, pair.Value);
                }
            }

            using (ct.Register(request.Abort))
            {
                await WaitAsync(request.SendWebRequest());
            }

            ct.ThrowIfCancellationRequested();

            if (request.result == UnityWebRequest.Result.ConnectionError)
            {
                throw new ApiException(0, ApiErrorCodes.NetworkError, $"서버에 연결할 수 없습니다: {request.error} ({method} {path})");
            }

            var status = (int)request.responseCode;
            var data = request.downloadHandler.data ?? Array.Empty<byte>();
            if (status >= 200 && status < 300)
            {
                // 헤더 이름 대소문자는 서버·플랫폼마다 달라서 대소문자 무시로 담는다.
                var responseHeaders = request.GetResponseHeaders();
                return new Response(data, responseHeaders == null
                    ? null
                    : new Dictionary<string, string>(responseHeaders, StringComparer.OrdinalIgnoreCase));
            }

            ErrorBody error = null;
            try
            {
                error = data.Length == 0 ? null : JsonConvert.DeserializeObject<ErrorBody>(Encoding.UTF8.GetString(data), Json);
            }
            catch (JsonException)
            {
                // 서버 앞단(프록시 등)이 JSON이 아닌 오류 페이지를 줄 때. 아래에서 HTTP 코드로 대신한다.
            }

            var code = error?.Code ?? "HTTP_" + status;
            if (sentToken != null && ApiErrorCodes.IsSessionLost(code) && sentToken == _token)
            {
                ClearSession();
                SessionLost?.Invoke(code);
            }

            throw new ApiException(status, code, $"{error?.Message ?? request.error} ({method} {path})");
        }

        private void ClearSession()
        {
            _token = null;
            Me = null;
        }

        // UnityWebRequest를 await 하기 위한 다리. completed는 메인 스레드에서 불린다.
        private static Task WaitAsync(AsyncOperation operation)
        {
            if (operation.isDone)
            {
                return Task.CompletedTask;
            }

            var done = new TaskCompletionSource<bool>();
            operation.completed += _ => done.TrySetResult(true);
            return done.Task;
        }
    }
}
