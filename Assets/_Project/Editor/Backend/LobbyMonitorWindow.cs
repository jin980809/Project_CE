using System;
using System.Collections.Generic;
using System.Linq;
using ProjectCE.Core.Api;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor.Backend
{
    /// <summary>
    /// 로비 서버를 "다른 사람 눈으로" 보는 에디터 창. 메뉴: ProjectCE/Backend/Lobby Monitor
    ///
    /// - 방 목록: 게임과 다른 테스트 계정으로 로그인해서 방 목록을 몇 초마다 받는다.
    ///   에디터에서 방장으로 방을 열었을 때 목록에 떴는지, 하트비트가 끊겨 빠졌는지 확인한다.
    ///   게임과 같은 계정을 쓰면 게임 쪽 세션이 SESSION_REPLACED로 끊기므로 반드시 다른 계정을 쓴다.
    /// - 내 월드: 플레이 중 게임이 로그인한 계정의 월드와 저장 번호. 클라우드 저장이 올라갔는지 확인한다.
    ///
    /// 비밀번호는 디스크에 저장하지 않는다. (SessionState = 에디터를 끄면 사라지는 메모리. 플레이 진입 때 재로그인용)
    /// </summary>
    public sealed class LobbyMonitorWindow : EditorWindow
    {
        private const string LoginIdKey = "ProjectCE.LobbyMonitor.LoginId";
        private const string PasswordKey = "ProjectCE.LobbyMonitor.Password";
        private static readonly string[] Tabs = { "방 목록", "내 월드 (플레이 중)" };

        private ILobbyApi _monitorApi;
        private string _loginId = "";
        private string _password = "";
        private int _tab;
        private bool _autoRefresh = true;
        private float _intervalSeconds = 3f;
        private double _nextRefreshAt;
        private bool _busy;

        private IReadOnlyList<RoomSummary> _rooms;
        private IReadOnlyList<WorldSummary> _worlds;
        private readonly List<string> _vanishedRooms = new List<string>();
        private string _status = "";
        private bool _statusIsError;
        private DateTime? _lastRefresh;
        private Vector2 _scroll;

        [MenuItem("ProjectCE/Backend/Lobby Monitor")]
        private static void Open() => GetWindow<LobbyMonitorWindow>("로비 모니터");

        private void OnEnable()
        {
            _loginId = EditorPrefs.GetString(LoginIdKey, "");
            _password = SessionState.GetString(PasswordKey, "");
            _monitorApi = LobbyApi.CreateSeparate();
            EditorApplication.update += Tick;
        }

        private void OnDisable() => EditorApplication.update -= Tick;

        private void Tick()
        {
            if (_autoRefresh && !_busy && EditorApplication.timeSinceStartup >= _nextRefreshAt)
            {
                Refresh();
            }
        }

        // ---- 갱신 ----

        private async void Refresh()
        {
            _busy = true;
            try
            {
                if (_tab == 0)
                {
                    await RefreshRooms();
                }
                else
                {
                    await RefreshWorlds();
                }

                _lastRefresh = DateTime.Now;
            }
            catch (ApiException e)
            {
                SetStatus($"{e.Code}: {e.Message}", true);
                // 로그인이 틀렸거나 세션이 뺏기면 계속 시도해 봐야 같은 실패라 자동 갱신을 멈춘다. (로그인 횟수 제한에도 걸림)
                var loginFailed = _tab == 0 && _monitorApi != null && !_monitorApi.IsLoggedIn;
                if (loginFailed || ApiErrorCodes.IsSessionLost(e.Code))
                {
                    _autoRefresh = false;
                    if (e.Code == ApiErrorCodes.SessionReplaced)
                    {
                        SetStatus("세션이 끊겼습니다 (SESSION_REPLACED). 게임과 같은 계정으로 로그인했는지 확인하세요.", true);
                    }
                }
            }
            catch (Exception e)
            {
                SetStatus(e.Message, true);
                Debug.LogException(e);
            }
            finally
            {
                // 요청 중에 창을 닫았으면 여기서 멈춘다.
                if (this != null)
                {
                    _busy = false;
                    _nextRefreshAt = EditorApplication.timeSinceStartup + _intervalSeconds;
                    Repaint();
                }
            }
        }

        private async System.Threading.Tasks.Task RefreshRooms()
        {
            ILobbyApi api;
            if (_monitorApi != null)
            {
                if (!_monitorApi.IsLoggedIn)
                {
                    if (string.IsNullOrEmpty(_loginId) || string.IsNullOrEmpty(_password))
                    {
                        _autoRefresh = false;
                        SetStatus("테스트 계정으로 로그인하세요. (게임과 다른 계정)", false);
                        return;
                    }

                    await _monitorApi.LoginAsync(_loginId, _password);
                }

                api = _monitorApi;
            }
            else if (Application.isPlaying && LobbyApi.IsMock && LobbyApi.Current.IsLoggedIn)
            {
                // 목업은 게임 안 메모리에만 있으므로 게임이 쓰는 목업을 그대로 읽는다.
                api = LobbyApi.Current;
            }
            else
            {
                SetStatus("목업 모드입니다. 플레이 중 게임에서 로그인하면 목업 방 목록을 보여 줍니다.", false);
                return;
            }

            var rooms = await api.ListRoomsAsync();
            if (this == null)
            {
                return;
            }

            // 지난번엔 있었는데 이번에 없는 방 = 닫혔거나 하트비트가 끊긴 방
            if (_rooms != null)
            {
                var now = new HashSet<long>(rooms.Select(r => r.RoomId));
                foreach (var gone in _rooms.Where(r => !now.Contains(r.RoomId)))
                {
                    _vanishedRooms.Insert(0, $"{DateTime.Now:HH:mm:ss}  {gone.Name} (#{gone.RoomId})");
                }

                if (_vanishedRooms.Count > 5)
                {
                    _vanishedRooms.RemoveRange(5, _vanishedRooms.Count - 5);
                }
            }

            _rooms = rooms;
            SetStatus($"방 {rooms.Count}개", false);
        }

        private async System.Threading.Tasks.Task RefreshWorlds()
        {
            if (!Application.isPlaying || !LobbyApi.Current.IsLoggedIn)
            {
                SetStatus("플레이 중 게임에서 로그인하면 그 계정의 월드를 보여 줍니다.", false);
                return;
            }

            var worlds = await LobbyApi.Current.ListWorldsAsync();
            if (this == null)
            {
                return;
            }

            _worlds = worlds;
            SetStatus($"월드 {worlds.Count}개 ({LobbyApi.Current.Me?.LoginId})", false);
        }

        private void SetStatus(string text, bool isError)
        {
            _status = text;
            _statusIsError = isError;
        }

        // ---- 화면 ----

        private void OnGUI()
        {
            EditorGUILayout.LabelField("연결", _monitorApi != null ? "로비 서버 (Config/client.secret.json)" : "목업 (설정 파일 없음 또는 useMock)");
            DrawLogin();
            DrawRefreshBar();

            var tab = GUILayout.Toolbar(_tab, Tabs);
            if (tab != _tab)
            {
                _tab = tab;
                _nextRefreshAt = 0;
            }

            if (!string.IsNullOrEmpty(_status))
            {
                EditorGUILayout.HelpBox(_status, _statusIsError ? MessageType.Error : MessageType.Info);
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            if (_tab == 0)
            {
                DrawRooms();
            }
            else
            {
                DrawWorlds();
            }

            EditorGUILayout.EndScrollView();
        }

        private void DrawLogin()
        {
            if (_monitorApi == null)
            {
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (_monitorApi.IsLoggedIn)
                {
                    EditorGUILayout.LabelField("테스트 계정", _monitorApi.Me?.LoginId);
                    if (GUILayout.Button("로그아웃", GUILayout.Width(70)))
                    {
                        _ = _monitorApi.LogoutAsync();
                        SessionState.EraseString(PasswordKey);
                        _password = "";
                        _rooms = null;
                    }

                    return;
                }

                _loginId = EditorGUILayout.TextField("테스트 계정", _loginId);
                _password = EditorGUILayout.PasswordField(_password, GUILayout.Width(120));
                if (GUILayout.Button("로그인", GUILayout.Width(60)))
                {
                    EditorPrefs.SetString(LoginIdKey, _loginId);
                    SessionState.SetString(PasswordKey, _password);
                    _autoRefresh = true;
                    _nextRefreshAt = 0;
                }
            }
        }

        private void DrawRefreshBar()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                _autoRefresh = EditorGUILayout.ToggleLeft("자동 갱신", _autoRefresh, GUILayout.Width(80));
                _intervalSeconds = EditorGUILayout.Slider(_intervalSeconds, 2f, 30f);
                using (new EditorGUI.DisabledScope(_busy))
                {
                    if (GUILayout.Button(_busy ? "받는 중…" : "새로고침", GUILayout.Width(70)))
                    {
                        _nextRefreshAt = 0;
                        if (!_autoRefresh)
                        {
                            Refresh();
                        }
                    }
                }
            }

            EditorGUILayout.LabelField("마지막 갱신", _lastRefresh?.ToString("HH:mm:ss") ?? "-");
        }

        private void DrawRooms()
        {
            if (_rooms == null)
            {
                return;
            }

            var myNickname = Application.isPlaying && LobbyApi.Current.IsLoggedIn ? LobbyApi.Current.Me?.Nickname : null;
            Header("#", 50, "방 이름", 0, "방장", 110, "인원", 45, "일차", 40, "잠금", 35, "상태", 55);
            foreach (var room in _rooms)
            {
                var mine = myNickname != null && room.HostNickname == myNickname;
                using (new EditorGUILayout.HorizontalScope(mine ? EditorStyles.helpBox : GUIStyle.none))
                {
                    GUILayout.Label(room.RoomId.ToString(), GUILayout.Width(50));
                    GUILayout.Label(mine ? room.Name + "  ◀ 내 방" : room.Name, mine ? EditorStyles.boldLabel : EditorStyles.label);
                    GUILayout.Label(room.HostNickname, GUILayout.Width(110));
                    GUILayout.Label($"{room.CurrentPlayers}/{room.MaxPlayers}", GUILayout.Width(45));
                    GUILayout.Label(room.DaysSurvived.ToString(), GUILayout.Width(40));
                    GUILayout.Label(room.Locked ? "잠김" : "", GUILayout.Width(35));
                    GUILayout.Label(room.InProgress ? "진행 중" : "대기 중", GUILayout.Width(55));
                }
            }

            if (_vanishedRooms.Count > 0)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("목록에서 빠진 방 (닫힘, 하트비트 끊김 또는 인원 다 참)", EditorStyles.boldLabel);
                foreach (var line in _vanishedRooms)
                {
                    EditorGUILayout.LabelField(line);
                }
            }
        }

        private void DrawWorlds()
        {
            if (_worlds == null)
            {
                return;
            }

            Header("#", 50, "월드 이름", 0, "일차", 40, "latest", 130, "morning", 130);
            foreach (var world in _worlds)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(world.WorldId.ToString(), GUILayout.Width(50));
                    GUILayout.Label(world.Name);
                    GUILayout.Label(world.DaysSurvived.ToString(), GUILayout.Width(40));
                    GUILayout.Label(Describe(world.Latest), GUILayout.Width(130));
                    GUILayout.Label(Describe(world.Morning), GUILayout.Width(130));
                }
            }
        }

        // 저장 칸 한 줄 요약: 저장 번호, 크기, 올린 시각
        private static string Describe(SaveInfo save) =>
            save == null ? "없음" : $"#{save.SaveIndex}  {save.SizeBytes / 1024f:0.#}KB  {save.SavedAt.ToLocalTime():HH:mm:ss}";

        // (제목, 너비) 쌍. 너비 0은 남는 공간을 채운다.
        private static void Header(params object[] columns)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                for (var i = 0; i < columns.Length; i += 2)
                {
                    var width = (int)columns[i + 1];
                    if (width > 0)
                    {
                        GUILayout.Label((string)columns[i], EditorStyles.miniBoldLabel, GUILayout.Width(width));
                    }
                    else
                    {
                        GUILayout.Label((string)columns[i], EditorStyles.miniBoldLabel);
                    }
                }
            }
        }
    }
}
