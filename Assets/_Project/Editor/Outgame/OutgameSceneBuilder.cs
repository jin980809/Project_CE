using System.IO;
using ProjectCE.Features.Outgame;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Editor
{
    /// <summary>
    /// 아웃게임 씬을 만든다. 메뉴: ProjectCE/Outgame/Build Outgame Scene
    /// 씬 파일을 텍스트로 만들지 않고 에디터에서 생성해야 GUID·참조가 깨지지 않는다.
    ///
    /// 흐름 관리자(OutgameFlow) + 진짜 화면(uGUI, OutgameView와 화면별 OutgameScreen) + 개발용 화면(IMGUI, F1).
    /// 지금 배치는 와이어프레임 전 임시다. 와이어프레임이 나오면 여기 배치·색만 고쳐 다시 만든다(화면 코드는 그대로).
    /// Build Settings는 건드리지 않는다(팀 합의 뒤 따로).
    /// </summary>
    public static class OutgameSceneBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/Main/Outgame.unity";
        private const string FontPath = "Assets/_Project/Shared/Art/Fonts/Pretendard/public/static/Pretendard-Regular.otf";
        private const string BoldFontPath = "Assets/_Project/Shared/Art/Fonts/Pretendard/public/static/Pretendard-Bold.otf";

        // 임시 로비와 같은 색 (와이어프레임 전)
        private static readonly Color Background = new Color(.035f, .05f, .05f, 1f);
        private static readonly Color PanelColor = new Color(.07f, .1f, .1f, .94f);
        private static readonly Color RowColor = new Color(.11f, .15f, .14f, 1f);
        private static readonly Color ButtonColor = new Color(.15f, .2f, .19f, 1f);
        private static readonly Color Accent = new Color(.93f, .76f, .42f, 1f);
        private static readonly Color AccentText = new Color(.12f, .09f, .04f, 1f);
        private static readonly Color Muted = new Color(1f, 1f, 1f, .55f);
        private static readonly Color Warning = new Color(1f, .62f, .45f, 1f);
        private static readonly Color Danger = new Color(.55f, .18f, .14f, 1f);

        private static Font _font, _bold;

        [MenuItem("ProjectCE/Outgame/Build Outgame Scene")]
        public static void Build()
        {
            if (File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("아웃게임 씬", $"{ScenePath}가 이미 있습니다. 새로 만들어 덮어쓸까요?", "덮어쓰기", "취소"))
            {
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            _font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
            _bold = AssetDatabase.LoadAssetAtPath<Font>(BoldFontPath) ?? _font;
            if (_font == null) Debug.LogWarning("[OutgameSceneBuilder] Pretendard 폰트를 찾지 못해 기본 폰트를 씁니다: " + FontPath);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 카메라가 없으면 Game 창에 "No cameras rendering"이 겹쳐 보인다. 배경만 칠한다.
            var cam = new GameObject("Main Camera");
            cam.tag = "MainCamera";
            var camera = cam.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Background;
            cam.AddComponent<AudioListener>();

            var outgame = new GameObject("Outgame");
            var flow = outgame.AddComponent<OutgameFlow>();
            var debug = outgame.AddComponent<OutgameDebugView>();
            Wire(debug, ("_visible", false));

            BuildUi(flow);

            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"아웃게임 씬을 만들었습니다: {ScenePath} (Build Settings에는 넣지 않았습니다. 개발용 화면은 F1)");
        }

        private static void BuildUi(OutgameFlow flow)
        {
            var canvasGo = new GameObject("OutgameCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            var root = (RectTransform)canvasGo.transform;

            var screens = MakePanel(root, "Screens", Color.clear, Stretch());
            LoginScreen(screens);
            PasswordResetScreen(screens);
            NicknameScreen(screens);
            MainMenuScreen(screens);
            SettingsScreen(screens);
            MultiplayerScreen(screens);
            JoinScreen(screens);
            CreateRoomScreen(screens);
            WaitingRoomScreen(screens);

            // ---- 모든 화면 위 ----
            var errorBar = MakePanel(root, "ErrorBar", new Color(.25f, .08f, .06f, .95f), Bottom(0, 40, 1300, 76));
            var errorText = MakeLabel(errorBar, "Text", "", 26, _font, Warning, TextAnchor.MiddleLeft, Stretch(28));
            var errorClose = MakeButton(errorBar, "CloseButton", "닫기", 24, ButtonColor, Color.white, Right(-14, 0, 120, 52));

            var recovery = MakePanel(root, "RecoveryPopup", new Color(0f, 0f, 0f, .8f), Stretch());
            var recoveryBox = MakePanel(recovery, "Box", PanelColor, Center(0, 0, 1000, 460));
            MakeLabel(recoveryBox, "Title", "가입 완료", 40, _bold, Color.white, TextAnchor.MiddleCenter, Top(0, -36, 900, 56));
            MakeLabel(recoveryBox, "Body", "비밀번호를 잊었을 때 쓰는 복구 코드예요.\n지금 한 번만 보여 드려요. 꼭 적어 두세요.", 26, _font, Muted, TextAnchor.MiddleCenter, Top(0, -110, 900, 90));
            var recoveryCode = MakeInput(recoveryBox, "Code", "", 36, Center(0, -20, 760, 76));
            recoveryCode.readOnly = true;
            var recoveryConfirm = MakeButton(recoveryBox, "ConfirmButton", "적어 뒀어요", 32, Accent, AccentText, Bottom(0, 36, 420, 84));

            var busy = MakePanel(root, "BusyOverlay", new Color(0f, 0f, 0f, .55f), Stretch());
            MakeLabel(busy, "Text", "잠시만요…", 36, _bold, Color.white, TextAnchor.MiddleCenter, Stretch());

            var view = canvasGo.AddComponent<OutgameView>();
            Wire(view,
                ("_flow", flow),
                ("_errorBar", errorBar.gameObject),
                ("_errorText", errorText),
                ("_errorClose", errorClose),
                ("_busyOverlay", busy.gameObject),
                ("_recoveryPopup", recovery.gameObject),
                ("_recoveryCode", recoveryCode),
                ("_recoveryConfirm", recoveryConfirm));

            errorBar.gameObject.SetActive(false);
            recovery.gameObject.SetActive(false);
            busy.gameObject.SetActive(false);
        }

        // ================= 화면 =================

        private static RectTransform MakeScreen(RectTransform parent, string name)
        {
            var screen = MakePanel(parent, name, Color.clear, Stretch());
            screen.gameObject.SetActive(false);
            return screen;
        }

        private static void Header(RectTransform screen, string text) =>
            MakeLabel(screen, "Header", text, 56, _bold, Color.white, TextAnchor.MiddleCenter, Top(0, -70, 1200, 80));

        private static Button BackButton(RectTransform screen, string text) =>
            MakeButton(screen, "BackButton", text, 26, ButtonColor, Color.white, TopLeft(48, -48, 240, 64));

        private static void LoginScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "LoginScreen");
            MakeLabel(screen, "Title", "CAST EMBER", 120, _bold, Accent, TextAnchor.MiddleCenter, Top(0, -170, 1400, 150));
            var form = MakePanel(screen, "Form", PanelColor, Center(0, -110, 700, 470));
            var id = MakeInput(form, "LoginIdInput", "아이디", 30, Top(0, -40, 600, 72));
            var pw = MakeInput(form, "PasswordInput", "비밀번호", 30, Top(0, -128, 600, 72));
            pw.contentType = InputField.ContentType.Password;
            var login = MakeButton(form, "LoginButton", "로그인", 36, Accent, AccentText, Top(0, -230, 600, 88));
            var register = MakeButton(form, "RegisterButton", "회원가입", 28, ButtonColor, Color.white, Bottom(-155, 36, 290, 72));
            var forgot = MakeButton(form, "ForgotButton", "비밀번호 찾기", 28, ButtonColor, Color.white, Bottom(155, 36, 290, 72));
            Wire(screen.gameObject.AddComponent<LoginScreen>(),
                ("_loginId", id), ("_password", pw), ("_login", login), ("_register", register), ("_forgot", forgot));
        }

        private static void PasswordResetScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "PasswordResetScreen");
            Header(screen, "비밀번호 찾기");
            var form = MakePanel(screen, "Form", PanelColor, Center(0, -40, 760, 560));
            MakeLabel(form, "Help", "가입할 때 받은 복구 코드로 비밀번호를 새로 정해요.", 24, _font, Muted, TextAnchor.MiddleCenter, Top(0, -30, 700, 40));
            var id = MakeInput(form, "LoginIdInput", "아이디", 30, Top(0, -90, 640, 72));
            var code = MakeInput(form, "RecoveryCodeInput", "복구 코드", 30, Top(0, -178, 640, 72));
            var pw = MakeInput(form, "NewPasswordInput", "새 비밀번호", 30, Top(0, -266, 640, 72));
            pw.contentType = InputField.ContentType.Password;
            var reset = MakeButton(form, "ResetButton", "비밀번호 바꾸기", 32, Accent, AccentText, Bottom(0, 120, 640, 84));
            var back = MakeButton(form, "BackButton", "← 로그인으로", 26, ButtonColor, Color.white, Bottom(0, 30, 640, 64));

            var done = MakePanel(screen, "Done", PanelColor, Center(0, -40, 1000, 460));
            MakeLabel(done, "Body", "비밀번호를 바꿨어요. 새 복구 코드예요.\n예전 코드는 이제 쓸 수 없어요. 꼭 적어 두세요.", 26, _font, Muted, TextAnchor.MiddleCenter, Top(0, -50, 900, 100));
            var newCode = MakeInput(done, "NewCode", "", 36, Center(0, -10, 760, 76));
            newCode.readOnly = true;
            var doneButton = MakeButton(done, "DoneButton", "적어 뒀어요 → 로그인으로", 30, Accent, AccentText, Bottom(0, 36, 520, 84));
            done.gameObject.SetActive(false);

            Wire(screen.gameObject.AddComponent<PasswordResetScreen>(),
                ("_form", form.gameObject), ("_loginId", id), ("_recoveryCode", code), ("_newPassword", pw), ("_reset", reset), ("_back", back),
                ("_done", done.gameObject), ("_newCode", newCode), ("_doneButton", doneButton));
        }

        private static void NicknameScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "NicknameScreen");
            Header(screen, "닉네임을 정해 주세요");
            var form = MakePanel(screen, "Form", PanelColor, Center(0, -40, 760, 380));
            var nickname = MakeInput(form, "NicknameInput", "닉네임", 32, Top(0, -50, 640, 76));
            nickname.characterLimit = 16;
            var status = MakeLabel(form, "Status", NicknameTexts.Rule, 24, _font, Muted, TextAnchor.MiddleCenter, Top(0, -146, 640, 40));
            var check = MakeButton(form, "CheckButton", "확인", 30, ButtonColor, Color.white, Bottom(-165, 40, 310, 84));
            var submit = MakeButton(form, "SubmitButton", "이 닉네임으로", 30, Accent, AccentText, Bottom(165, 40, 310, 84));
            Wire(screen.gameObject.AddComponent<NicknameScreen>(),
                ("_nickname", nickname), ("_check", check), ("_submit", submit), ("_status", status));
        }

        private static void MainMenuScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "MainMenuScreen");
            MakeLabel(screen, "Title", "CAST EMBER", 110, _bold, Accent, TextAnchor.MiddleCenter, Top(0, -150, 1400, 140));
            var account = MakeLabel(screen, "Account", "", 28, _font, Muted, TextAnchor.MiddleRight, Make(new Vector2(1f, 1f), new Vector2(1f, 1f), -48, -48, 600, 48));
            var menu = MakePanel(screen, "Menu", Color.clear, Center(0, -120, 560, 560));
            var layout = menu.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 18;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var single = MenuButton(menu, "SingleButton", "싱글플레이 (준비 중)", ButtonColor, Color.white);
            var multi = MenuButton(menu, "MultiButton", "멀티플레이", Accent, AccentText);
            var settings = MenuButton(menu, "SettingsButton", "설정", ButtonColor, Color.white);
            var logout = MenuButton(menu, "LogoutButton", "로그아웃", ButtonColor, Color.white);
            var quit = MenuButton(menu, "QuitButton", "게임 종료", ButtonColor, Color.white);
            Wire(screen.gameObject.AddComponent<MainMenuScreen>(),
                ("_account", account), ("_single", single), ("_multi", multi), ("_settings", settings), ("_logout", logout), ("_quit", quit));
        }

        private static Button MenuButton(RectTransform menu, string name, string text, Color color, Color textColor)
        {
            var button = MakeButton(menu, name, text, 34, color, textColor, default);
            button.gameObject.AddComponent<LayoutElement>().preferredHeight = 92;
            return button;
        }

        private static void SettingsScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "SettingsScreen");
            Header(screen, "설정");
            var back = BackButton(screen, "← 메인화면");

            var nick = MakePanel(screen, "NicknameSection", PanelColor, Center(-420, -40, 760, 520));
            MakeLabel(nick, "Title", "닉네임 바꾸기", 34, _bold, Color.white, TextAnchor.MiddleLeft, Top(0, -30, 680, 50));
            var current = MakeLabel(nick, "Current", "", 26, _font, Muted, TextAnchor.MiddleLeft, Top(0, -88, 680, 40));
            var nickname = MakeInput(nick, "NicknameInput", "새 닉네임", 30, Top(0, -150, 680, 72));
            nickname.characterLimit = 16;
            var status = MakeLabel(nick, "Status", NicknameTexts.Rule, 24, _font, Muted, TextAnchor.MiddleLeft, Top(0, -240, 680, 40));
            var check = MakeButton(nick, "CheckButton", "확인", 28, ButtonColor, Color.white, Bottom(-175, 40, 330, 80));
            var rename = MakeButton(nick, "RenameButton", "바꾸기", 28, Accent, AccentText, Bottom(175, 40, 330, 80));

            var del = MakePanel(screen, "DeleteSection", PanelColor, Center(420, -40, 760, 520));
            MakeLabel(del, "Title", "계정 삭제", 34, _bold, Color.white, TextAnchor.MiddleLeft, Top(0, -30, 680, 50));
            MakeLabel(del, "Body", "계정과 내 월드(클라우드 저장본 포함)가 지워져요.", 24, _font, Muted, TextAnchor.MiddleLeft, Top(0, -88, 680, 40));
            var password = MakeInput(del, "PasswordInput", "비밀번호", 30, Top(0, -150, 680, 72));
            password.contentType = InputField.ContentType.Password;
            var hint = MakeLabel(del, "Hint", "", 24, _font, Warning, TextAnchor.MiddleLeft, Top(0, -240, 680, 70));
            var delete = MakeButton(del, "DeleteButton", "계정 삭제", 28, Danger, Color.white, Bottom(0, 40, 680, 80));

            Wire(screen.gameObject.AddComponent<SettingsScreen>(),
                ("_current", current), ("_nickname", nickname), ("_check", check), ("_rename", rename), ("_status", status),
                ("_password", password), ("_delete", delete), ("_deleteHint", hint), ("_back", back));
        }

        private static void MultiplayerScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "MultiplayerScreen");
            Header(screen, "멀티플레이");
            var back = BackButton(screen, "← 메인화면");
            var join = MakeButton(screen, "JoinButton", "참여하기", 44, Accent, AccentText, Center(-300, -20, 520, 300));
            MakeLabel(join.transform, "Sub", "열린 방에 들어가요", 24, _font, AccentText, TextAnchor.MiddleCenter, Bottom(0, 40, 480, 40));
            var create = MakeButton(screen, "CreateButton", "방 생성하기", 44, ButtonColor, Color.white, Center(300, -20, 520, 300));
            MakeLabel(create.transform, "Sub", "내 월드로 방을 열어요", 24, _font, Muted, TextAnchor.MiddleCenter, Bottom(0, 40, 480, 40));
            Wire(screen.gameObject.AddComponent<MultiplayerScreen>(), ("_join", join), ("_create", create), ("_back", back));
        }

        private static void JoinScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "JoinScreen");
            Header(screen, "로비");
            var back = BackButton(screen, "← 멀티플레이");
            var refresh = MakeButton(screen, "RefreshButton", "새로고침", 26, ButtonColor, Color.white, Make(new Vector2(1f, 1f), new Vector2(1f, 1f), -48, -48, 220, 64));
            var count = MakeLabel(screen, "Count", "", 26, _font, Muted, TextAnchor.MiddleLeft, Top(-640, -150, 400, 40));
            var list = ScrollList(screen, "RoomList", Top(0, -200, 1560, 760), out var content);
            var empty = MakeLabel(list, "EmptyText", "열린 방이 없어요. 새로고침하거나 방을 만들어 보세요.", 28, _font, Muted, TextAnchor.MiddleCenter, Stretch());
            var row = RoomRow(content);

            var popup = MakePanel(screen, "PasswordPopup", new Color(0f, 0f, 0f, .75f), Stretch());
            var box = MakePanel(popup, "Box", PanelColor, Center(0, 0, 760, 380));
            var title = MakeLabel(box, "Title", "비밀번호", 32, _bold, Color.white, TextAnchor.MiddleCenter, Top(0, -36, 680, 50));
            var password = MakeInput(box, "PasswordInput", "방 비밀번호", 30, Center(0, 10, 600, 72));
            password.contentType = InputField.ContentType.Password;
            var cancel = MakeButton(box, "CancelButton", "취소", 28, ButtonColor, Color.white, Bottom(-155, 36, 290, 76));
            var joinButton = MakeButton(box, "JoinButton", "참가", 28, Accent, AccentText, Bottom(155, 36, 290, 76));
            popup.gameObject.SetActive(false);

            Wire(screen.gameObject.AddComponent<JoinScreen>(),
                ("_back", back), ("_refresh", refresh), ("_count", count), ("_list", content), ("_rowTemplate", row), ("_empty", empty),
                ("_passwordPopup", popup.gameObject), ("_passwordTitle", title), ("_password", password), ("_passwordJoin", joinButton), ("_passwordCancel", cancel));
        }

        private static RoomRowView RoomRow(RectTransform content)
        {
            var row = MakePanel(content, "RoomRowTemplate", RowColor, default);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 112;
            var name = MakeLabel(row, "Name", "방 이름", 34, _bold, Color.white, TextAnchor.LowerLeft, Left(28, 22, 620, 46));
            var host = MakeLabel(row, "Host", "방장", 24, _font, Muted, TextAnchor.UpperLeft, Left(28, -24, 300, 36));
            var players = MakeLabel(row, "Players", "1/4명", 24, _font, Color.white, TextAnchor.UpperLeft, Left(340, -24, 140, 36));
            var days = MakeLabel(row, "Days", "1일차", 24, _font, Color.white, TextAnchor.UpperLeft, Left(490, -24, 160, 36));
            var joined = MakeLabel(row, "Joined", "", 22, _font, Accent, TextAnchor.MiddleLeft, Left(680, 0, 460, 36));
            var state = MakeLabel(row, "State", "대기 중", 26, _bold, Color.white, TextAnchor.MiddleCenter, Right(-230, 20, 150, 40));
            var access = MakeLabel(row, "Access", "공개", 22, _font, Muted, TextAnchor.MiddleCenter, Right(-230, -22, 150, 36));
            var join = MakeButton(row, "JoinButton", "참가", 30, Accent, AccentText, Right(-24, 0, 180, 72));
            var component = row.gameObject.AddComponent<RoomRowView>();
            Wire(component, ("_name", name), ("_host", host), ("_access", access), ("_players", players), ("_days", days),
                ("_state", state), ("_joined", joined), ("_join", join));
            row.gameObject.SetActive(false);
            return component;
        }

        private static void CreateRoomScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "CreateRoomScreen");
            Header(screen, "방 생성하기");
            var back = BackButton(screen, "← 멀티플레이");

            // 1. 월드
            var worlds = MakePanel(screen, "WorldSection", PanelColor, Center(-420, -60, 780, 760));
            MakeLabel(worlds, "Title", "1. 월드 고르기", 34, _bold, Color.white, TextAnchor.MiddleLeft, Top(0, -30, 700, 50));
            var worldCount = MakeLabel(worlds, "Count", "", 24, _font, Muted, TextAnchor.MiddleRight, Top(0, -30, 700, 50));
            var list = ScrollList(worlds, "WorldList", Top(0, -100, 700, 430), out var content);
            var empty = MakeLabel(list, "EmptyText", "아직 월드가 없어요. 아래에서 새로 만들어요.", 26, _font, Muted, TextAnchor.MiddleCenter, Stretch());
            var row = WorldRow(content);
            var newName = MakeInput(worlds, "NewWorldNameInput", "새 월드 이름", 28, Bottom(-120, 40, 460, 76));
            var createWorld = MakeButton(worlds, "CreateWorldButton", "새 월드 만들기", 26, ButtonColor, Color.white, Bottom(240, 40, 220, 76));

            // 2. 방 설정
            var room = MakePanel(screen, "RoomSection", PanelColor, Center(420, -60, 780, 760));
            MakeLabel(room, "Title", "2. 방 설정", 34, _bold, Color.white, TextAnchor.MiddleLeft, Top(0, -30, 700, 50));
            var roomName = MakeInput(room, "RoomNameInput", "방 이름 (비우면 월드 이름)", 28, Top(0, -100, 700, 76));
            var group = MakePanel(room, "Access", Color.clear, Top(0, -200, 700, 64)).gameObject.AddComponent<ToggleGroup>();
            var pub = MakeToggle(group.transform, "PublicToggle", "공개", group, Left(0, 0, 300, 64));
            var priv = MakeToggle(group.transform, "PrivateToggle", "비공개", group, Left(340, 0, 300, 64));
            pub.isOn = true;
            priv.isOn = false;
            var passwordRow = MakePanel(room, "PasswordRow", Color.clear, Top(0, -290, 700, 76));
            var roomPassword = MakeInput(passwordRow, "RoomPasswordInput", "방 비밀번호", 28, Stretch());
            roomPassword.contentType = InputField.ContentType.Password;
            passwordRow.gameObject.SetActive(false);
            var selected = MakeLabel(room, "Selected", "", 26, _font, Muted, TextAnchor.MiddleCenter, Bottom(0, 150, 700, 44));
            var open = MakeButton(room, "OpenButton", "방 열기", 38, Accent, AccentText, Bottom(0, 40, 700, 92));

            Wire(screen.gameObject.AddComponent<CreateRoomScreen>(),
                ("_back", back), ("_worldCount", worldCount), ("_worldList", content), ("_worldTemplate", row), ("_worldEmpty", empty),
                ("_newWorldName", newName), ("_createWorld", createWorld),
                ("_roomName", roomName), ("_public", pub), ("_private", priv), ("_passwordRow", passwordRow.gameObject),
                ("_roomPassword", roomPassword), ("_selected", selected), ("_open", open));
        }

        private static WorldRowView WorldRow(RectTransform content)
        {
            var row = MakePanel(content, "WorldRowTemplate", RowColor, default);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 104;
            var select = row.gameObject.AddComponent<Button>();
            select.targetGraphic = row.GetComponent<Image>();
            var mark = MakePanel(row, "SelectedMark", Accent, Make(new Vector2(0f, .5f), new Vector2(0f, .5f), 0, 0, 10, 104));
            mark.GetComponent<Image>().raycastTarget = false;
            var name = MakeLabel(row, "Name", "월드 이름", 32, _bold, Color.white, TextAnchor.LowerLeft, Left(30, 18, 460, 44));
            var detail = MakeLabel(row, "Detail", "1일차", 22, _font, Muted, TextAnchor.UpperLeft, Left(30, -24, 460, 34));
            var delete = MakeButton(row, "DeleteButton", "삭제", 24, Danger, Color.white, Right(-20, 0, 150, 60));
            var component = row.gameObject.AddComponent<WorldRowView>();
            Wire(component, ("_select", select), ("_selectedMark", mark.gameObject), ("_name", name), ("_detail", detail), ("_delete", delete));
            row.gameObject.SetActive(false);
            return component;
        }

        private static void WaitingRoomScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "WaitingRoomScreen");
            var title = MakeLabel(screen, "Title", "방 이름", 56, _bold, Color.white, TextAnchor.MiddleCenter, Top(0, -70, 1400, 80));
            var info = MakeLabel(screen, "Info", "", 26, _font, Muted, TextAnchor.MiddleCenter, Top(0, -140, 1400, 40));

            var members = MakePanel(screen, "MemberSection", PanelColor, Center(-260, -60, 1000, 640));
            MakeLabel(members, "Title", "참가자", 32, _bold, Color.white, TextAnchor.MiddleLeft, Top(0, -30, 920, 50));
            var list = MakePanel(members, "MemberList", Color.clear, Top(0, -100, 920, 500));
            var layout = list.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 12;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var row = MemberRow(list);
            var connecting = MakeLabel(members, "Connecting", "방장에게 접속하는 중…", 28, _font, Muted, TextAnchor.MiddleCenter, Center(0, -20, 900, 60));

            var side = MakePanel(screen, "Side", Color.clear, Center(560, -60, 460, 640));
            // 커마: 아이콘 버튼 자리만 (아이콘 그림이 오면 Image만 바꾼다)
            var customize = MakeButton(side, "CustomizeButton", "커마", 26, ButtonColor, Color.white, Top(0, 0, 140, 140));
            var start = MakeButton(side, "StartButton", "출발", 40, Accent, AccentText, Bottom(0, 130, 460, 110));
            var ready = MakeButton(side, "ReadyButton", "준비", 40, Accent, AccentText, Bottom(0, 130, 460, 110));
            var leave = MakeButton(side, "LeaveButton", "나가기", 28, ButtonColor, Color.white, Bottom(0, 20, 460, 80));

            var launching = MakePanel(screen, "Launching", new Color(0f, 0f, 0f, .8f), Stretch());
            MakeLabel(launching, "Text", "섬으로 넘어가는 중…", 44, _bold, Color.white, TextAnchor.MiddleCenter, Stretch());
            launching.gameObject.SetActive(false);

            Wire(screen.gameObject.AddComponent<WaitingRoomScreen>(),
                ("_title", title), ("_info", info), ("_memberList", list), ("_memberTemplate", row), ("_connecting", connecting),
                ("_customize", customize), ("_start", start), ("_ready", ready), ("_leave", leave), ("_launching", launching.gameObject));
        }

        private static MemberRowView MemberRow(RectTransform list)
        {
            var row = MakePanel(list, "MemberRowTemplate", RowColor, default);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 88;
            var name = MakeLabel(row, "Name", "닉네임", 32, _bold, Color.white, TextAnchor.MiddleLeft, Left(28, 0, 520, 50));
            var badge = MakePanel(row, "HostBadge", Accent, Left(560, 0, 110, 44));
            MakeLabel(badge, "Text", "방장", 24, _bold, AccentText, TextAnchor.MiddleCenter, Stretch());
            var state = MakeLabel(row, "State", "준비 중", 26, _font, Muted, TextAnchor.MiddleRight, Right(-28, 0, 220, 50));
            var component = row.gameObject.AddComponent<MemberRowView>();
            Wire(component, ("_name", name), ("_hostBadge", badge.gameObject), ("_state", state));
            row.gameObject.SetActive(false);
            return component;
        }

        // ================= UI 조각 =================

        private static void Wire(Object target, params (string Name, object Value)[] fields)
        {
            var so = new SerializedObject(target);
            foreach (var (name, value) in fields)
            {
                var property = so.FindProperty(name);
                if (property == null)
                {
                    Debug.LogError($"[OutgameSceneBuilder] {target.GetType().Name}에 {name} 칸이 없습니다.");
                    continue;
                }

                if (value is bool flag) property.boolValue = flag;
                else property.objectReferenceValue = value as Object;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private struct Placement
        {
            public Vector2 AnchorMin, AnchorMax, Pivot, Position, Size;
            public bool Set;
        }

        private static Placement Make(Vector2 anchor, Vector2 pivot, float x, float y, float w, float h) =>
            new Placement { AnchorMin = anchor, AnchorMax = anchor, Pivot = pivot, Position = new Vector2(x, y), Size = new Vector2(w, h), Set = true };

        private static Placement Center(float x, float y, float w, float h) => Make(new Vector2(.5f, .5f), new Vector2(.5f, .5f), x, y, w, h);
        private static Placement Top(float x, float y, float w, float h) => Make(new Vector2(.5f, 1f), new Vector2(.5f, 1f), x, y, w, h);
        private static Placement Bottom(float x, float y, float w, float h) => Make(new Vector2(.5f, 0f), new Vector2(.5f, 0f), x, y, w, h);
        private static Placement TopLeft(float x, float y, float w, float h) => Make(new Vector2(0f, 1f), new Vector2(0f, 1f), x, y, w, h);
        private static Placement Left(float x, float y, float w, float h) => Make(new Vector2(0f, .5f), new Vector2(0f, .5f), x, y, w, h);
        private static Placement Right(float x, float y, float w, float h) => Make(new Vector2(1f, .5f), new Vector2(1f, .5f), x, y, w, h);

        private static Placement Stretch(float inset = 0f) => new Placement
        {
            AnchorMin = Vector2.zero, AnchorMax = Vector2.one, Pivot = new Vector2(.5f, .5f),
            Position = Vector2.zero, Size = new Vector2(-inset * 2f, -inset * 2f), Set = true,
        };

        private static void Place(RectTransform rect, Placement place)
        {
            if (!place.Set) return;
            rect.anchorMin = place.AnchorMin;
            rect.anchorMax = place.AnchorMax;
            rect.pivot = place.Pivot;
            rect.anchoredPosition = place.Position;
            rect.sizeDelta = place.Size;
        }

        private static RectTransform MakePanel(Transform parent, string name, Color color, Placement place)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            Place(rect, place);
            if (color.a > 0f) go.AddComponent<Image>().color = color;
            return rect;
        }

        private static Text MakeLabel(Transform parent, string name, string text, int size, Font font, Color color, TextAnchor align, Placement place)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Place((RectTransform)go.transform, place);
            var label = go.AddComponent<Text>();
            label.text = text;
            if (font != null) label.font = font;
            label.fontSize = size;
            label.color = color;
            label.alignment = align;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            return label;
        }

        private static Button MakeButton(Transform parent, string name, string text, int size, Color color, Color textColor, Placement place)
        {
            var rect = MakePanel(parent, name, color, place);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = rect.GetComponent<Image>();
            var colors = button.colors;
            colors.normalColor = new Color(.9f, .9f, .9f, 1f);
            colors.highlightedColor = Color.white;
            colors.selectedColor = Color.white;
            colors.pressedColor = new Color(.85f, .85f, .85f, 1f);
            colors.disabledColor = new Color(.6f, .6f, .6f, .5f);
            button.colors = colors;
            MakeLabel(rect, "Text", text, size, _bold, textColor, TextAnchor.MiddleCenter, Stretch());
            return button;
        }

        private static InputField MakeInput(Transform parent, string name, string placeholder, int size, Placement place)
        {
            var rect = MakePanel(parent, name, new Color(.02f, .03f, .03f, 1f), place);
            var field = rect.gameObject.AddComponent<InputField>();
            var text = MakeLabel(rect, "Text", "", size, _font, Color.white, TextAnchor.MiddleLeft, Stretch(16));
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            var hint = MakeLabel(rect, "Placeholder", placeholder, size, _font, new Color(1f, 1f, 1f, .3f), TextAnchor.MiddleLeft, Stretch(16));
            hint.fontStyle = FontStyle.Italic;
            field.textComponent = text;
            field.placeholder = hint;
            field.caretColor = Accent;
            field.selectionColor = new Color(Accent.r, Accent.g, Accent.b, .35f);
            return field;
        }

        private static Toggle MakeToggle(Transform parent, string name, string text, ToggleGroup group, Placement place)
        {
            var rect = MakePanel(parent, name, Color.clear, place);
            var box = MakePanel(rect, "Box", new Color(.02f, .03f, .03f, 1f), Left(0, 0, 48, 48));
            var check = MakePanel(box, "Checkmark", Accent, Center(0, 0, 28, 28));
            check.GetComponent<Image>().raycastTarget = false;
            MakeLabel(rect, "Label", text, 30, _font, Color.white, TextAnchor.MiddleLeft, Left(64, 0, 220, 56));
            var toggle = rect.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = box.GetComponent<Image>();
            toggle.graphic = check.GetComponent<Image>();
            toggle.group = group;
            return toggle;
        }

        private static RectTransform ScrollList(RectTransform parent, string name, Placement place, out RectTransform content)
        {
            var area = MakePanel(parent, name, new Color(0f, 0f, 0f, .25f), place);
            var scroll = area.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            var viewport = MakePanel(area, "Viewport", Color.clear, Stretch(8));
            viewport.gameObject.AddComponent<RectMask2D>();
            content = MakePanel(viewport, "Content", Color.clear, default);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 10;
            layout.padding = new RectOffset(4, 4, 4, 4);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = viewport;
            scroll.content = content;
            return area;
        }
    }
}
