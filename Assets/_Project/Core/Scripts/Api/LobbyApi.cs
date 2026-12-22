using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace ProjectCE.Core.Api
{
    /// <summary>
    /// 로비 API를 얻는 곳. 게임 코드는 <c>LobbyApi.Current.LoginAsync(...)</c>처럼 여기서만 꺼내 쓴다.
    ///
    /// 진짜 서버를 쓸지 목업을 쓸지는 프로젝트 폴더(빌드에서는 실행 파일 옆)의 <c>Config/client.secret.json</c>로 정한다.
    /// <code>{ "apiBaseUrl": "http://서버주소:5000", "useMock": false }</code>
    /// 파일이 없거나 주소가 비어 있으면 목업으로 돈다. 그래서 설정 없이도 UI 작업을 할 수 있다.
    /// 서버 주소는 공개 저장소에 올리면 안 되므로 코드나 Assets 안에 적지 않는다. (*.secret.json은 git 제외)
    /// </summary>
    public static class LobbyApi
    {
        private const string ConfigFileName = "client.secret.json";

        private static ILobbyApi _current;

        /// <summary>지금 쓰는 API. 처음 부를 때 설정 파일을 읽어 정한다.</summary>
        public static ILobbyApi Current => _current ??= Create();

        /// <summary>목업으로 돌고 있는지. (화면 구석에 "MOCK" 표시 등에 쓴다)</summary>
        public static bool IsMock => Current is MockLobbyApi;

        /// <summary>
        /// 빌드인데 서버 설정 파일이 없거나 못 읽었는지. 목업은 아무 비밀번호나 받아 주므로, 나눠 준 빌드에서 진짜 로그인처럼 보이지 않게
        /// 아웃게임이 이 값이면 로그인을 막는다. 일부러 목업으로 돌리려면 파일에 useMock = true를 적는다. (에디터는 막지 않음)
        /// </summary>
        public static bool ServerConfigMissing => IsMock && _configMissing;

        private static bool _configMissing;

        /// <summary>테스트나 디버그 화면에서 구현을 직접 바꿀 때. null을 넣으면 다음 Current에서 설정을 다시 읽는다.</summary>
        public static void Use(ILobbyApi api) => _current = api;

        // 플레이 모드 진입 시 도메인 리로드를 끈 설정에서도 이전 플레이의 로그인 상태가 남지 않게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            _current = null;
            _configMissing = false;
        }

        /// <summary>
        /// Current와 별개로 진짜 서버에 붙는 인스턴스를 하나 더 만든다. 두 번째 계정으로 확인할 때 쓴다. (에디터의 로비 모니터 등)
        /// 같은 계정으로 로그인하면 Current 쪽 세션이 SESSION_REPLACED로 끊기므로 다른 계정을 쓴다.
        /// 설정이 목업이면 null. (목업은 메모리 안에만 있어서 별도 인스턴스로는 같은 방 목록을 볼 수 없다)
        /// </summary>
        public static ILobbyApi CreateSeparate()
        {
            var config = ReadConfig(out _);
            return config == null || config.UseMock || string.IsNullOrWhiteSpace(config.ApiBaseUrl)
                ? null
                : new HttpLobbyApi(config.ApiBaseUrl);
        }

        private static ILobbyApi Create()
        {
            var config = ReadConfig(out var path);
            if (config == null || config.UseMock || string.IsNullOrWhiteSpace(config.ApiBaseUrl))
            {
                var reason = config == null ? $"{path} 없음" : config.UseMock ? "useMock = true" : "apiBaseUrl 비어 있음";
                _configMissing = !Application.isEditor && (config == null || !config.UseMock);
                Debug.Log($"[LobbyApi] 목업 모드로 실행합니다. ({reason})");
                return new MockLobbyApi();
            }

            Debug.Log("[LobbyApi] 로비 서버에 연결합니다.");
            return new HttpLobbyApi(config.ApiBaseUrl);
        }

        private static Config ReadConfig(out string path)
        {
            // 에디터: Assets의 부모 = 프로젝트 폴더 / 빌드: <게임>_Data의 부모 = 실행 파일 폴더
            path = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Config", ConfigFileName);
            if (!File.Exists(path))
            {
                return null;
            }

            try
            {
                return JsonConvert.DeserializeObject<Config>(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LobbyApi] {path}를 읽지 못했습니다: {e.Message}");
                return null;
            }
        }

        private sealed class Config
        {
            public string ApiBaseUrl { get; set; }
            public bool UseMock { get; set; }
        }
    }
}
