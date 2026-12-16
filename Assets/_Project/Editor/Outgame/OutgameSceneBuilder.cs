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
    /// 배치는 UI 와이어프레임(12/11, 4·5·7·12·13·14·18p)을 따르고, 색은 원래 아웃게임 색을 쓴다(와이어프레임 색은 구분용). 좌표는 1920x1080 기준.
    /// 프로토타입 동안은 이 스크립트로 다시 만들고, 알파부터는 화면별 프리팹으로 옮긴다(12/11 결정).
    /// Build Settings는 건드리지 않는다(팀 합의 뒤 따로).
    /// </summary>
    public static class OutgameSceneBuilder
    {
        // 대기실 캐릭터 동작: 서 있기(인게임과 같은 클립), 들어올 때 인사, 준비할 때 환호
        private const string IdleClipPath = "Assets/_Project/Features/Player/Resources/Player/Animations/505 Survival Mocap - UE5/IP/Idle/IP_idle_normal.anim";
        private const string SocialClipDir = "Assets/Kevin Iglesias/Human Animations/Animations/Male/Social/";
        private const string GreetClipPath = SocialClipDir + "Conversation/HumanM@HandWave01.fbx";
        private const string ReadyClipPath = SocialClipDir + "Emotions/HumanM@Cheer01.fbx";

        private const string BlankMapPath = "Assets/_Project/Features/Outgame/UI/Art/BlankMap.png";
        private const string LockIconPath = "Assets/_Project/Features/Outgame/UI/Art/LockIcon.png";
        private const string ScenePath = "Assets/_Project/Scenes/Main/Outgame.unity";
        private const string FontPath = "Assets/_Project/Shared/Art/Fonts/Pretendard/public/static/Pretendard-Regular.otf";
        private const string BoldFontPath = "Assets/_Project/Shared/Art/Fonts/Pretendard/public/static/Pretendard-Bold.otf";

        // 원래 아웃게임 색(임시 로비와 같음). 와이어프레임 색은 구분용이라 따르지 않는다.
        private static readonly Color Background = new Color(.035f, .05f, .05f, 1f);
        private static readonly Color PanelColor = new Color(.07f, .1f, .1f, .94f);
        private static readonly Color RowColor = new Color(.11f, .15f, .14f, 1f);
        private static readonly Color ButtonColor = new Color(.15f, .2f, .19f, 1f);
        private static readonly Color Accent = new Color(.93f, .76f, .42f, 1f);
        private static readonly Color AccentText = new Color(.12f, .09f, .04f, 1f);
        private static readonly Color Muted = new Color(1f, 1f, 1f, .55f);
        // 양피지 지도 위 글자색(짙은 갈색)
        private static readonly Color MapInk = new Color(.29f, .2f, .11f, 1f);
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
            PlaceBackdrop(camera, flow);
            PlaceMapPreview();

            BuildUi(flow);

            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"아웃게임 씬을 만들었습니다: {ScenePath} (Build Settings에는 넣지 않았습니다. 개발용 화면은 F1)");
        }

        // 대기실 미니맵용 섬 지도 계산. 인게임 섬과 같은 설정·프로필을 연결해야 같은 지도가 나온다.
        private static void PlaceMapPreview()
        {
            var painter = new GameObject("IslandMapPreview").AddComponent<ProjectCE.Features.WorldGen.IslandMapPreviewPainter>();
            Wire(painter,
                ("_settings", AssetDatabase.LoadAssetAtPath<ProjectCE.Features.WorldGen.IslandSeedSettings>(TitleBackdropBuilder.SettingsPath)),
                ("_profile", AssetDatabase.LoadAssetAtPath<ProjectCE.Features.WorldGen.IslandBiomeProfile>(TitleBackdropBuilder.ProfilePath)));
        }

        // 구워 둔 타이틀 배경(섬 일부)이 있으면 깔고 카메라를 그 자리에 둔다. 없으면 지금처럼 단색 배경.
        // 배경은 메뉴 ProjectCE/Outgame/Bake Title Backdrop으로 만든다(TitleBackdropBuilder).
        private static void PlaceBackdrop(Camera camera, OutgameFlow flow)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TitleBackdropBuilder.PrefabPath);
            if (prefab == null)
            {
                Debug.Log("[OutgameSceneBuilder] 타이틀 배경이 아직 없어 단색 배경을 씁니다. 메뉴 ProjectCE/Outgame/Bake Title Backdrop을 먼저 실행하면 섬이 배경으로 보입니다.");
                return;
            }

            var backdrop = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            var pose = backdrop.transform.Find(TitleBackdropBuilder.CameraPoseName);
            if (pose != null)
            {
                camera.transform.SetPositionAndRotation(pose.position, pose.rotation);
            }

            // 대기실에서는 캐릭터가 설 땅을 비추는 자리로 옮긴다.
            var stage = backdrop.transform.Find(TitleBackdropBuilder.LobbyStageName);
            var spots = new Transform[stage != null ? stage.childCount : 0];
            for (var i = 0; i < spots.Length; i++)
            {
                spots[i] = stage.GetChild(i);
            }

            var rig = camera.gameObject.AddComponent<OutgameCameraRig>();
            Wire(rig, ("_flow", flow), ("_titlePose", pose),
                ("_lobbyPose", backdrop.transform.Find(TitleBackdropBuilder.LobbyCameraPoseName)));
            WireArray(rig, "_lobbySpots", spots);
            PlaceLobbyCharacters(flow, rig);

            camera.clearFlags = CameraClearFlags.Skybox;
            camera.nearClipPlane = .3f;
            camera.farClipPlane = TitleBackdropBuilder.FarDistance;
            camera.fieldOfView = TitleBackdropBuilder.FieldOfView;
            EnablePostProcessing(camera);

            // 하늘·안개·주변광은 씬 설정이라, 저장 전에 한 번 적용해 둔다(Play하면 IslandAtmosphere가 다시 적용).
            var atmosphere = Object.FindFirstObjectByType<ProjectCE.Features.WorldGen.IslandAtmosphere>();
            if (atmosphere != null)
            {
                atmosphere.Apply();
            }
        }

        // 대기실 명단대로 캐릭터를 세우는 것. 모델은 실행 중에 만들고(CharacterModels), 동작 클립만 여기서 연결한다.
        private static void PlaceLobbyCharacters(OutgameFlow flow, OutgameCameraRig rig)
        {
            var characters = flow.gameObject.AddComponent<LobbyCharacters>();
            Wire(characters, ("_flow", flow), ("_rig", rig),
                ("_idle", LoadClip(IdleClipPath)), ("_greet", LoadClip(GreetClipPath)), ("_ready", LoadClip(ReadyClipPath)));
        }

        // .anim은 그대로, FBX는 안에 든 클립(미리보기용 제외)을 꺼낸다.
        private static AnimationClip LoadClip(string path)
        {
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__", System.StringComparison.Ordinal))
                {
                    return clip;
                }
            }

            Debug.LogWarning($"[OutgameSceneBuilder] 대기실 동작 클립을 찾지 못했습니다: {path}");
            return null;
        }

        // 환경 프리팹의 Global Volume(블룸·톤매핑)이 보이게 카메라 포스트프로세싱을 켠다. 이 어셈블리는 URP를 참조하지 않아 이름으로 찾는다.
        private static void EnablePostProcessing(Camera camera)
        {
            var type = System.Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
            if (type == null)
            {
                return;
            }

            var data = camera.GetComponent(type) ?? camera.gameObject.AddComponent(type);
            var so = new SerializedObject(data);
            var post = so.FindProperty("m_RenderPostProcessing");
            if (post != null)
            {
                post.boolValue = true;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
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

            // 화면 순서 = 그리는 순서. 팝업 화면(재설정, 로비 생성하기)은 뒤에 켜 두는 화면보다 아래에 둔다.
            var screens = MakePanel(root, "Screens", Color.clear, Stretch());
            LoginScreen(screens);
            PasswordResetScreen(screens);
            RegisterScreen(screens);
            NicknameScreen(screens);
            MainMenuScreen(screens);
            SettingsScreen(screens);
            JoinScreen(screens);
            CreateRoomScreen(screens);
            WaitingRoomScreen(screens);

            // ---- 모든 화면 위 ----
            // 알림 줄(와이어프레임의 "알림 팝업 위치"): 실패 문구, 섬에서 돌아온 이유
            var errorBar = MakePanel(root, "ErrorBar", new Color(.25f, .08f, .06f, .95f), Center(0, -405, 1215, 84));
            var errorText = MakeLabel(errorBar, "Text", "", 28, _font, Warning, TextAnchor.MiddleCenter, Stretch(24));
            var errorClose = MakeButton(errorBar, "CloseButton", "닫기", 22, ButtonColor, Color.white, Right(-12, 0, 96, 56));

            // 가입 완료(와이어프레임 13p): 복구 코드 한 번만
            var recovery = MakePanel(root, "RecoveryPopup", new Color(0f, 0f, 0f, .8f), Stretch());
            var recoveryBox = MakePanel(recovery, "Box", PanelColor, Center(0, 0, 560, 620));
            MakeLabel(recoveryBox, "Title", "가입 완료", 40, _font, Color.white, TextAnchor.MiddleCenter, Top(0, -24, 500, 60));
            MakeLabel(recoveryBox, "CodeLabel", "복구 코드", 30, _font, Muted, TextAnchor.MiddleLeft, Top(0, -100, 480, 44));
            var recoveryCode = MakeInput(recoveryBox, "Code", "", 36, Top(0, -150, 480, 88));
            recoveryCode.readOnly = true;
            recoveryCode.textComponent.alignment = TextAnchor.MiddleCenter;
            MakeLabel(recoveryBox, "Body", "이 코드는 한 번만\n표시됩니다.\n비밀번호를 잊었을 때\n필요하니 저장하세요.", 28, _font, Muted, TextAnchor.MiddleCenter, Top(0, -260, 480, 180));
            var recoveryConfirm = MakeButton(recoveryBox, "ConfirmButton", "확인", 34, Accent, AccentText, Bottom(0, 30, 480, 80));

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

        private static Button BackButton(RectTransform screen, string text) =>
            MakeButton(screen, "BackButton", text, 26, ButtonColor, Color.white, TopLeft(48, -48, 240, 64));

        // 입력칸 위에 작은 제목을 단 한 묶음(아이디, 비밀번호 …)
        private static InputField LabeledInput(RectTransform parent, string name, string label, float y, float width, int size = 30, bool password = false)
        {
            MakeLabel(parent, name + "Label", label, size, _font, Muted, TextAnchor.LowerLeft, Top(0, y, width, 44));
            var field = MakeInput(parent, name, "", size, Top(0, y - 46, width, 72));
            if (password) field.contentType = InputField.ContentType.Password;
            return field;
        }

        // 글자만 있는 버튼(회원가입, 비밀번호 재설정, ← 로그인으로)
        private static Button LinkButton(RectTransform parent, string name, string text, int size, Color color, Placement place)
        {
            var button = MakeButton(parent, name, text, size, new Color(1f, 1f, 1f, .001f), color, place);
            button.GetComponentInChildren<Text>().font = _font;
            return button;
        }

        // 와이어프레임 12p
        private static void LoginScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "LoginScreen");
            var logo = MakePanel(screen, "Logo", Color.clear, Center(0, 364, 1200, 270));
            MakeLabel(logo, "Text", "CAST EMBER", 110, _bold, Accent, TextAnchor.MiddleCenter, Stretch());

            var form = MakePanel(screen, "Form", PanelColor, Center(0, -77, 960, 500));
            MakeLabel(form, "Title", "로그인", 38, _font, Color.white, TextAnchor.MiddleCenter, Top(0, -20, 600, 56));
            var id = LabeledInput(form, "LoginIdInput", "아이디", -76, 690);
            var pw = LabeledInput(form, "PasswordInput", "비밀번호", -196, 690, password: true);
            var login = MakeButton(form, "LoginButton", "로그인", 34, Accent, AccentText, Top(0, -330, 400, 72));
            var register = LinkButton(form, "RegisterButton", "회원가입", 28, Color.white, Bottom(-90, 20, 160, 56));
            var forgot = LinkButton(form, "ForgotButton", "비밀번호 재설정", 28, Muted, Bottom(110, 20, 240, 56));
            Wire(screen.gameObject.AddComponent<LoginScreen>(),
                ("_loginId", id), ("_password", pw), ("_login", login), ("_register", register), ("_forgot", forgot));
        }

        // 와이어프레임 12p 오른쪽 팝업
        private static void PasswordResetScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "PasswordResetScreen");
            MakePanel(screen, "Blocker", new Color(0f, 0f, 0f, .35f), Stretch());

            var form = MakePanel(screen, "Form", PanelColor, Center(640, 200, 520, 600));
            MakeLabel(form, "Title", "비밀번호 재설정", 32, _font, Muted, TextAnchor.MiddleCenter, Top(0, -18, 460, 50));
            var id = LabeledInput(form, "LoginIdInput", "아이디", -66, 440, 24);
            var code = LabeledInput(form, "RecoveryCodeInput", "복구 코드", -186, 440, 24);
            var pw = LabeledInput(form, "NewPasswordInput", "새 비밀번호", -306, 440, 24, password: true);
            var reset = MakeButton(form, "ResetButton", "재설정", 30, Accent, AccentText, Bottom(0, 90, 440, 64));
            var back = LinkButton(form, "BackButton", "← 로그인으로", 24, Muted, Bottom(0, 24, 300, 50));

            var done = MakePanel(screen, "Done", PanelColor, Center(640, 200, 520, 600));
            MakeLabel(done, "Title", "비밀번호 재설정", 32, _font, Muted, TextAnchor.MiddleCenter, Top(0, -18, 460, 50));
            MakeLabel(done, "Body", "비밀번호를 바꿨어요.\n새 복구 코드예요. 예전 코드는\n이제 쓸 수 없으니 꼭 저장하세요.", 26, _font, Muted, TextAnchor.MiddleCenter, Top(0, -90, 460, 130));
            var newCode = MakeInput(done, "NewCode", "", 32, Center(0, 0, 440, 80));
            newCode.readOnly = true;
            newCode.textComponent.alignment = TextAnchor.MiddleCenter;
            var doneButton = MakeButton(done, "DoneButton", "확인 → 로그인으로", 28, Accent, AccentText, Bottom(0, 30, 440, 72));
            done.gameObject.SetActive(false);

            Wire(screen.gameObject.AddComponent<PasswordResetScreen>(),
                ("_form", form.gameObject), ("_loginId", id), ("_recoveryCode", code), ("_newPassword", pw), ("_reset", reset), ("_back", back),
                ("_done", done.gameObject), ("_newCode", newCode), ("_doneButton", doneButton));
        }

        // 와이어프레임 13p
        private static void RegisterScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "RegisterScreen");
            var form = MakePanel(screen, "Form", PanelColor, Center(0, 50, 700, 640));
            MakeLabel(form, "Title", "회원가입", 38, _font, Color.white, TextAnchor.MiddleCenter, Top(0, -30, 500, 56));
            var id = LabeledInput(form, "LoginIdInput", "아이디", -90, 440, 28);
            var pw = LabeledInput(form, "PasswordInput", "비밀번호", -190, 440, 28, password: true);
            var confirm = LabeledInput(form, "PasswordConfirmInput", "비밀번호 확인", -290, 440, 28, password: true);
            var register = MakeButton(form, "RegisterButton", "가입하기", 34, Accent, AccentText, Top(0, -440, 440, 72));
            var back = LinkButton(form, "BackButton", "← 로그인으로", 28, Muted, Bottom(0, 24, 300, 56));
            Wire(screen.gameObject.AddComponent<RegisterScreen>(),
                ("_loginId", id), ("_password", pw), ("_passwordConfirm", confirm), ("_register", register), ("_back", back));
        }

        // 와이어프레임 14p
        private static void NicknameScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "NicknameScreen");
            MakeLabel(screen, "Header", "닉네임을 정해 주세요", 52, _bold, Color.white, TextAnchor.MiddleCenter, Top(0, -60, 1200, 80));

            var form = MakePanel(screen, "Form", PanelColor, Center(0, -45, 775, 390));
            var nickname = MakeInput(form, "NicknameInput", "닉네임", 32, Top(0, -50, 655, 78));
            nickname.characterLimit = 16;
            MakeLabel(form, "Rule", NicknameTexts.Rule, 24, _font, Muted, TextAnchor.MiddleCenter, Top(0, -142, 655, 40));
            var status = MakeLabel(form, "Status", "", 24, _font, Color.white, TextAnchor.MiddleCenter, Top(0, -190, 590, 46));
            var confirm = MakeButton(form, "ConfirmButton", "확인", 34, Accent, AccentText, Bottom(-168, 36, 322, 92));
            var cancel = MakeButton(form, "CancelButton", "취소", 34, ButtonColor, Color.white, Bottom(168, 36, 322, 92));

            // 막 가입한 계정만: 복구 코드를 오른쪽에 한 번 더(닉네임을 정하면 사라짐)
            var recovery = MakePanel(screen, "RecoveryCode", PanelColor, Center(661, 266, 500, 171));
            MakeLabel(recovery, "Label", "복구 코드", 30, _font, Muted, TextAnchor.MiddleLeft, Top(0, -10, 460, 44));
            var code = MakeInput(recovery, "Code", "", 34, Bottom(0, 16, 460, 80));
            code.readOnly = true;
            code.textComponent.alignment = TextAnchor.MiddleCenter;
            MakeLabel(recovery, "Note", "비밀번호를 잊었을 때 필요해요. 꼭 저장하세요.", 22, _font, Muted, TextAnchor.UpperRight, Make(new Vector2(1f, 0f), new Vector2(1f, 1f), 0, -10, 500, 40));
            recovery.gameObject.SetActive(false);

            Wire(screen.gameObject.AddComponent<NicknameScreen>(),
                ("_nickname", nickname), ("_status", status), ("_confirm", confirm), ("_cancel", cancel),
                ("_recoveryPanel", recovery.gameObject), ("_recoveryCode", code));
        }

        // 와이어프레임 7p
        // 타이틀 오른쪽 메뉴 칸(1920x1080 기준, 화면 가운데에서 잰 값)
        private const float MenuWidth = 470f;
        private const float MenuHeight = 92f;
        private const float MenuX = 960f - 174f - MenuWidth / 2f;
        private const float MenuStep = 124f;

        private static void MainMenuScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "MainMenuScreen");
            // 오른쪽 한 줄 메뉴: 모두 같은 가로 위치·폭(오른쪽 여백 174, 와이어프레임의 게임종료 위치)과 같은 간격.
            // 게임종료만 아래로 띄운다(같은 줄, 간격만 더 둠). 왼쪽은 나중에 배경(섬)이 보일 자리라 비워 둔다.
            const float x = MenuX, w = MenuWidth, h = MenuHeight;
            // 닉네임 칸 = 버튼. 누르면 닉네임 바꾸기 창.
            var nicknameButton = MakeButton(screen, "NicknameButton", "닉네임", 56, PanelColor, Accent, Center(x, 300, w, 220));
            var nickname = nicknameButton.GetComponentInChildren<Text>();
            MakeLabel(nicknameButton.transform, "Hint", "눌러서 바꾸기", 22, _font, Muted, TextAnchor.LowerCenter, Bottom(0, 14, w, 34));
            var play = MakeButton(screen, "PlayButton", "플레이", 34, Accent, AccentText, Center(x, 120, w, h));
            var settings = MakeButton(screen, "SettingsButton", "설정", 34, ButtonColor, Color.white, Center(x, 120 - MenuStep, w, h));
            var logout = MakeButton(screen, "LogoutButton", "로그아웃", 34, ButtonColor, Color.white, Center(x, 120 - MenuStep * 2, w, h));
            var quit = MakeButton(screen, "QuitButton", "게임종료", 34, ButtonColor, Color.white, Center(x, 120 - MenuStep * 4, w, h));
            // 닉네임 바꾸기 창(처음 닉네임 정하기 화면과 같은 모양)
            var popup = MakePanel(screen, "RenamePopup", new Color(0f, 0f, 0f, .7f), Stretch());
            var form = MakePanel(popup, "Form", PanelColor, Center(0, 0, 775, 470));
            MakeLabel(form, "Title", "닉네임 바꾸기", 40, _bold, Color.white, TextAnchor.MiddleCenter, Top(0, -30, 655, 56));
            var input = MakeInput(form, "NicknameInput", "새 닉네임", 32, Top(0, -110, 655, 78));
            input.characterLimit = 16;
            MakeLabel(form, "Rule", NicknameTexts.Rule, 24, _font, Muted, TextAnchor.MiddleCenter, Top(0, -202, 655, 40));
            var status = MakeLabel(form, "Status", "", 24, _font, Color.white, TextAnchor.MiddleCenter, Top(0, -250, 655, 46));
            var confirm = MakeButton(form, "RenameButton", "바꾸기", 34, Accent, AccentText, Bottom(-168, 36, 322, 92));
            var cancel = MakeButton(form, "CancelButton", "취소", 34, ButtonColor, Color.white, Bottom(168, 36, 322, 92));
            popup.gameObject.SetActive(false);

            Wire(screen.gameObject.AddComponent<MainMenuScreen>(),
                ("_nickname", nickname), ("_nicknameButton", nicknameButton), ("_play", play), ("_settings", settings), ("_logout", logout), ("_quit", quit),
                ("_renamePopup", popup.gameObject), ("_renameInput", input), ("_renameStatus", status), ("_renameConfirm", confirm), ("_renameCancel", cancel));
        }

        private static void SettingsScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "SettingsScreen");
            MakeLabel(screen, "Header", "설정", 56, _bold, Color.white, TextAnchor.MiddleCenter, Top(0, -70, 1200, 80));
            var back = BackButton(screen, "← 타이틀");

            // 닉네임 바꾸기는 타이틀의 닉네임을 누르면 뜨는 창으로 옮겼다.
            var del = MakePanel(screen, "DeleteSection", PanelColor, Center(0, -40, 760, 520));
            MakeLabel(del, "Title", "계정 삭제", 34, _bold, Color.white, TextAnchor.MiddleLeft, Top(0, -30, 680, 50));
            MakeLabel(del, "Body", "계정과 내 섬(클라우드 저장본 포함)이 지워져요.", 24, _font, Muted, TextAnchor.MiddleLeft, Top(0, -88, 680, 40));
            var password = MakeInput(del, "PasswordInput", "비밀번호", 30, Top(0, -150, 680, 72));
            password.contentType = InputField.ContentType.Password;
            var hint = MakeLabel(del, "Hint", "", 24, _font, Warning, TextAnchor.MiddleLeft, Top(0, -240, 680, 70));
            var delete = MakeButton(del, "DeleteButton", "계정 삭제", 28, Danger, Color.white, Bottom(0, 40, 680, 80));

            Wire(screen.gameObject.AddComponent<SettingsScreen>(),
                ("_password", password), ("_delete", delete), ("_deleteHint", hint), ("_back", back));
        }

        // 플레이 로비 표의 칸(왼쪽 x, 폭). 머리줄과 방 줄이 같이 쓴다.
        private static readonly (string Name, string Title, float X, float W)[] LobbyColumns =
        {
            ("Name", "방 이름", 26, 320),
            ("Host", "방장", 356, 210),
            ("Access", "공개", 580, 150),
            ("Players", "인원", 747, 130),
            ("Days", "버틴 일수", 891, 160),
            ("State", "상태", 1069, 140),
        };

        // 와이어프레임 18p
        private static void JoinScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "JoinScreen");
            var frame = MakePanel(screen, "Frame", PanelColor, Center(0, -20, 1600, 845));
            var back = MakeButton(frame, "BackButton", "뒤로", 34, ButtonColor, Color.white, TopLeft(30, -30, 200, 80));
            MakeLabel(frame, "Title", "싱글/멀티플레이", 60, _bold, Color.white, TextAnchor.MiddleCenter, Top(0, -25, 900, 90));
            var create = MakeButton(frame, "CreateButton", "로비 생성하기", 36, Accent, AccentText, Make(new Vector2(1f, 1f), new Vector2(1f, 1f), -30, -30, 360, 80));

            var header = MakePanel(frame, "Header", RowColor, Top(0, -150, 1540, 50));
            foreach (var column in LobbyColumns)
            {
                MakeLabel(header, column.Name, column.Title, 26, _font, Color.white, TextAnchor.MiddleLeft, Left(column.X, 0, column.W, 44));
            }

            var list = ScrollList(frame, "RoomList", Top(0, -210, 1540, 605), out var content);
            list.GetComponent<Image>().color = Color.clear;
            var row = RoomRow(content);
            var empty = MakePanel(list, "Empty", Color.clear, Stretch());
            MakeLabel(empty, "Text", "참가할 수 있는 방이 없습니다.\n[로비 생성하기]로 직접 만들 수 있습니다.", 30, _font, Muted, TextAnchor.MiddleCenter, Stretch());

            // 비공개 방 비밀번호 팝업
            var popup = MakePanel(screen, "PasswordPopup", new Color(0f, 0f, 0f, .35f), Stretch());
            var box = MakePanel(popup, "Box", RowColor, Center(540, -250, 560, 290));
            MakeLabel(box, "Title", "비밀번호 입력", 30, _font, Color.white, TextAnchor.MiddleCenter, Top(0, -16, 500, 46));
            var password = MakeInput(box, "PasswordInput", "비밀번호", 26, Top(0, -70, 500, 64));
            password.contentType = InputField.ContentType.Password;
            var messageBar = MakePanel(box, "Message", Color.clear, Top(0, -146, 530, 44));
            var message = MakeLabel(messageBar, "Text", "", 22, _bold, Warning, TextAnchor.MiddleCenter, Stretch(8));
            var cancel = MakeButton(box, "CancelButton", "취소", 26, ButtonColor, Color.white, Bottom(-120, 18, 210, 56));
            var joinButton = MakeButton(box, "JoinButton", "확인", 26, Accent, AccentText, Bottom(120, 18, 210, 56));
            popup.gameObject.SetActive(false);

            Wire(screen.gameObject.AddComponent<JoinScreen>(),
                ("_back", back), ("_create", create), ("_list", content), ("_rowTemplate", row), ("_empty", empty.gameObject),
                ("_passwordPopup", popup.gameObject), ("_password", password), ("_passwordMessage", message),
                ("_passwordJoin", joinButton), ("_passwordCancel", cancel));
        }

        private static RoomRowView RoomRow(RectTransform content)
        {
            var row = MakeButton(content, "RoomRowTemplate", "", 1, RowColor, Color.white, default);
            Object.DestroyImmediate(row.GetComponentInChildren<Text>().gameObject);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 62;
            var rect = row.GetComponent<RectTransform>();
            var labels = new Text[LobbyColumns.Length];
            for (var i = 0; i < LobbyColumns.Length; i++)
            {
                var column = LobbyColumns[i];
                labels[i] = MakeLabel(rect, column.Name, column.Title, 28, _font, Color.white, TextAnchor.MiddleLeft, Left(column.X, 0, column.W, 50));
            }

            var badge = MakePanel(rect, "JoinedBadge", Color.clear, Left(1217, 0, 300, 42));
            var joined = MakeLabel(badge, "Text", "참가한 섬", 24, _font, Accent, TextAnchor.MiddleCenter, Stretch());

            var component = row.gameObject.AddComponent<RoomRowView>();
            Wire(component, ("_join", row), ("_name", labels[0]), ("_host", labels[1]), ("_access", labels[2]), ("_players", labels[3]),
                ("_days", labels[4]), ("_state", labels[5]), ("_joinedBadge", badge.gameObject), ("_joined", joined));
            row.gameObject.SetActive(false);
            return component;
        }

        // 와이어프레임 4p (플레이 로비 위 팝업)
        private static void CreateRoomScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "CreateRoomScreen");
            MakePanel(screen, "Dim", new Color(0f, 0f, 0f, .75f), Stretch());
            var box = MakePanel(screen, "Box", PanelColor, Center(0, 0, 1400, 860));

            var slots = new WorldRowView[CreateRoomStep.MaxWorlds];
            var slotX = new[] { -479f, 0f, 479f };
            for (var i = 0; i < slots.Length; i++)
            {
                slots[i] = WorldSlot(box, i, slotX[i]);
            }

            var roomName = MakeInput(box, "RoomNameInput", "방 이름", 30, Center(0, -70, 1260, 64));
            var access = MakeButton(box, "AccessButton", "공개", 32, ButtonColor, Color.white, Center(-460, -180, 340, 72));
            var password = MakeInput(box, "PasswordInput", "비밀번호 (비공개로 할 때 활성화)", 28, Center(180, -180, 900, 72));
            password.contentType = InputField.ContentType.Password;
            var create = MakeButton(box, "CreateButton", "만들기", 34, Accent, AccentText, Center(-325, -330, 610, 100));
            var cancel = MakeButton(box, "CancelButton", "취소", 34, ButtonColor, Color.white, Center(325, -330, 610, 100));

            Wire(screen.gameObject.AddComponent<CreateRoomScreen>(),
                ("_roomName", roomName), ("_access", access), ("_password", password), ("_create", create), ("_cancel", cancel));
            WireArray(screen.GetComponent<CreateRoomScreen>(), "_slots", slots);
        }

        // 내 섬 한 칸: 노란 카드(누르면 고르기 / 빈 칸이면 새 섬), 오른쪽 위 X(삭제), 카드 아래 정보 세 줄
        private static WorldRowView WorldSlot(RectTransform box, int index, float x)
        {
            var slot = MakePanel(box, $"WorldSlot{index + 1}", Color.clear, Center(x, 190, 330, 400));
            var mark = MakePanel(slot, "SelectedMark", Accent, Top(0, 6, 322, 245));
            mark.GetComponent<Image>().raycastTarget = false;
            var card = MakeButton(slot, "Card", "", 1, RowColor, Color.white, Top(0, 0, 302, 233));
            Object.DestroyImmediate(card.GetComponentInChildren<Text>().gameObject);
            var cardRect = card.GetComponent<RectTransform>();
            var empty = MakePanel(cardRect, "Empty", Color.clear, Stretch());
            MakeLabel(empty, "Text", "+ 새 섬", 36, _bold, Muted, TextAnchor.MiddleCenter, Stretch());

            var filled = MakePanel(slot, "Info", Color.clear, Top(0, -240, 330, 160));
            var name = MakeLabel(filled, "Name", "섬 1  20XX-XX-XX", 28, _font, Color.white, TextAnchor.UpperLeft, Top(0, -6, 320, 40));
            var detail = MakeLabel(filled, "Detail", "00:00:00\n최대 버틴 일차 0일", 28, _font, Color.white, TextAnchor.UpperLeft, Top(0, -46, 320, 100));

            var delete = MakeButton(slot, "DeleteButton", "X", 34, Danger, Color.white, Make(new Vector2(.5f, 1f), new Vector2(.5f, .5f), 151, -16, 82, 82));

            var component = slot.gameObject.AddComponent<WorldRowView>();
            Wire(component, ("_select", card), ("_selectedMark", mark.gameObject), ("_filled", filled.gameObject), ("_empty", empty.gameObject),
                ("_name", name), ("_detail", detail), ("_delete", delete));
            mark.gameObject.SetActive(false);
            return component;
        }

        // 와이어프레임 5p
        private static void WaitingRoomScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "WaitingRoomScreen");
            // 틀은 비워 뒤의 땅(대기실 카메라)이 보이게 한다. 자리 칸 아래에 캐릭터가 선다(LobbyCharacters).
            var frame = MakePanel(screen, "Frame", Color.clear, Center(0, -10, 1820, 1000));
            MakePanel(frame, "Header", PanelColor, TopLeft(30, -24, 930, 130));
            var title = MakeLabel(frame, "Title", "방 이름", 40, _font, Color.white, TextAnchor.MiddleLeft, TopLeft(56, -40, 900, 56));
            var count = MakeLabel(frame, "Count", "참가자 0 / 4", 28, _font, Muted, TextAnchor.MiddleLeft, TopLeft(56, -96, 600, 40));
            var accessBadge = MakePanel(frame, "Access", RowColor, Make(new Vector2(1f, 1f), new Vector2(1f, 1f), -56, -40, 200, 70));
            var access = MakeLabel(accessBadge, "Text", "공개", 32, _font, Muted, TextAnchor.MiddleCenter, Stretch());

            // 자리 4칸 + 미니맵 자리. 그 사이(와이어프레임의 "확장")는 알파에서 늘릴 자리라 비워 둔다. x는 틀 가운데 기준.
            var seatX = new[] { -759f, -543f, -327f, -111f };
            var seats = new SeatView[seatX.Length];
            for (var i = 0; i < seats.Length; i++)
            {
                seats[i] = Seat(frame, i, seatX[i]);
            }

            // 빈 지도 위에 내가 밝힌 곳을 겹쳐 그린다(WaitingRoomMap). 처음 가는 섬이면 자물쇠.
            var minimap = MakePanel(frame, "Minimap", Color.clear, Center(624, 103, 460, 514));
            var blankMap = minimap.gameObject.AddComponent<RawImage>();
            blankMap.raycastTarget = false;
            blankMap.texture = AssetDatabase.LoadAssetAtPath<Texture2D>(BlankMapPath);
            if (blankMap.texture == null)
            {
                blankMap.color = RowColor;
                Debug.LogWarning($"[OutgameSceneBuilder] 빈 지도 그림을 찾지 못했습니다: {BlankMapPath}");
            }

            var revealed = MakePanel(minimap, "Revealed", Color.clear, Center(0, 0, 410, 410)).gameObject.AddComponent<RawImage>();
            revealed.raycastTarget = false;
            revealed.enabled = false;
            var lockRoot = MakePanel(minimap, "Lock", Color.clear, Stretch());
            var lockIcon = MakePanel(lockRoot, "Icon", Color.clear, Center(0, 30, 130, 160)).gameObject.AddComponent<RawImage>();
            lockIcon.raycastTarget = false;
            lockIcon.texture = AssetDatabase.LoadAssetAtPath<Texture2D>(LockIconPath);
            MakeLabel(lockRoot, "Text", "아직 가 보지 않은 섬", 28, _font, MapInk, TextAnchor.MiddleCenter, Center(0, -90, 400, 44));
            lockRoot.gameObject.SetActive(false);
            var mapStatus = MakeLabel(minimap, "Status", "", 26, _font, MapInk, TextAnchor.MiddleCenter, Center(0, 0, 400, 44));
            var map = minimap.gameObject.AddComponent<WaitingRoomMap>();
            Wire(map, ("_revealed", revealed), ("_lock", lockRoot.gameObject), ("_status", mapStatus));

            var leave = MakeButton(frame, "LeaveButton", "나가기", 40, ButtonColor, Color.white, Bottom(-737, 40, 234, 110));
            var hint = MakeLabel(frame, "Hint", "전원이 준비해야 출발할 수 있습니다", 30, _font, Muted, TextAnchor.MiddleCenter, Bottom(20, 70, 660, 50));
            var wardrobeButton = MakeButton(frame, "WardrobeButton", "옷 고르기", 36, ButtonColor, Color.white, Bottom(-480, 40, 234, 110));
            var start = MakeButton(frame, "StartButton", "출발", 44, Accent, AccentText, Bottom(694, 40, 320, 110));
            var ready = MakeButton(frame, "ReadyButton", "준비", 44, ButtonColor, Color.white, Bottom(694, 40, 320, 110));

            var wardrobe = Wardrobe(frame);

            var launching = MakePanel(screen, "Launching", new Color(0f, 0f, 0f, .8f), Stretch());
            MakeLabel(launching, "Text", "섬으로 넘어가는 중…", 44, _bold, Color.white, TextAnchor.MiddleCenter, Stretch());
            launching.gameObject.SetActive(false);

            Wire(screen.gameObject.AddComponent<WaitingRoomScreen>(),
                ("_title", title), ("_count", count), ("_access", access), ("_hint", hint),
                ("_leave", leave), ("_start", start), ("_ready", ready), ("_launching", launching.gameObject), ("_map", map),
                ("_wardrobeButton", wardrobeButton), ("_wardrobe", wardrobe));
            WireArray(screen.GetComponent<WaitingRoomScreen>(), "_seats", seats);
        }

        // 옷 고르기 창: 부위마다 한 줄. 지도 자리 위에 떠서 왼쪽 캐릭터를 가리지 않는다. 칸은 실행 중에 옷 목록대로 채운다(WardrobePanel).
        private static WardrobePanel Wardrobe(RectTransform frame)
        {
            var box = MakePanel(frame, "Wardrobe", new Color(PanelColor.r, PanelColor.g, PanelColor.b, 1f), Center(440, 55, 900, 640));
            MakeLabel(box, "Title", "옷 고르기", 36, _bold, Color.white, TextAnchor.MiddleLeft, TopLeft(30, -18, 500, 56));
            var close = MakeButton(box, "CloseButton", "닫기", 28, ButtonColor, Color.white, Make(new Vector2(1f, 1f), new Vector2(1f, 1f), -24, -18, 130, 56));

            var titles = new[] { "모자", "셔츠", "바지", "신발" };
            var rows = new RectTransform[titles.Length];
            for (var i = 0; i < titles.Length; i++)
            {
                var y = -92 - i * 122;
                MakeLabel(box, $"Label{i + 1}", titles[i], 28, _font, Muted, TextAnchor.MiddleLeft, TopLeft(30, y, 90, 112));
                rows[i] = MakePanel(box, $"Row{i + 1}", Color.clear, TopLeft(124, y, 752, 112));
                // 옷이 늘면 칸 너비를 나눠 갖는다.
                var layout = rows[i].gameObject.AddComponent<HorizontalLayoutGroup>();
                layout.spacing = 8;
                layout.childControlWidth = true;
                layout.childControlHeight = true;
                layout.childForceExpandWidth = true;
                layout.childForceExpandHeight = true;
            }

            var status = MakeLabel(box, "Status", "", 24, _font, Muted, TextAnchor.MiddleLeft, TopLeft(30, -586, 840, 40));

            var cellButton = MakeButton(box, "CellTemplate", "", 22, ButtonColor, Color.white, TopLeft(0, 0, 144, 112));
            var cellRect = (RectTransform)cellButton.transform;
            var icon = MakePanel(cellRect, "Icon", Color.clear, Top(0, -3, 78, 78)).gameObject.AddComponent<RawImage>();
            icon.raycastTarget = false;
            var cellName = cellButton.GetComponentInChildren<Text>(true);
            cellName.font = _font;
            Place((RectTransform)cellName.transform, Bottom(0, 1, 140, 30));
            var cell = cellButton.gameObject.AddComponent<CosmeticCell>();
            Wire(cell, ("_button", cellButton), ("_icon", icon), ("_name", cellName));
            cellButton.gameObject.SetActive(false);

            var panel = box.gameObject.AddComponent<WardrobePanel>();
            Wire(panel, ("_template", cell), ("_status", status), ("_close", close));
            WireArray(panel, "_rows", rows);
            box.gameObject.SetActive(false);
            return panel;
        }

        // 자리 하나: 닉네임, 상태 표시, 캐릭터가 보일 빈 곳, 자리 번호. 비면 "빈 자리" 칸.
        private static SeatView Seat(RectTransform frame, int index, float x)
        {
            var seat = MakePanel(frame, $"Seat{index + 1}", Color.clear, Center(x, 40, 190, 640));
            var filled = MakePanel(seat, "Filled", Color.clear, Stretch());
            var nameBox = MakePanel(filled, "Name", RowColor, Top(0, 0, 190, 64));
            var name = MakeLabel(nameBox, "Text", "플레이어", 28, _font, Color.white, TextAnchor.MiddleCenter, Stretch(4));
            var badge = MakePanel(filled, "Badge", RowColor, Top(0, -78, 190, 56));
            var badgeText = MakeLabel(badge, "Text", "준비 중", 28, _font, Color.white, TextAnchor.MiddleCenter, Stretch());
            // 이 아래는 비워 둔다. 뒤의 땅에 선 캐릭터(LobbyCharacters)가 보이는 자리.
            var number = MakeLabel(seat, "Number", "1", 30, _font, Color.white, TextAnchor.MiddleCenter, Bottom(0, 0, 190, 50));

            var empty = MakePanel(seat, "Empty", new Color(RowColor.r, RowColor.g, RowColor.b, .6f), Stretch());
            MakeLabel(empty, "Text", "빈 자리", 30, _font, Muted, TextAnchor.MiddleCenter, Stretch());
            empty.gameObject.SetActive(false);

            var component = seat.gameObject.AddComponent<SeatView>();
            Wire(component, ("_filled", filled.gameObject), ("_empty", empty.gameObject), ("_name", name),
                ("_badge", badge.GetComponent<Image>()), ("_badgeText", badgeText), ("_number", number));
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
            // 마우스를 올리면 주황 테두리(와이어프레임 7p)
            rect.gameObject.AddComponent<HoverOutline>();
            return button;
        }

        private static void WireArray<T>(Object target, string name, T[] values) where T : Object
        {
            var so = new SerializedObject(target);
            var property = so.FindProperty(name);
            if (property == null)
            {
                Debug.LogError($"[OutgameSceneBuilder] {target.GetType().Name}에 {name} 칸이 없습니다.");
                return;
            }

            property.arraySize = values.Length;
            for (var i = 0; i < values.Length; i++)
            {
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }

            so.ApplyModifiedPropertiesWithoutUndo();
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
