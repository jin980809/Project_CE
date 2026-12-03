using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace ProjectCE.Sandbox.Backend.TempLobby
{
    /// <summary>
    /// [임시] 로비 API 호출. 로그인·닉네임·방 API만 감싼다. 정식 클라이언트 코드는 Core로 다시 만든다.
    ///
    /// UnityWebRequest 대신 HttpClient를 쓰는 이유:
    /// 프로젝트 설정의 "Allow downloads over HTTP"가 꺼져 있어서 UnityWebRequest로는 http:// 주소를 부를 수 없다.
    /// 그 설정(ProjectSettings)은 팀 합의 없이 바꾸지 않기로 했으므로, 설정의 영향을 받지 않는 HttpClient를 쓴다.
    /// 정식 버전에서는 서버에 HTTPS를 붙이거나 팀 합의로 설정을 바꾼다.
    /// </summary>
    public sealed class TempApiClient
    {
        // 실패 응답 { code, message }를 담는 예외. UI는 Code로 분기한다.
        public sealed class ApiError : Exception
        {
            public readonly int Status;
            public readonly string Code;

            public ApiError(int status, string code, string message) : base(message)
            {
                Status = status;
                Code = code;
            }
        }

        // ---- 요청·응답 형식 (서버 JSON 이름과 같게 camelCase 필드) ----
        // JsonUtility는 null 문자열을 ""로 읽는다. 그래서 "값 없음"은 string.IsNullOrEmpty로 확인한다.

        [Serializable] private class LoginBody { public string loginId; public string password; }
        [Serializable] private class NicknameBody { public string nickname; }
        [Serializable] private class CreateRoomBody { public string name; public string password; public string address; public int port; }
        [Serializable] private class JoinBody { public string password; }
        [Serializable] private class HeartbeatBody { public int currentPlayers; public int daysSurvived; }
        [Serializable] private class ErrorBody { public string code; public string message; }
        [Serializable] private class RoomListWrapper { public RoomSummary[] items; }

        [Serializable] public class RegisterResponse { public long accountId; public string recoveryCode; }
        [Serializable] public class AccountProfile { public long accountId; public string loginId; public string nickname; }
        [Serializable] public class LoginResponse { public string token; public string expiresAt; public AccountProfile account; }
        [Serializable] public class NicknameCheckResponse { public string nickname; public bool available; public string reason; }
        [Serializable] public class CreateRoomResponse { public long roomId; public int heartbeatIntervalSeconds; }
        [Serializable] public class JoinRoomResponse { public string address; public int port; }

        [Serializable]
        public class RoomSummary
        {
            public long roomId;
            public string name;
            public string hostNickname;
            public int currentPlayers;
            public int maxPlayers;
            public int daysSurvived;
            public bool locked;
            public bool joined;
            public string lastPlayedAt;
        }

        // HttpClient는 하나를 계속 쓴다. (요청마다 만들면 연결이 쌓인다)
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

        private readonly string _baseUrl;

        /// <summary>로그인하면 채워진다. 이후 요청의 Authorization: Bearer 헤더에 들어간다.</summary>
        public string Token { get; private set; }

        public TempApiClient(string baseUrl)
        {
            _baseUrl = baseUrl.TrimEnd('/');
        }

        // ---- 계정 ----

        public Task<RegisterResponse> Register(string loginId, string password) =>
            Send<RegisterResponse>(HttpMethod.Post, "/api/v1/auth/register", new LoginBody { loginId = loginId, password = password });

        public async Task<LoginResponse> Login(string loginId, string password)
        {
            var result = await Send<LoginResponse>(HttpMethod.Post, "/api/v1/auth/login", new LoginBody { loginId = loginId, password = password });
            Token = result.token;
            return result;
        }

        public Task<NicknameCheckResponse> CheckNickname(string nickname) =>
            Send<NicknameCheckResponse>(HttpMethod.Get, "/api/v1/me/nickname/check?nickname=" + Uri.EscapeDataString(nickname ?? ""), null);

        public Task<AccountProfile> SetNickname(string nickname) =>
            Send<AccountProfile>(HttpMethod.Put, "/api/v1/me/nickname", new NicknameBody { nickname = nickname });

        // ---- 방 ----

        public async Task<RoomSummary[]> ListRooms()
        {
            // JsonUtility는 맨 바깥이 배열인 JSON을 못 읽어서 { "items": [...] }로 감싼다.
            var json = await SendRaw(HttpMethod.Get, "/api/v1/rooms", null);
            return JsonUtility.FromJson<RoomListWrapper>("{\"items\":" + json + "}").items ?? Array.Empty<RoomSummary>();
        }

        public Task<CreateRoomResponse> CreateRoom(string name, string password, string address, int port) =>
            Send<CreateRoomResponse>(HttpMethod.Post, "/api/v1/rooms",
                new CreateRoomBody { name = name, password = password, address = address, port = port });

        public Task<JoinRoomResponse> JoinRoom(long roomId, string password) =>
            Send<JoinRoomResponse>(HttpMethod.Post, $"/api/v1/rooms/{roomId}/join", new JoinBody { password = password });

        public Task Heartbeat(long roomId, int currentPlayers, int daysSurvived) =>
            SendRaw(HttpMethod.Post, $"/api/v1/rooms/{roomId}/heartbeat",
                new HeartbeatBody { currentPlayers = currentPlayers, daysSurvived = daysSurvived });

        public Task CloseRoom(long roomId) => SendRaw(HttpMethod.Post, $"/api/v1/rooms/{roomId}/close", null);

        // ---- 공통 ----

        private async Task<T> Send<T>(HttpMethod method, string path, object body)
        {
            var json = await SendRaw(method, path, body);
            return JsonUtility.FromJson<T>(json);
        }

        private async Task<string> SendRaw(HttpMethod method, string path, object body)
        {
            using var request = new HttpRequestMessage(method, _baseUrl + path);
            if (!string.IsNullOrEmpty(Token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
            }

            if (body != null)
            {
                request.Content = new StringContent(JsonUtility.ToJson(body), Encoding.UTF8, "application/json");
            }

            HttpResponseMessage response;
            try
            {
                response = await Http.SendAsync(request);
            }
            catch (Exception e)
            {
                // 서버가 꺼져 있거나 주소가 틀렸을 때
                throw new ApiError(0, "NETWORK_ERROR", "서버에 연결할 수 없습니다: " + e.Message);
            }

            using (response)
            {
                var text = response.Content == null ? "" : await response.Content.ReadAsStringAsync();
                if (response.IsSuccessStatusCode)
                {
                    return text;
                }

                var error = string.IsNullOrEmpty(text) ? null : JsonUtility.FromJson<ErrorBody>(text);
                throw new ApiError((int)response.StatusCode, error?.code ?? "HTTP_" + (int)response.StatusCode, error?.message ?? text);
            }
        }
    }
}
