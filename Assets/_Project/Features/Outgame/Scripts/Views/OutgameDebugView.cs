using System.Collections.Generic;
using ProjectCE.Core.Api;
using UnityEngine;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// [개발용 화면] 아웃게임 흐름이 도는지 확인하는 화면 (IMGUI). 진짜 화면은 OutgameView(uGUI, Outgame/UI)이고,
    /// 이건 그 위에 F1로 켜서 계정·주소·하트비트 같은 속사정을 볼 때 쓴다.
    ///
    /// 진짜 화면을 만들 때도 같은 방식으로 한다:
    /// - 그릴 내용은 <see cref="OutgameFlow"/>와 각 Step의 값만 읽는다. (Current, Busy, ErrorCode, Join.Rooms, Room.Members 등)
    /// - 버튼은 <c>_flow.Run(() => _flow.Login.LoginAsync(id, pw))</c>처럼 Step 메서드를 부르기만 한다.
    /// - 단계 순서나 서버 호출을 화면 코드에 넣지 않는다.
    /// </summary>
    [RequireComponent(typeof(OutgameFlow))]
    public sealed class OutgameDebugView : MonoBehaviour
    {
        [Tooltip("처음부터 보일지. 진짜 화면이 있는 씬에서는 끄고 F1로 켠다(에디터·개발 빌드만)")]
        [SerializeField] private bool _visible = true;

        private OutgameFlow _flow;

        // 입력칸
        private string _loginId = "";
        private string _password = "";
        private string _recoveryCode = "";
        private string _newPassword = "";
        private string _nickname = "";
        private string _worldName = "새 월드";
        private string _roomName = "";
        private bool _isPrivate;
        private string _roomPassword = "";
        private string _joinPassword = "";
        private long _selectedWorldId;
        private long _deleteArmedWorldId;
        private Vector2 _scroll;

        // Awake가 아니라 Start: OutgameFlow.Awake에서 Step들이 만들어진 뒤에 읽어야 한다. (같은 오브젝트의 Awake 순서는 보장되지 않음)
        private void Start()
        {
            _flow = GetComponent<OutgameFlow>();
            _loginId = _flow.Login.LastLoginId;
        }

        private void Update()
        {
            // 진짜 화면(uGUI)이 생긴 뒤에는 개발용으로만 쓴다. 에디터·개발 빌드에서 F1로 켜고 끈다.
            if (Debug.isDebugBuild && UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.f1Key.wasPressedThisFrame)
            {
                _visible = !_visible;
            }
        }

        private void OnGUI()
        {
            if (_flow == null || !_visible)
            {
                return;
            }

            // 해상도가 달라도 비슷한 크기로 보이게 720p 기준으로 확대한다.
            var scale = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            GUILayout.BeginArea(new Rect(20, 20, 600, 680), GUI.skin.box);
            GUILayout.Label($"[임시 화면] 아웃게임 — {_flow.Current}{(LobbyApi.IsMock ? "   (목업)" : "")}");
            if (_flow.Me != null)
            {
                GUILayout.Label($"계정: {_flow.Me.LoginId} / 닉네임: {_flow.Me.Nickname ?? "(없음)"}");
            }

            DrawError();
            DrawRecoveryCode();

            GUI.enabled = !_flow.Busy;
            _scroll = GUILayout.BeginScrollView(_scroll);
            switch (_flow.Current)
            {
                case OutgameStep.Login: DrawLogin(); break;
                case OutgameStep.PasswordReset: DrawPasswordReset(); break;
                case OutgameStep.Nickname: DrawNickname(); break;
                case OutgameStep.MainMenu: DrawMainMenu(); break;
                case OutgameStep.Settings: DrawSettings(); break;
                case OutgameStep.Multiplayer: DrawMultiplayer(); break;
                case OutgameStep.Join: DrawJoin(); break;
                case OutgameStep.CreateRoom: DrawCreateRoom(); break;
                case OutgameStep.WaitingRoom: DrawWaitingRoom(); break;
                case OutgameStep.InGame: DrawInGame(); break;
            }

            GUILayout.EndScrollView();
            GUI.enabled = true;
            if (_flow.Busy)
            {
                GUILayout.Label("요청 중…");
            }

            GUILayout.EndArea();
        }

        private void DrawError()
        {
            if (_flow.ErrorCode == null)
            {
                return;
            }

            var text = OutgameTexts.Error(_flow.ErrorCode);
            GUILayout.BeginHorizontal(GUI.skin.box);
            GUILayout.Label($"⚠ {text}  ({_flow.ErrorCode})");
            if (GUILayout.Button("닫기", GUILayout.Width(50)))
            {
                _flow.ClearError();
            }

            GUILayout.EndHorizontal();
        }

        private void DrawRecoveryCode()
        {
            var code = _flow.Login.RecoveryCode;
            if (string.IsNullOrEmpty(code))
            {
                return;
            }

            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label("가입 완료. 비밀번호를 잊었을 때 쓰는 복구 코드입니다. 지금 한 번만 보여 줍니다.");
            GUILayout.TextField(code);
            if (GUILayout.Button("적어 뒀어요"))
            {
                _flow.Login.DismissRecoveryCode();
            }

            GUILayout.EndVertical();
        }

        // ---- 로그인 ----

        private void DrawLogin()
        {
            _loginId = Field("아이디", _loginId);
            _password = PasswordField("비밀번호", _password);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("로그인"))
            {
                _flow.Run(() => _flow.Login.LoginAsync(_loginId, _password));
            }

            if (GUILayout.Button("회원가입"))
            {
                _flow.Run(() => _flow.Login.RegisterAsync(_loginId, _password));
            }

            GUILayout.EndHorizontal();
            if (GUILayout.Button("비밀번호 찾기"))
            {
                _flow.OpenPasswordReset();
            }
        }

        private void DrawPasswordReset()
        {
            var newCode = _flow.PasswordReset.NewRecoveryCode;
            if (!string.IsNullOrEmpty(newCode))
            {
                GUILayout.Label("비밀번호를 바꿨습니다. 새 복구 코드입니다. (예전 코드는 이제 못 씁니다)");
                GUILayout.TextField(newCode);
                if (GUILayout.Button("적어 뒀어요 → 로그인으로"))
                {
                    _flow.PasswordReset.Done();
                }

                return;
            }

            _loginId = Field("아이디", _loginId);
            _recoveryCode = Field("복구 코드", _recoveryCode);
            _newPassword = PasswordField("새 비밀번호", _newPassword);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("← 로그인으로"))
            {
                _flow.BackToLogin();
            }

            if (GUILayout.Button("비밀번호 바꾸기"))
            {
                _flow.Run(() => _flow.PasswordReset.ResetAsync(_loginId, _recoveryCode, _newPassword));
            }

            GUILayout.EndHorizontal();
        }

        private void DrawNickname()
        {
            GUILayout.Label("닉네임을 정해 주세요.");
            _nickname = Field("닉네임", _nickname);
            var check = _flow.Nickname.LastCheck;
            if (check != null && check.Nickname == _nickname.Trim())
            {
                GUILayout.Label(check.Available ? "쓸 수 있는 닉네임입니다." : $"쓸 수 없습니다 ({check.Reason})");
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("확인"))
            {
                _flow.Run(() => _flow.Nickname.CheckAsync(_nickname));
            }

            if (GUILayout.Button("이 닉네임으로 정하기"))
            {
                _flow.Run(() => _flow.Nickname.SubmitAsync(_nickname));
            }

            GUILayout.EndHorizontal();
        }

        // ---- 메뉴 ----

        private void DrawMainMenu()
        {
            GUILayout.Label("메인화면");
            GUI.enabled = false;
            GUILayout.Button("싱글플레이 (나중에)");
            GUI.enabled = !_flow.Busy;
            if (GUILayout.Button("멀티플레이"))
            {
                _flow.OpenMultiplayer();
            }

            if (GUILayout.Button("설정"))
            {
                _flow.OpenSettings();
            }
            if (GUILayout.Button("로그아웃"))
            {
                _flow.Run(_flow.Login.LogoutAsync);
            }

            if (GUILayout.Button("종료"))
            {
                _flow.Quit();
            }
        }

        private void DrawSettings()
        {
            var settings = _flow.Settings;
            GUILayout.Label("설정");
            _nickname = Field("새 닉네임", _nickname);
            if (settings.LastCheck != null && settings.LastCheck.Nickname == _nickname.Trim())
            {
                GUILayout.Label(settings.LastCheck.Available ? "쓸 수 있는 닉네임입니다." : $"쓸 수 없습니다 ({settings.LastCheck.Reason})");
            }

            if (settings.Renamed)
            {
                GUILayout.Label($"닉네임을 바꿨습니다: {_flow.Me?.Nickname}");
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("확인"))
            {
                _flow.Run(() => settings.CheckNicknameAsync(_nickname));
            }

            if (GUILayout.Button("닉네임 바꾸기"))
            {
                _flow.Run(() => settings.RenameAsync(_nickname));
            }

            GUILayout.EndHorizontal();
            GUILayout.Space(8);
            _password = PasswordField("비밀번호", _password);
            if (GUILayout.Button("계정 삭제 (되돌릴 수 없음)"))
            {
                _flow.Run(() => settings.DeleteAccountAsync(_password));
            }

            if (GUILayout.Button("← 메인화면"))
            {
                _flow.BackToMainMenu();
            }
        }

        private void DrawMultiplayer()
        {
            GUILayout.Label("멀티플레이");
            if (GUILayout.Button("참여하기"))
            {
                _flow.OpenJoin();
            }

            if (GUILayout.Button("방 생성하기"))
            {
                _flow.OpenCreateRoom();
            }

            if (GUILayout.Button("← 메인화면"))
            {
                _flow.BackToMainMenu();
            }
        }

        // ---- 참여하기 ----

        private void DrawJoin()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("← 멀티플레이"))
            {
                _flow.BackToMultiplayer();
            }

            if (GUILayout.Button("새로고침"))
            {
                _flow.Run(_flow.Join.RefreshAsync);
            }

            GUILayout.EndHorizontal();

            _joinPassword = Field("비공개 방 비밀번호", _joinPassword);
            GUILayout.Label($"열린 방 {_flow.Join.Rooms.Count}개");
            foreach (var room in _flow.Join.Rooms)
            {
                GUILayout.BeginHorizontal(GUI.skin.box);
                GUILayout.Label($"[{(room.InProgress ? "진행 중" : "대기 중")}]  {room.Name}  ({room.HostNickname})  {room.CurrentPlayers}/{room.MaxPlayers}명  {room.DaysSurvived}일차{(room.Locked ? "  [비공개]" : "")}{(room.Joined ? "  [참여했던 월드]" : "")}");
                if (GUILayout.Button("참가", GUILayout.Width(60)))
                {
                    var target = room;
                    _flow.Run(() => _flow.Join.JoinAsync(target, _joinPassword));
                }

                GUILayout.EndHorizontal();
            }
        }

        // ---- 방 생성하기 ----

        private void DrawCreateRoom()
        {
            if (GUILayout.Button("← 멀티플레이"))
            {
                _flow.BackToMultiplayer();
            }

            var create = _flow.CreateRoom;
            GUILayout.Label($"1. 월드 고르기 ({create.Worlds.Count}/{CreateRoomStep.MaxWorlds})");
            WorldSummary selected = null;
            foreach (var world in create.Worlds)
            {
                if (world.WorldId == _selectedWorldId)
                {
                    selected = world;
                }

                GUILayout.BeginHorizontal(GUI.skin.box);
                var save = world.Latest == null ? "클라우드 저장 없음" : $"클라우드 #{world.Latest.SaveIndex}";
                var picked = GUILayout.Toggle(world.WorldId == _selectedWorldId, $" {world.Name}  {world.DaysSurvived}일차  {save}");
                if (picked && world.WorldId != _selectedWorldId)
                {
                    _selectedWorldId = world.WorldId;
                }

                // 삭제는 두 번 눌러야 한다. (클라우드 저장본까지 지워지므로)
                var armed = _deleteArmedWorldId == world.WorldId;
                if (GUILayout.Button(armed ? "정말 삭제" : "삭제", GUILayout.Width(80)))
                {
                    if (armed)
                    {
                        _deleteArmedWorldId = 0;
                        var target = world;
                        _flow.Run(() => create.DeleteWorldAsync(target));
                    }
                    else
                    {
                        _deleteArmedWorldId = world.WorldId;
                    }
                }

                GUILayout.EndHorizontal();
            }

            GUI.enabled = !_flow.Busy && create.CanCreateWorld;
            GUILayout.BeginHorizontal();
            _worldName = GUILayout.TextField(_worldName);
            if (GUILayout.Button("새 월드 만들기", GUILayout.Width(120)))
            {
                _flow.Run(() => create.CreateWorldAsync(_worldName));
            }

            GUILayout.EndHorizontal();
            GUI.enabled = !_flow.Busy;

            GUILayout.Space(8);
            GUILayout.Label("2. 방 설정");
            _roomName = Field("방 이름", _roomName);
            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(!_isPrivate, " 공개"))
            {
                _isPrivate = false;
            }

            if (GUILayout.Toggle(_isPrivate, " 비공개"))
            {
                _isPrivate = true;
            }

            GUILayout.EndHorizontal();
            if (_isPrivate)
            {
                _roomPassword = Field("비밀번호", _roomPassword);
            }

            GUILayout.Label(selected == null ? "월드를 고르세요. (방 이름이 비면 월드 이름을 씁니다)" : $"고른 월드: {selected.Name}");
            if (GUILayout.Button("방 열기"))
            {
                _flow.Run(() => create.OpenRoomAsync(selected, _roomName, _isPrivate, _roomPassword));
            }
        }

        // ---- 대기실 · 인게임 ----

        private void DrawWaitingRoom()
        {
            var room = _flow.Room;
            GUILayout.Label($"대기실: {room.RoomName} (#{room.RoomId}){(room.GameStarted ? "  — 이미 출발한 방" : "")}");
            DrawRoomInfo(room);

            GUILayout.Label("참가자");
            if (room.Members.Count == 0)
            {
                GUILayout.Label("  (방장에게 접속 중…)");
            }

            foreach (var member in room.Members)
            {
                var state = member.IsHost ? "방장" : member.Ready ? "준비 완료" : "준비 중";
                GUILayout.Label($"  {member.Nickname}  — {state}");
            }

            GUI.enabled = false;
            GUILayout.Button("커마 (형식이 정해지면 붙임)");
            GUI.enabled = !_flow.Busy;

            if (room.IsHost)
            {
                GUI.enabled = !_flow.Busy && room.CanStart;
                if (GUILayout.Button(room.CanStart ? "출발" : "출발 (모두 준비하면)"))
                {
                    room.StartGame();
                }

                GUI.enabled = !_flow.Busy;
            }
            else if (GUILayout.Button(room.IsReady ? "준비 취소" : room.GameStarted ? "준비 (바로 합류)" : "준비"))
            {
                room.SetReady(!room.IsReady);
            }

            if (GUILayout.Button(room.IsHost ? "방 닫기" : "나가기"))
            {
                _flow.Run(room.LeaveAsync);
            }
        }

        private void DrawInGame()
        {
            var room = _flow.Room;
            GUILayout.Label($"인게임 (자리만) — {room.RoomName}");
            DrawRoomInfo(room);
            GUILayout.Label($"함께하는 사람 {room.Members.Count}명");
            GUILayout.Label("섬으로 넘어가는 중...");
            if (GUILayout.Button(room.IsHost ? "방 닫기" : "나가기"))
            {
                _flow.Run(room.LeaveAsync);
            }
        }

        private static void DrawRoomInfo(RoomStep room)
        {
            if (room.IsHost)
            {
                GUILayout.Label($"방장으로 열림 — {room.Address}:{room.Port}  월드: {room.World?.Name}");
                GUILayout.Label(room.LastHeartbeatError != null
                    ? $"하트비트 실패: {room.LastHeartbeatError} (목록에서 빠질 수 있음)"
                    : $"하트비트: {(room.LastHeartbeatAt?.ToString("HH:mm:ss") ?? "대기 중")}");
            }
            else
            {
                GUILayout.Label($"참가자 — {room.Address}:{room.Port}에 접속");
            }
        }

        // ---- 입력칸 ----

        private static string Field(string label, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(130));
            value = GUILayout.TextField(value ?? "");
            GUILayout.EndHorizontal();
            return value;
        }

        private static string PasswordField(string label, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(130));
            value = GUILayout.PasswordField(value ?? "", '*');
            GUILayout.EndHorizontal();
            return value;
        }
    }
}
