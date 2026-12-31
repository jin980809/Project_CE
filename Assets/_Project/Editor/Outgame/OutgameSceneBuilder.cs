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
        private const string FontPath = "Assets/_Project/Shared/Resources/Shared/Fonts/Pretendard-Regular.otf";
        private const string BoldFontPath = "Assets/_Project/Shared/Resources/Shared/Fonts/Pretendard-Bold.otf";
        // 나무 판자에 새긴 글씨는 획이 두꺼워야 홈처럼 보여서 가장 굵은 글꼴을 쓴다(12-21).
        private const string CarvedFontPath = "Assets/_Project/Shared/Art/Fonts/Pretendard/public/static/Pretendard-Black.otf";

        // 원래 아웃게임 색(임시 로비와 같음). 와이어프레임 색은 구분용이라 따르지 않는다.
        private static readonly Color Background = new Color(.05f, .035f, .025f, 1f);
        private static readonly Color PanelColor = new Color(.16f, .1f, .06f, .94f);
        private static readonly Color RowColor = new Color(.2f, .13f, .08f, 1f);
        private static readonly Color ButtonColor = new Color(.26f, .17f, .1f, 1f);
        private static readonly Color Accent = new Color(.93f, .76f, .42f, 1f);
        private static readonly Color AccentText = new Color(.12f, .09f, .04f, 1f);
        private static readonly Color Muted = new Color(1f, 1f, 1f, .8f);
        // 양피지 지도 위 글자색(짙은 갈색)
        private static readonly Color MapInk = new Color(.29f, .2f, .11f, 1f);
        private static readonly Color Warning = new Color(1f, .62f, .45f, 1f);
        private static readonly Color Danger = new Color(.55f, .18f, .14f, 1f);

        // 아웃게임 그림: 양피지·나무 패널, 나무판 버튼, 입력칸, 구명환, 로고.
        // 12-22 피드백 "청록 천이 깬다": 청록 천·판자·방수포를 인게임과 같은 갈색 뗏목 나무 그림으로 바꿨다.
        private const string ArtDir = "Assets/_Project/Features/Outgame/UI/Art/";
        private const string PaperPath = ArtDir + "Sheets/Paper.png";
        private const string WoodPanelPath = ArtDir + "Sheets/WoodPanel.png";
        private const string PlankOrangePath = ArtDir + "Surfaces/PlankPaint.png";
        // 짧은 버튼용. 긴 판자를 좁게 누르면 가운데에 이음새가 보여서 따로 둔다(12-22).
        private const string PlankOrangeShortPath = ArtDir + "Surfaces/PlankOrangeShort.png";
        private const string PlankWoodShortPath = ArtDir + "Surfaces/PlankWoodShort.png";
        private const string PlankWoodPath = ArtDir + "Surfaces/PlankWood.png";
        // 12-22: 칠 벗겨진 흰 판자(PlankWhite) 위에 크림색 네모를 덧대던 것을, 안쪽이 원래 밝은 입력칸 그림으로 바꿨다.
        private const string InputPlankPath = ArtDir + "Surfaces/InputPlank.png";
        private const string SeatSpotPath = ArtDir + "Objects/SeatSpot.png";
        private const string RowSlotPath = ArtDir + "Surfaces/RowSlot.png";
        private const string WoodCardPath = ArtDir + "Objects/WoodCard.png";
        private const string CardGlowPath = ArtDir + "Objects/CardGlow.png";
        private const string LifeRingPath = ArtDir + "Objects/LifeRing.png";
        private const string LogoPath = ArtDir + "Logo/Logo.png";

        // 양피지 위 글자색(짙은 갈색).
        private static readonly Color Ink = new Color(.24f, .16f, .08f, 1f);
        private static readonly Color InkMuted = new Color(.24f, .16f, .08f, .9f);
        private static readonly Color InkWarning = new Color(.72f, .16f, .1f, 1f);

        private static Font _font, _bold, _carved;
        private static Sprite _paper, _woodPanel, _plankOrange, _plankOrangeShort, _plankWood, _plankWoodShort, _inputPlank, _rowSlot, _woodCard, _cardGlow, _lifeRing, _logo, _seatSpot;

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
            _carved = AssetDatabase.LoadAssetAtPath<Font>(CarvedFontPath) ?? _bold;
            if (_font == null) Debug.LogWarning("[OutgameSceneBuilder] Pretendard 폰트를 찾지 못해 기본 폰트를 씁니다: " + FontPath);
            LoadArt();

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
            // 알림 줄은 나무 판자.
            // 12-21 피드백: 맨 아래(-405)에 있으면 로그인 폼 아래 회원가입·비밀번호 재설정을 가려서 로그인 버튼 아래 빈 곳으로 올렸다.
            // 12-31 피드백: 로그인 버튼과 회원가입·비밀번호 재설정 글자의 한가운데(-270)로 내렸다. 폭은 문구 길이에 맞춰 NoticeBar가 바꾼다.
            var errorBar = PlankPanel(root, "ErrorBar", Center(0, -270, 1215, 110));
            // 글자는 닫기 버튼 왼쪽까지만. 가장 긴 폭으로도 넘치면 줄을 바꾸고 글자를 줄인다.
            var errorText = MakeLabel(errorBar, "Text", "", 28, _bold, new Color(1f, .9f, .74f, 1f), TextAnchor.MiddleCenter, new Placement
            {
                AnchorMin = Vector2.zero, AnchorMax = Vector2.one, Pivot = new Vector2(.5f, .5f),
                Position = new Vector2(-55f, 0f), Size = new Vector2(-198f, -24f), Set = true,
            });
            errorText.resizeTextForBestFit = true;
            errorText.resizeTextMinSize = 18;
            errorText.resizeTextMaxSize = 28;
            errorText.verticalOverflow = VerticalWrapMode.Truncate;
            // 판자 오른쪽 끝은 비스듬히 갈라져 있어, 버튼이 삐져나와 보이지 않게 넉넉히 안으로 들인다(12-31 피드백).
            var errorClose = MakeButton(errorBar, "CloseButton", "닫기", 22, ButtonColor, Color.white, Right(-44, 0, 96, 56));
            var notice = errorBar.gameObject.AddComponent<NoticeBar>();
            Wire(notice,
                ("_plank", errorBar.GetComponent<Image>()), ("_text", errorText),
                ("_shortPlank", _plankWoodShort), ("_longPlank", _plankWood));

            // 가입 완료(와이어프레임 13p): 복구 코드 한 번만
            var recovery = MakePanel(root, "RecoveryPopup", new Color(0f, 0f, 0f, .8f), Stretch());
            var recoveryBox = PaperPanel(recovery, "Box", Center(0, 0, 680, 760));
            TitleBadge(recoveryBox, "가입 완료", 380);
            MakeLabel(recoveryBox, "CodeLabel", "복구 코드", 30, _font, Muted, TextAnchor.MiddleCenter, Top(0, -130, 480, 44));
            // 코드 19글자(4-4-4-4)가 나무 틀 안에 다 들어가는 폭과 글자 크기. 잘리면 옮겨 적을 수 없다.
            var recoveryCode = MakeInput(recoveryBox, "Code", "", 30, Top(0, -180, 580, 96));
            recoveryCode.readOnly = true;
            recoveryCode.textComponent.alignment = TextAnchor.MiddleCenter;
            MakeLabel(recoveryBox, "Body", "이 코드는 한 번만\n표시됩니다.\n비밀번호를 잊었을 때\n필요하니 저장하세요.", 28, _font, Muted, TextAnchor.MiddleCenter, Top(0, -300, 480, 180));
            var recoveryConfirm = MakeButton(recoveryBox, "ConfirmButton", "확인", 34, Accent, AccentText, Bottom(0, 100, 420, 90));

            var busy = MakePanel(root, "BusyOverlay", new Color(0f, 0f, 0f, .55f), Stretch());
            MakeLabel(busy, "Text", "잠시만요…", 36, _bold, Color.white, TextAnchor.MiddleCenter, Stretch());

            var view = canvasGo.AddComponent<OutgameView>();
            Wire(view,
                ("_flow", flow),
                ("_errorBar", errorBar.gameObject),
                ("_errorText", errorText),
                ("_notice", notice),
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

        // 입력칸 위에 작은 제목을 단 한 묶음(아이디, 비밀번호 …)
        private static InputField LabeledInput(RectTransform parent, string name, string label, float y, float width, int size = 30, bool password = false)
        {
            // 12-21 피드백: 흐린 제목이 양피지에서 안 보여서 진한 갈색 굵은 글씨로.
            MakeLabel(parent, name + "Label", label, size, _bold, Color.white, TextAnchor.LowerCenter, Top(0, y, width, 44));
            var field = MakeInput(parent, name, "", size, Top(0, y - 50, width, 84));
            if (password) field.contentType = InputField.ContentType.Password;
            return field;
        }

        // 글자만 있는 버튼(회원가입, 비밀번호 재설정, ← 로그인으로)
        private static Button LinkButton(RectTransform parent, string name, string text, int size, Color color, Placement place)
        {
            var button = MakeButton(parent, name, text, size, new Color(1f, 1f, 1f, .001f), color, place);
            var label = button.GetComponentInChildren<Text>();
            label.font = _font;
            // 양피지 위 글자 버튼은 짙은 갈색(버튼 안 글자는 MakeLabel이 바꾸지 않으므로 여기서).
            if (OnPaper(parent)) label.color = color == Muted ? InkMuted : Ink;
            return button;
        }

        // 네모 칸 + 글자. 글자를 눌러도 켜지고 꺼진다.
        private static Toggle CheckBox(RectTransform parent, string name, string text, Placement place)
        {
            // 거의 투명한 바탕: 줄 전체에서 눌리게.
            var root = MakePanel(parent, name, new Color(1f, 1f, 1f, .001f), place);
            var frame = MakePanel(root, "Box", Ink, Left(8, 0, 42, 42));
            var inside = MakePanel(frame, "Inside", new Color(.98f, .92f, .78f, 1f), Stretch(4));
            // 글자색은 부모에 Toggle이 붙기 전에 만들어야 양피지용 짙은 갈색이 된다(OnPaper).
            MakeLabel(root, "Label", text, 28, _bold, Color.white, TextAnchor.MiddleLeft, Left(64, 0, place.Size.x - 64, place.Size.y));
            var check = MakeLabel(inside, "Check", "V", 32, _bold, InkWarning, TextAnchor.MiddleCenter, Stretch());

            var toggle = root.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = inside.GetComponent<Image>();
            toggle.graphic = check;
            toggle.isOn = true;
            return toggle;
        }

        // 와이어프레임 12p
        private static void LoginScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "LoginScreen");
            // 시안 001: 왼쪽에 테이프 붙인 양피지 폼, 오른쪽 아래 "혼자 연습하기" 자리는 비워 둔다(기능 없음). 로고는 오른쪽 위.
            Logo(screen, Make(new Vector2(1f, 1f), new Vector2(1f, 1f), -80, -50, 620, 414));

            var form = PaperPanel(screen, "Form", Center(-520, -30, 720, 900));
            TitleBadge(form, "로그인");
            var id = LabeledInput(form, "LoginIdInput", "아이디", -170, 520);
            var pw = LabeledInput(form, "PasswordInput", "비밀번호", -320, 520, password: true);
            var remember = CheckBox(form, "RememberToggle", "자동 로그인", Top(0, -462, 260, 52));
            var login = MakeButton(form, "LoginButton", "로그인", 36, Accent, AccentText, Top(0, -520, 470, 96));
            var register = LinkButton(form, "RegisterButton", "회원가입", 28, Color.white, Bottom(-120, 90, 200, 56));
            var forgot = LinkButton(form, "ForgotButton", "비밀번호 재설정", 28, Muted, Bottom(120, 90, 260, 56));
            Wire(screen.gameObject.AddComponent<LoginScreen>(),
                ("_loginId", id), ("_password", pw), ("_remember", remember), ("_login", login), ("_register", register), ("_forgot", forgot));
        }

        // 와이어프레임 12p 오른쪽 팝업
        private static void PasswordResetScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "PasswordResetScreen");
            MakePanel(screen, "Blocker", new Color(0f, 0f, 0f, .35f), Stretch());

            // 시안 003: 로그인 폼과 같은 양피지.
            var form = PaperPanel(screen, "Form", Center(-520, -30, 720, 900));
            TitleBadge(form, "비밀번호 재설정", 470);
            var id = LabeledInput(form, "LoginIdInput", "아이디", -150, 520, 26);
            var code = LabeledInput(form, "RecoveryCodeInput", "복구 코드", -290, 520, 26);
            var pw = LabeledInput(form, "NewPasswordInput", "새 비밀번호", -430, 520, 26, password: true);
            var reset = MakeButton(form, "ResetButton", "재설정", 32, ButtonColor, Color.white, Bottom(0, 180, 470, 90));
            var back = MakeButton(form, "BackButton", "← 로그인으로", 26, ButtonColor, Color.white, Bottom(0, 80, 300, 72));

            var done = PaperPanel(screen, "Done", Center(-520, -30, 720, 900));
            TitleBadge(done, "비밀번호 재설정", 470);
            MakeLabel(done, "Body", "비밀번호를 바꿨어요.\n새 복구 코드예요. 예전 코드는\n이제 쓸 수 없으니 꼭 저장하세요.", 28, _font, Muted, TextAnchor.MiddleCenter, Top(0, -150, 560, 150));
            var newCode = MakeInput(done, "NewCode", "", 30, Center(0, 0, 600, 96));
            newCode.readOnly = true;
            newCode.textComponent.alignment = TextAnchor.MiddleCenter;
            var doneButton = MakeButton(done, "DoneButton", "확인 → 로그인으로", 30, Accent, AccentText, Bottom(0, 100, 520, 96));
            done.gameObject.SetActive(false);

            Wire(screen.gameObject.AddComponent<PasswordResetScreen>(),
                ("_form", form.gameObject), ("_loginId", id), ("_recoveryCode", code), ("_newPassword", pw), ("_reset", reset), ("_back", back),
                ("_done", done.gameObject), ("_newCode", newCode), ("_doneButton", doneButton));
        }

        // 와이어프레임 13p
        private static void RegisterScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "RegisterScreen");
            // 시안 002: 로그인 폼과 같은 자리·모양.
            var form = PaperPanel(screen, "Form", Center(-520, -30, 720, 900));
            TitleBadge(form, "회원가입");
            var id = LabeledInput(form, "LoginIdInput", "아이디", -150, 520, 28);
            var pw = LabeledInput(form, "PasswordInput", "비밀번호", -290, 520, 28, password: true);
            var confirm = LabeledInput(form, "PasswordConfirmInput", "비밀번호 확인", -430, 520, 28, password: true);
            var register = MakeButton(form, "RegisterButton", "가입하기", 34, Accent, AccentText, Bottom(0, 180, 470, 90));
            var back = MakeButton(form, "BackButton", "← 로그인으로", 26, ButtonColor, Color.white, Bottom(0, 80, 300, 72));
            Wire(screen.gameObject.AddComponent<RegisterScreen>(),
                ("_loginId", id), ("_password", pw), ("_passwordConfirm", confirm), ("_register", register), ("_back", back));
        }

        // 와이어프레임 14p
        private static void NicknameScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "NicknameScreen");
            // 시안 004: 양피지에 "닉네임 정하기" 판자, 규칙, 입력칸, [확인] [취소].
            var form = PaperPanel(screen, "Form", Center(-520, -30, 720, 760));
            TitleBadge(form, "닉네임 정하기");
            MakeLabel(form, "Rule", NicknameTexts.Rule, 26, _font, Muted, TextAnchor.MiddleCenter, Top(0, -150, 580, 44));
            var nickname = MakeInput(form, "NicknameInput", "닉네임", 32, Top(0, -210, 560, 96));
            nickname.characterLimit = 16;
            var status = MakeLabel(form, "Status", "", 26, _font, Color.white, TextAnchor.MiddleCenter, Top(0, -320, 560, 46));
            var confirm = MakeButton(form, "ConfirmButton", "확인", 34, Accent, AccentText, Bottom(0, 190, 380, 90));
            var cancel = MakeButton(form, "CancelButton", "취소", 30, ButtonColor, Color.white, Bottom(0, 90, 300, 76));

            // 막 가입한 계정만: 복구 코드를 오른쪽에 한 번 더(닉네임을 정하면 사라짐)
            var recovery = PaperPanel(screen, "RecoveryCode", Center(480, 200, 620, 340));
            MakeLabel(recovery, "Label", "복구 코드", 30, _font, Muted, TextAnchor.MiddleCenter, Top(0, -50, 460, 44));
            var code = MakeInput(recovery, "Code", "", 28, Bottom(0, 80, 550, 90));
            code.readOnly = true;
            code.textComponent.alignment = TextAnchor.MiddleCenter;
            MakeLabel(recovery, "Note", "비밀번호를 잊었을 때 필요해요. 꼭 저장하세요.", 22, _font, Muted, TextAnchor.MiddleCenter, Top(0, -104, 540, 40));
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
            // 시안 005: 왼쪽 위 닉네임 판자(누르면 닉네임 바꾸기), 오른쪽 위 로고, 그 아래 한 줄 메뉴.
            const float x = MenuX, w = MenuWidth, h = MenuHeight;
            var nicknameButton = MakeButton(screen, "NicknameButton", "닉네임", 32, ButtonColor, Color.white, TopLeft(40, -36, 400, 96));
            var nickname = nicknameButton.GetComponentInChildren<Text>();
            // 닉네임이 판자 양 끝 갈라진 곳까지 가지 않게 안쪽으로 들인다.
            Place((RectTransform)nickname.transform, new Placement
            {
                AnchorMin = Vector2.zero, AnchorMax = Vector2.one, Pivot = new Vector2(.5f, .5f),
                Position = new Vector2(0f, 2f), Size = new Vector2(-60f, -40f), Set = true,
            });
            Logo(screen, Make(new Vector2(1f, 1f), new Vector2(1f, 1f), -110, -30, 600, 400));
            var play = MakeButton(screen, "PlayButton", "플레이", 36, Accent, AccentText, Center(x, 70, w, h));
            var settings = MakeButton(screen, "SettingsButton", "설정", 32, ButtonColor, Color.white, Center(x, 70 - MenuStep, w * .86f, h * .9f));
            var logout = MakeButton(screen, "LogoutButton", "로그아웃", 32, ButtonColor, Color.white, Center(x, 70 - MenuStep * 2, w * .86f, h * .9f));
            var quit = MakeButton(screen, "QuitButton", "게임종료", 32, ButtonColor, Color.white, Center(x, 70 - MenuStep * 3, w * .86f, h * .9f));
            // 닉네임 바꾸기 창(처음 닉네임 정하기 화면과 같은 양피지)
            var popup = MakePanel(screen, "RenamePopup", new Color(0f, 0f, 0f, .7f), Stretch());
            var form = PaperPanel(popup, "Form", Center(0, 0, 760, 700));
            TitleBadge(form, "닉네임 바꾸기");
            MakeLabel(form, "Rule", NicknameTexts.Rule, 26, _font, Muted, TextAnchor.MiddleCenter, Top(0, -150, 600, 44));
            var input = MakeInput(form, "NicknameInput", "새 닉네임", 32, Top(0, -210, 580, 96));
            input.characterLimit = 16;
            var status = MakeLabel(form, "Status", "", 26, _font, Color.white, TextAnchor.MiddleCenter, Top(0, -320, 580, 46));
            var confirm = MakeButton(form, "RenameButton", "바꾸기", 34, Accent, AccentText, Bottom(-150, 110, 270, 90));
            var cancel = MakeButton(form, "CancelButton", "취소", 32, ButtonColor, Color.white, Bottom(150, 110, 270, 90));
            popup.gameObject.SetActive(false);

            Wire(screen.gameObject.AddComponent<MainMenuScreen>(),
                ("_nickname", nickname), ("_nicknameButton", nicknameButton), ("_play", play), ("_settings", settings), ("_logout", logout), ("_quit", quit),
                ("_renamePopup", popup.gameObject), ("_renameInput", input), ("_renameStatus", status), ("_renameConfirm", confirm), ("_renameCancel", cancel));
        }

        private static void SettingsScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "SettingsScreen");
            // 왼쪽 위 [← 타이틀], 왼쪽 양피지에 화면·소리, 오른쪽 양피지에 로그아웃·계정 삭제.
            var back = MakeButton(screen, "BackButton", "← 타이틀", 26, ButtonColor, Color.white, TopLeft(40, -36, 260, 80));

            // 닉네임 바꾸기는 타이틀의 닉네임을 누르면 뜨는 창으로 옮겼다.
            var del = PaperPanel(screen, "DeleteSection", Center(470, -40, 800, 780));
            TitleBadge(del, "계정 관리");
            var logout = MakeButton(del, "LogoutButton", "로그아웃", 30, ButtonColor, Color.white, Top(0, -138, 400, 90));
            MakeLabel(del, "Title", "계정 삭제", 34, _bold, Color.white, TextAnchor.MiddleCenter, Top(0, -268, 680, 48));
            MakeLabel(del, "Body", "계정과 내 섬(클라우드 저장본 포함)이 지워져요.", 26, _font, Muted, TextAnchor.MiddleCenter, Top(0, -322, 700, 40));
            var password = MakeInput(del, "PasswordInput", "비밀번호", 30, Top(0, -374, 620, 96));
            password.contentType = InputField.ContentType.Password;
            var hint = MakeLabel(del, "Hint", "", 24, _font, Warning, TextAnchor.MiddleCenter, Top(0, -480, 640, 70));
            var delete = MakeButton(del, "DeleteButton", "계정 삭제", 30, Danger, Color.white, Bottom(0, 100, 400, 90));

            // 화면·소리: 인게임 Esc 설정과 같은 값(GameSettings).
            var box = PaperPanel(screen, "Options", Center(-400, -40, 860, 780));
            TitleBadge(box, "화면과 소리");
            var mode = OptionStepper(box, "Mode", "화면", 0, out var modePrev, out var modeNext);
            var size = OptionStepper(box, "Resolution", "해상도", 1, out var sizePrev, out var sizeNext);
            var master = OptionSlider(box, "Master", "전체 음량", 2, 0, out var masterValue);
            var sfx = OptionSlider(box, "Sfx", "효과음", 3, 0, out var sfxValue);
            var ambient = OptionSlider(box, "Ambient", "환경음", 4, 0, out var ambientValue);
            var sensitivity = OptionSlider(box, "Sensitivity", "마우스 감도", 5, 1, out var sensitivityValue);
            var defaults = MakeButton(box, "DefaultButton", "기본값", 30, ButtonColor, Color.white, Bottom(-150, 60, 270, 84));
            var apply = MakeButton(box, "ApplyButton", "적용", 32, Accent, AccentText, Bottom(150, 60, 270, 84));

            Wire(screen.gameObject.AddComponent<SettingsScreen>(),
                ("_logout", logout), ("_password", password), ("_delete", delete), ("_deleteHint", hint), ("_back", back),
                ("_mode", mode), ("_modePrev", modePrev), ("_modeNext", modeNext),
                ("_resolution", size), ("_resolutionPrev", sizePrev), ("_resolutionNext", sizeNext),
                ("_master", master), ("_masterValue", masterValue), ("_sfx", sfx), ("_sfxValue", sfxValue),
                ("_ambient", ambient), ("_ambientValue", ambientValue), ("_sensitivity", sensitivity), ("_sensitivityValue", sensitivityValue),
                ("_defaults", defaults), ("_apply", apply));
        }

        // 설정 한 줄의 세로 자리(위에서부터)
        private static float OptionY(int row) => -108f - row * 84f;

        private static void OptionLabel(RectTransform box, string name, string text, int row) =>
            MakeLabel(box, name + "Label", text, 28, _bold, Color.white, TextAnchor.MiddleLeft, Top(-240, OptionY(row), 220, 64));

        // [<] 값 [>] 로 고르는 줄
        private static Text OptionStepper(RectTransform box, string name, string text, int row, out Button previous, out Button next)
        {
            OptionLabel(box, name, text, row);
            previous = MakeButton(box, name + "Prev", "<", 32, ButtonColor, Color.white, Top(-80, OptionY(row), 72, 64));
            next = MakeButton(box, name + "Next", ">", 32, ButtonColor, Color.white, Top(310, OptionY(row), 72, 64));
            return MakeLabel(box, name + "Value", "", 28, _bold, Color.white, TextAnchor.MiddleCenter, Top(115, OptionY(row), 310, 64));
        }

        // 0~100 막대 줄. 오른쪽 끝에 숫자.
        private static Slider OptionSlider(RectTransform box, string name, string text, int row, int min, out Text value)
        {
            OptionLabel(box, name, text, row);
            value = MakeLabel(box, name + "Value", "", 28, _bold, Color.white, TextAnchor.MiddleRight, Top(305, OptionY(row), 90, 64));

            // 거의 투명한 바탕: 막대가 얇아도 줄 높이 전체에서 잡히게.
            var root = MakePanel(box, name + "Slider", new Color(1f, 1f, 1f, .001f), Top(70, OptionY(row), 370, 64));
            var track = MakePanel(root, "Track", new Color(.2f, .12f, .06f, 1f), Center(0, 0, 370, 20));
            var fillArea = MakePanel(track, "FillArea", Color.clear, Stretch(4));
            var fill = MakePanel(fillArea, "Fill", new Color(.88f, .42f, .12f, 1f), Stretch());
            var handleArea = MakePanel(root, "HandleArea", Color.clear, new Placement
            {
                AnchorMin = Vector2.zero, AnchorMax = Vector2.one, Pivot = new Vector2(.5f, .5f),
                Position = Vector2.zero, Size = new Vector2(-32f, 0f), Set = true,
            });
            var handle = MakePanel(handleArea, "Handle", new Color(.6f, .4f, .24f, 1f), new Placement
            {
                AnchorMin = Vector2.zero, AnchorMax = Vector2.up, Pivot = new Vector2(.5f, .5f),
                Position = Vector2.zero, Size = new Vector2(32f, -18f), Set = true,
            });
            if (_woodCard != null)
            {
                var image = handle.GetComponent<Image>();
                image.sprite = _woodCard;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 3.2f;
                image.color = new Color(1f, .86f, .7f, 1f);
            }

            var slider = root.gameObject.AddComponent<Slider>();
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = 100;
            slider.wholeNumbers = true;
            slider.value = 100;
            return slider;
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
            // 통나무 틀 나무 패널(인게임 창과 같은 모양). 표 머리줄, 왼쪽 아래 [뒤로], 오른쪽 아래 [로비 생성하기].
            var frame = WoodPanel(screen, "Frame", Center(0, -20, 1640, 900));
            MakeLabel(frame, "Title", "섬 목록", 44, _bold, Color.white, TextAnchor.MiddleCenter, Top(0, -50, 900, 70));
            var back = MakeButton(frame, "BackButton", "뒤로", 30, ButtonColor, Color.white, Make(Vector2.zero, Vector2.zero, 70, 50, 240, 80));
            var create = MakeButton(frame, "CreateButton", "로비 생성하기", 32, Accent, AccentText, Make(new Vector2(1f, 0f), new Vector2(1f, 0f), -70, 50, 400, 86));

            var header = MakePanel(frame, "Header", new Color(0f, 0f, 0f, .3f), Top(0, -130, 1500, 50));
            foreach (var column in LobbyColumns)
            {
                MakeLabel(header, column.Name, column.Title, 26, _font, Muted, TextAnchor.MiddleLeft, Left(column.X, 0, column.W, 44));
            }

            var list = ScrollList(frame, "RoomList", Top(0, -190, 1500, 560), out var content);
            list.GetComponent<Image>().color = Color.clear;
            var row = RoomRow(content);
            var empty = MakePanel(list, "Empty", Color.clear, Stretch());
            MakeLabel(empty, "Text", "참가할 수 있는 방이 없습니다.\n[로비 생성하기]로 직접 만들 수 있습니다.", 30, _font, Muted, TextAnchor.MiddleCenter, Stretch());

            // 비공개 방 비밀번호 팝업
            var popup = MakePanel(screen, "PasswordPopup", new Color(0f, 0f, 0f, .35f), Stretch());
            // 시안 009: 목록 위 가운데 양피지.
            var box = PaperPanel(popup, "Box", Center(0, 0, 720, 560));
            MakeLabel(box, "Title", "비밀번호 입력", 34, _bold, Color.white, TextAnchor.MiddleCenter, Top(0, -90, 560, 50));
            var password = MakeInput(box, "PasswordInput", "비밀번호", 28, Top(0, -160, 540, 90));
            password.contentType = InputField.ContentType.Password;
            var messageBar = MakePanel(box, "Message", Color.clear, Top(0, -262, 560, 44));
            var message = MakeLabel(messageBar, "Text", "", 24, _bold, Warning, TextAnchor.MiddleCenter, Stretch(8));
            var cancel = MakeButton(box, "CancelButton", "취소", 28, ButtonColor, Color.white, Bottom(-140, 90, 250, 80));
            var joinButton = MakeButton(box, "JoinButton", "확인", 28, Accent, AccentText, Bottom(140, 90, 250, 80));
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
            Skin(row.image, _rowSlot, Color.white);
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

        // 와이어프레임 4p. 12-22: 뒤에 섬 목록이 비치면 어수선해서 목록은 끄고 이 창만 띄운다(JoinScreen.Shows).
        private static void CreateRoomScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "CreateRoomScreen");
            // 위에 정사각형 지도 카드 세 장, 아래에 방 이름 줄, 공개 여부 + 비밀번호 줄, [취소] [만들기].
            MakePanel(screen, "Dim", new Color(0f, 0f, 0f, .25f), Stretch());
            var box = PaperPanel(screen, "Box", Center(0, -20, 1440, 960));
            TitleBadge(box, "방 생성", 380);

            var slots = new WorldRowView[CreateRoomStep.MaxWorlds];
            var slotX = new[] { -400f, 0f, 400f };
            for (var i = 0; i < slots.Length; i++)
            {
                slots[i] = WorldSlot(box, i, slotX[i]);
            }

            MakeLabel(box, "RoomNameLabel", "방 이름", 30, _bold, Color.white, TextAnchor.MiddleCenter, Center(-420, -92, 240, 60));
            var roomName = MakeInput(box, "RoomNameInput", "비워 두면 섬 이름으로 열려요", 28, Center(125, -92, 810, 84));
            var access = MakeButton(box, "AccessButton", "공개", 30, ButtonColor, Color.white, Center(-420, -194, 240, 84));
            var password = MakeInput(box, "PasswordInput", "비공개 방만 비밀번호를 정해요", 28, Center(125, -194, 810, 84));
            password.contentType = InputField.ContentType.Password;
            var cancel = MakeButton(box, "CancelButton", "취소", 32, ButtonColor, Color.white, Center(-190, -338, 340, 92));
            var create = MakeButton(box, "CreateButton", "만들기", 34, Accent, AccentText, Center(190, -338, 340, 92));

            Wire(screen.gameObject.AddComponent<CreateRoomScreen>(),
                ("_roomName", roomName), ("_access", access), ("_password", password), ("_create", create), ("_cancel", cancel));
            WireArray(screen.GetComponent<CreateRoomScreen>(), "_slots", slots);
        }

        // 내 섬 한 칸: 나무 틀 카드에 꽉 찬 지도(누르면 고르기 / 빈 칸이면 새 섬), 오른쪽 위 X(삭제), 카드 아래 정보 세 줄
        private static WorldRowView WorldSlot(RectTransform box, int index, float x)
        {
            var slot = MakePanel(box, $"WorldSlot{index + 1}", Color.clear, Top(x, -84, 380, 410));
            var card = MakeButton(slot, "Card", "", 1, RowColor, Color.white, Top(0, 0, CardSize, CardSize));
            Skin(card.image, _woodCard, Color.white);
            Object.DestroyImmediate(card.GetComponentInChildren<Text>().gameObject);
            var cardRect = card.GetComponent<RectTransform>();
            var empty = MakePanel(cardRect, "Empty", Color.clear, Stretch());
            MakeLabel(empty, "Plus", "+", 96, _bold, Muted, TextAnchor.MiddleCenter, Center(0, 28, 200, 110));
            MakeLabel(empty, "Text", "새 섬 만들기", 28, _bold, Muted, TextAnchor.MiddleCenter, Center(0, -52, 260, 44));

            var map = CardMap(cardRect);

            // 고른 카드는 주황 테두리. 지도 위에 얹히므로 카드 다음에 만든다.
            var mark = MakePanel(slot, "SelectedMark", _cardGlow != null ? Color.white : new Color(1f, .55f, .1f, .35f), Top(0, 20, CardSize + 40, CardSize + 40));
            Skin(mark.GetComponent<Image>(), _cardGlow, Color.white);
            mark.GetComponent<Image>().raycastTarget = false;

            var filled = MakePanel(slot, "Info", Color.clear, Top(0, -CardSize - 4, 380, 116));
            var name = MakeLabel(filled, "Name", "섬 1", 28, _bold, Color.white, TextAnchor.UpperCenter, Top(0, -4, 360, 36));
            var detail = MakeLabel(filled, "Detail", "20XX.XX.XX 00:00\n최대 0일 버팀", 22, _font, Color.white, TextAnchor.UpperCenter, Top(0, -42, 360, 70));

            var delete = MakeButton(slot, "DeleteButton", "X", 30, Danger, Color.white, Make(new Vector2(.5f, 1f), new Vector2(.5f, .5f), CardSize * .5f - 10, -10, 62, 62));

            var component = slot.gameObject.AddComponent<WorldRowView>();
            Wire(component, ("_select", card), ("_selectedMark", mark.gameObject), ("_filled", filled.gameObject), ("_empty", empty.gameObject),
                ("_name", name), ("_detail", detail), ("_delete", delete), ("_map", map));
            mark.gameObject.SetActive(false);
            return component;
        }

        private const float CardSize = 290f;

        // 섬 카드 안의 지도: 대기실과 같은 빈 종이 위에 내가 밝힌 곳만 보인다.
        // 12-22 피드백: 세로로 긴 종이를 가로 카드에 얹어 삐져나와 보였다. 종이 안쪽만 정사각형으로 잘라 카드 틀 안을 꽉 채운다.
        private static WaitingRoomMap CardMap(RectTransform card)
        {
            var root = MakePanel(card, "Map", Color.clear, Center(0, 1, CardSize - 24, CardSize - 24));
            var paper = root.gameObject.AddComponent<RawImage>();
            paper.raycastTarget = false;
            paper.texture = AssetDatabase.LoadAssetAtPath<Texture2D>(BlankMapPath);
            // 찢어진 가장자리를 뺀 안쪽 정사각형(그림 736×822)
            paper.uvRect = new Rect(.04f, .088f, .92f, .824f);
            var revealed = MakePanel(root, "Revealed", Color.clear, Center(0, 0, CardSize - 32, CardSize - 32)).gameObject.AddComponent<RawImage>();
            revealed.raycastTarget = false;
            revealed.enabled = false;
            var fresh = MakePanel(root, "New", Color.clear, Stretch());
            MakeLabel(fresh, "Text", "처음 가는 섬", 28, _bold, MapInk, TextAnchor.MiddleCenter, Stretch());
            fresh.gameObject.SetActive(false);
            var status = MakeLabel(root, "Status", "", 24, _font, MapInk, TextAnchor.MiddleCenter, Stretch());
            var map = root.gameObject.AddComponent<WaitingRoomMap>();
            Wire(map, ("_revealed", revealed), ("_lock", fresh.gameObject), ("_status", status), ("_card", true));
            return map;
        }

        // 와이어프레임 5p
        private static void WaitingRoomScreen(RectTransform parent)
        {
            var screen = MakeScreen(parent, "WaitingRoomScreen");
            // 틀은 비워 뒤의 땅(대기실 카메라)이 보이게 한다. 자리 칸 아래에 캐릭터가 선다(LobbyCharacters).
            var frame = MakePanel(screen, "Frame", Color.clear, Center(0, -10, 1820, 1000));
            // 방 이름 머리줄은 긴 나무 간판.
            PlankPanel(frame, "Header", TopLeft(20, -14, 960, 150));
            // 간판 가운데 높이에 한 줄로 둔다.
            var title = MakeLabel(frame, "Title", "방 이름", 40, _bold, Color.white, TextAnchor.MiddleLeft, TopLeft(110, -59, 560, 60));
            // 참가 인원은 자리 칸을 보면 알 수 있어서 숨긴다(WaitingRoomScreen이 글자는 계속 채우므로 칸은 남긴다).
            var count = MakeLabel(frame, "Count", "참가자 0 / 6", 28, _font, Muted, TextAnchor.MiddleLeft, TopLeft(110, -96, 600, 40));
            count.gameObject.SetActive(false);
            // 공개·비공개 표시는 칸 없이 방 이름과 같은 결의 글씨로 간판 오른쪽에 둔다.
            var accessBadge = MakePanel(frame, "Access", Color.clear, TopLeft(630, -59, 210, 60));
            var access = MakeLabel(accessBadge, "Text", "공개", 30, _bold, new Color(.97f, .9f, .74f, 1f), TextAnchor.MiddleRight, Stretch());
            NameTagText(access);

            // 자리 칸 + 미니맵 자리. x는 틀 가운데 기준.
            var seats = new SeatView[LobbySeatLayout.Count];
            for (var i = 0; i < seats.Length; i++)
            {
                seats[i] = Seat(frame, i, LobbySeatLayout.X(i));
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
            var hint = MakeLabel(frame, "Hint", "", 30, _font, Muted, TextAnchor.MiddleCenter, Bottom(20, 70, 660, 50));
            // 밝은 모래 위에 바로 올라가는 글자라 이름표처럼 짙은 테두리를 두른다(12-22: 대비 1.3:1로 거의 안 보였다).
            NameTagText(hint);
            var wardrobeButton = MakeButton(frame, "WardrobeButton", "옷 고르기", 36, ButtonColor, Color.white, Bottom(-480, 40, 234, 110));
            var start = MakeButton(frame, "StartButton", "출발", 44, Accent, AccentText, Bottom(694, 40, 320, 110));
            // 준비 버튼은 주황 판자를 쓰고, 준비 전에는 어둡게 칠한다(WaitingRoomScreen).
            var ready = MakeButton(frame, "ReadyButton", "준비", 44, Accent, AccentText, Bottom(694, 40, 320, 110));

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
            // 시안 011: 양피지 옷 고르기 창.
            var box = PaperPanel(frame, "Wardrobe", Center(440, 55, 980, 760));
            MakeLabel(box, "Title", "옷 고르기", 36, _bold, Color.white, TextAnchor.MiddleLeft, TopLeft(70, -50, 500, 56));
            // 오른쪽 위 모서리의 테이프 그림과 겹치지 않게 그 왼쪽에 둔다(12-31 피드백).
            var close = MakeButton(box, "CloseButton", "닫기", 28, ButtonColor, Color.white, Make(new Vector2(1f, 1f), new Vector2(1f, 1f), -185, -44, 150, 66));

            var titles = new[] { "모자", "셔츠", "바지", "신발" };
            var rows = new RectTransform[titles.Length];
            for (var i = 0; i < titles.Length; i++)
            {
                var y = -120 - i * 118;
                MakeLabel(box, $"Label{i + 1}", titles[i], 28, _font, Muted, TextAnchor.MiddleLeft, TopLeft(70, y, 90, 112));
                rows[i] = MakePanel(box, $"Row{i + 1}", Color.clear, TopLeft(164, y, 750, 112));
                // 옷이 늘면 칸 너비를 나눠 갖는다.
                var layout = rows[i].gameObject.AddComponent<HorizontalLayoutGroup>();
                layout.spacing = 8;
                layout.childControlWidth = true;
                layout.childControlHeight = true;
                layout.childForceExpandWidth = true;
                layout.childForceExpandHeight = true;
            }

            var status = MakeLabel(box, "Status", "", 24, _font, Muted, TextAnchor.MiddleLeft, TopLeft(70, -600, 840, 40));

            var cellButton = MakeButton(box, "CellTemplate", "", 22, ButtonColor, Color.white, TopLeft(0, 0, 144, 112));
            // 옷 칸은 입었는지를 색으로 보이므로(CosmeticCell) 그림 없이 단색 칸으로 둔다.
            Flatten(cellButton, ButtonColor);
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

        // 자리 하나: 닉네임, 상태 표시, 캐릭터가 보일 빈 곳. 비면 "빈 자리" 칸. 자리 번호는 쓸모가 없어 뺐다(12-22).
        private static SeatView Seat(RectTransform frame, int index, float x)
        {
            var seat = MakePanel(frame, $"Seat{index + 1}", Color.clear, Center(x, 40, 190, 640));
            var filled = MakePanel(seat, "Filled", Color.clear, Stretch());
            // 12-21 3차: 이름·상태를 자리 칸 맨 위가 아니라 서 있는 캐릭터 머리 위로 내렸다(머리 위 이름표처럼). 머리에 붙어 보여서 74 올렸다(4차).
            // 이름은 칸 없이 테두리 두른 흰 글씨, 상태(방장·준비완료·준비 중)는 작은 주황 판자에 새긴 글씨(SeatView가 판자 밝기로 상태를 보임).
            var nameBox = MakePanel(filled, "Name", Color.clear, Top(0, -118, 190, 46));
            var name = MakeLabel(nameBox, "Text", "플레이어", 30, _bold, Color.white, TextAnchor.MiddleCenter, Stretch());
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            NameTagText(name);
            var badge = MakePanel(filled, "Badge", Color.white, Top(0, -166, 132, 42));
            if (_plankOrange != null) Skin(badge.GetComponent<Image>(), Plank(true, badge.sizeDelta), Color.white);
            var badgeText = MakeLabel(badge, "Text", "준비 중", 22, _bold, Color.white, TextAnchor.MiddleCenter, Stretch());
            badgeText.horizontalOverflow = HorizontalWrapMode.Overflow;
            PlankText(badgeText, true);
            // 이 아래는 비워 둔다. 뒤의 땅에 선 캐릭터(LobbyCharacters)가 보이는 자리.

            // 12-22 피드백: 회색 기둥이 배경을 가려서, 설 자리에 밧줄 고리와 글자만 둔다.
            var empty = MakePanel(seat, "Empty", Color.clear, Stretch());
            var spot = MakePanel(empty, "Spot", _seatSpot != null ? Color.white : new Color(0f, 0f, 0f, .3f), Bottom(0, 40, 170, 60)).GetComponent<Image>();
            spot.sprite = _seatSpot;
            spot.raycastTarget = false;
            var emptyText = MakeLabel(empty, "Text", "빈 자리", 24, _bold, Color.white, TextAnchor.MiddleCenter, Bottom(0, 0, 190, 40));
            NameTagText(emptyText);
            empty.gameObject.SetActive(false);

            var component = seat.gameObject.AddComponent<SeatView>();
            Wire(component, ("_filled", filled.gameObject), ("_empty", empty.gameObject), ("_name", name),
                ("_badge", badge.GetComponent<Image>()), ("_badgeText", badgeText));
            return component;
        }

        // ================= 시안 그림 =================

        // 그림을 스프라이트로 가져오고 9분할 테두리를 정한다(늘려도 판자 끝·양피지 가장자리가 찌그러지지 않게).
        private static void LoadArt()
        {
            _paper = LoadSprite(PaperPath, new Vector4(110, 110, 110, 110));
            _woodPanel = LoadSprite(WoodPanelPath, new Vector4(70, 70, 70, 70));
            _plankOrange = LoadSprite(PlankOrangePath, new Vector4(150, 70, 150, 70));
            _plankOrangeShort = LoadSprite(PlankOrangeShortPath, new Vector4(100, 60, 100, 60));
            _plankWoodShort = LoadSprite(PlankWoodShortPath, new Vector4(100, 60, 100, 60));
            _plankWood = LoadSprite(PlankWoodPath, new Vector4(150, 70, 150, 70));
            _inputPlank = LoadSprite(InputPlankPath, new Vector4(40, 40, 40, 40));
            _rowSlot = LoadSprite(RowSlotPath, new Vector4(16, 16, 16, 16));
            _woodCard = LoadSprite(WoodCardPath, new Vector4(40, 40, 40, 40));
            _cardGlow = LoadSprite(CardGlowPath, new Vector4(60, 60, 60, 60));
            _lifeRing = LoadSprite(LifeRingPath, Vector4.zero);
            _logo = LoadSprite(LogoPath, Vector4.zero);
            _seatSpot = LoadSprite(SeatSpotPath, Vector4.zero);
        }

        private static Sprite LoadSprite(string path, Vector4 border)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning("[OutgameSceneBuilder] 시안 그림을 찾지 못했습니다: " + path);
                return null;
            }

            if (importer.textureType != TextureImporterType.Sprite || importer.spriteBorder != border || importer.mipmapEnabled)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spriteBorder = border;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        // 이미지에 그림을 입힌다. 테두리가 있으면 9분할로 늘리고, 칸이 작으면 테두리를 줄여 겹치지 않게 한다.
        private static void Skin(Image image, Sprite sprite, Color tint)
        {
            if (image == null || sprite == null) return;
            image.sprite = sprite;
            image.color = tint;
            var border = sprite.border;
            if (border == Vector4.zero)
            {
                image.type = Image.Type.Simple;
                image.preserveAspect = true;
                return;
            }

            image.type = Image.Type.Sliced;
            image.fillCenter = true;
            var size = ((RectTransform)image.transform).rect.size;
            if (size.x <= 0 || size.y <= 0) size = ((RectTransform)image.transform).sizeDelta;
            float need = 1f;
            if (size.y > 0) need = Mathf.Max(need, (border.y + border.w) / (size.y * .9f));
            if (size.x > 0) need = Mathf.Max(need, (border.x + border.z) / (size.x * .65f));
            image.pixelsPerUnitMultiplier = need;
        }

        // 크기에 맞는 판자 그림(가로가 세로의 3.3배보다 짧으면 짧은 판자).
        private static Sprite Plank(bool orange, Vector2 size)
        {
            bool small = size.x > 0 && size.y > 0 && size.x < size.y * 3.3f;
            var shortOne = orange ? _plankOrangeShort : _plankWoodShort;
            return small && shortOne != null ? shortOne : orange ? _plankOrange : _plankWood;
        }

        // 양피지(폼), 나무 패널(목록), 나무 간판(머리줄·알림) 패널.
        private static RectTransform PaperPanel(Transform parent, string name, Placement place) => SkinnedPanel(parent, name, place, _paper);
        private static RectTransform WoodPanel(Transform parent, string name, Placement place) => SkinnedPanel(parent, name, place, _woodPanel);
        private static RectTransform PlankPanel(Transform parent, string name, Placement place) => SkinnedPanel(parent, name, place, _plankWood);

        private static RectTransform SkinnedPanel(Transform parent, string name, Placement place, Sprite sprite)
        {
            var rect = MakePanel(parent, name, sprite != null ? Color.white : PanelColor, place);
            Skin(rect.GetComponent<Image>(), sprite, Color.white);
            return rect;
        }

        // 폼 위쪽 가운데에 걸친 나무 판자 제목 + 왼쪽 구명환(시안 001~004, 006, 008).
        private static void TitleBadge(RectTransform form, string text, float width = 420f)
        {
            var badge = MakePanel(form, "TitleBadge", Color.white, Top(20, 34, width, 86));
            Skin(badge.GetComponent<Image>(), _plankWood, Color.white);
            var label = MakeLabel(badge, "Text", text, 32, _bold, Color.white, TextAnchor.MiddleCenter, Stretch(10));
            PlankText(label, false);
            if (_lifeRing == null) return;
            var ring = MakePanel(badge, "LifeRing", Color.white, Left(-70, 6, 118, 118));
            Skin(ring.GetComponent<Image>(), _lifeRing, Color.white);
            ring.GetComponent<Image>().raycastTarget = false;
        }

        // 나무판 위 흰 글자는 짙은 테두리를 둘러 읽히게 한다.
        // 12-21 피드백: 판자 위 글씨를 흰 글자 + 테두리 대신 나무에 홈을 판 것처럼.
        // 글자는 판자보다 짙은 색(파인 홈 속 그늘), 아래쪽에 밝은 턱(홈 아래 가장자리에 빛이 닿음), 위쪽에 얇은 그늘을 둔다.
        // 갈색 판자는 어두워서 밝은 속나무 색 글씨에 짙은 홈 그늘, 주황 판자는 짙은 갈색 홈으로 둔다.
        private static void PlankText(Text label, bool orange)
        {
            if (_carved != null) label.font = _carved;
            if (orange)
            {
                // 12-22: 새긴 느낌은 두고 홈만 더 짙게(주황 위 대비 2.5:1이라 흐렸다).
                label.color = new Color(.17f, .04f, .01f, 1f);
                // 그림자 효과는 앞에 붙은 효과까지 복사하므로 위쪽 그늘을 먼저, 아래쪽 밝은 턱을 나중에 붙인다.
                var inner = label.gameObject.AddComponent<Shadow>();
                inner.effectColor = new Color(0f, 0f, 0f, .35f);
                inner.effectDistance = new Vector2(0f, 1.5f);
                var lip = label.gameObject.AddComponent<Shadow>();
                lip.effectColor = new Color(1f, .82f, .6f, .55f);
                lip.effectDistance = new Vector2(0f, -2f);
                return;
            }

            label.color = new Color(.97f, .88f, .7f, 1f);
            // 작은 판자에서도 두 줄로 꺾이지 않게 한다.
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            // 홈의 위쪽 벽(빛이 안 닿는 그늘)과, 나뭇결과 갈라 주는 얇은 짙은 가장자리.
            var wall = label.gameObject.AddComponent<Shadow>();
            wall.effectColor = new Color(.08f, .035f, .01f, .9f);
            wall.effectDistance = new Vector2(0f, 2.5f);
            var edge = label.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(.12f, .06f, .02f, .75f);
            edge.effectDistance = new Vector2(1.2f, -1.2f);
        }

        // 칸 없이 배경(간판·땅) 위에 바로 올리는 글씨: 짙은 테두리와 아래 그림자로 어디서나 읽히게.
        private static void NameTagText(Text label)
        {
            var edge = label.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(.12f, .07f, .03f, .85f);
            edge.effectDistance = new Vector2(1.6f, -1.6f);
            var drop = label.gameObject.AddComponent<Shadow>();
            drop.effectColor = new Color(0f, 0f, 0f, .45f);
            drop.effectDistance = new Vector2(0f, -3f);
        }

        // 나무판 그림을 떼고 단색 칸으로 되돌린다(색으로 상태를 보이는 칸).
        private static void Flatten(Button button, Color color)
        {
            var image = button.image;
            image.sprite = null;
            image.type = Image.Type.Simple;
            image.color = color;
            // 판자에 새긴 글씨 효과(그늘·밝은 턱, Outline도 Shadow의 한 종류)를 떼고 단색 칸에 맞는 흰 글씨로 되돌린다.
            foreach (var shadow in button.GetComponentsInChildren<Shadow>(true))
            {
                if (shadow.gameObject != button.gameObject) Object.DestroyImmediate(shadow);
            }
            foreach (var text in button.GetComponentsInChildren<Text>(true))
            {
                text.color = Color.white;
                text.font = _bold;
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
            }
        }

        // 로고 그림(없으면 글자).
        private static void Logo(RectTransform parent, Placement place)
        {
            var logo = MakePanel(parent, "Logo", Color.clear, place);
            if (_logo == null)
            {
                MakeLabel(logo, "Text", "CAST EMBER", 110, _bold, Accent, TextAnchor.MiddleCenter, Stretch());
                return;
            }

            var image = logo.gameObject.AddComponent<Image>();
            Skin(image, _logo, Color.white);
            image.raycastTarget = false;
        }

        // 양피지 안에 있는 글자인지(버튼·입력칸 안은 제외). 그렇다면 흰 글자를 짙은 갈색으로 바꾼다.
        private static bool OnPaper(Transform parent)
        {
            for (var t = parent; t != null; t = t.parent)
            {
                if (t.GetComponent<Selectable>() != null) return false;
                var image = t.GetComponent<Image>();
                if (image != null && image.sprite != null && image.sprite == _paper) return true;
            }

            return false;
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
            // 양피지 위에서는 흰 글자가 안 보이므로 짙은 갈색으로(시안 001~004).
            if (OnPaper(parent))
            {
                if (color == Color.white) color = Ink;
                else if (color == Muted) color = InkMuted;
                else if (color == Warning) color = InkWarning;
                else if (color == MapInk) color = Ink;
            }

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
            // 강조(Accent)는 주황 나무판, 보통 버튼은 갈색 나무판, 위험(Danger)은 붉게 칠한 주황 판.
            bool orange = color == Accent || color == Danger;
            var sprite = orange || color == ButtonColor ? Plank(orange, place.Size) : null;
            if (sprite != null)
            {
                Skin(rect.GetComponent<Image>(), sprite, color == Danger ? new Color(1f, .62f, .58f, 1f) : Color.white);
            }

            var label = MakeLabel(rect, "Text", text, size, _bold, sprite != null ? Color.white : textColor, TextAnchor.MiddleCenter, Stretch());
            if (sprite != null) PlankText(label, orange);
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
            // 입력칸: 나무 틀 안의 밝은 판에 짙은 글자.
            var rect = MakePanel(parent, name, new Color(.02f, .03f, .03f, 1f), place);
            var field = rect.gameObject.AddComponent<InputField>();
            bool plank = _inputPlank != null;
            if (plank)
            {
                Skin(rect.GetComponent<Image>(), _inputPlank, Color.white);
                // 끈 칸(공개 방의 비밀번호)은 기본값이면 반투명해져 종이가 비친다. 색만 어둡게 한다.
                var colors = field.colors;
                colors.disabledColor = new Color(.74f, .7f, .64f, 1f);
                field.colors = colors;
                field.targetGraphic = rect.GetComponent<Image>();
            }

            // 글자는 나무 틀 안쪽에서 시작한다. 위아래는 조금만 들인다.
            float inset = plank ? 34 : 16;
            var textPlace = new Placement
            {
                AnchorMin = Vector2.zero, AnchorMax = Vector2.one, Pivot = new Vector2(.5f, .5f),
                Position = Vector2.zero, Size = new Vector2(-inset * 2f, plank ? -16f : -inset * 2f), Set = true,
            };
            var text = MakeLabel(rect, "Text", "", size + 2, _bold, plank ? new Color(.16f, .1f, .04f, 1f) : Color.white, TextAnchor.MiddleLeft, textPlace);
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            var hint = MakeLabel(rect, "Placeholder", placeholder, size, _font, plank ? new Color(Ink.r, Ink.g, Ink.b, .78f) : new Color(1f, 1f, 1f, .6f), TextAnchor.MiddleLeft, textPlace);
            field.textComponent = text;
            field.placeholder = hint;
            field.caretColor = plank ? Ink : Accent;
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
