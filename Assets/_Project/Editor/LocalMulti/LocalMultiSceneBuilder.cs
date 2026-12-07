using System.Collections.Generic;
using System.Linq;
using kcp2k;
using Mirror;
using ProjectCE.Features.LocalMulti;
using ProjectCE.Editor.WorldGen;
using ProjectCE.Features.WorldGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Editor.LocalMulti
{
    /// <summary>
    /// 로컬 멀티용 씬 2개와 네트워크 아바타 프리팹을 만든다. 씬·프리팹을 텍스트로 고치지 않으려고 에디터 스크립트로 만든다.
    /// - Scenes/Main/LocalLobby.unity: 방 만들기·방 찾기·닉네임 화면 + LocalNetworkManager (오프라인 씬)
    /// - Scenes/Main/Island.unity: WorldGenTest와 같은 생존자·섬 구성. 섬은 Play할 때 받은 시드로 만든다 (온라인 씬)
    /// - Features/LocalMulti/Prefabs/Player/NetworkSurvivor.prefab: 접속한 사람마다 생기는 아바타
    /// Build Settings 맨 앞에 두 씬을 넣는다(빌드하면 로비부터 시작). 다른 씬은 건드리지 않는다. 여러 번 실행해도 덮어쓰기만 한다.
    /// </summary>
    public static class LocalMultiSceneBuilder
    {
        public const string LobbyScenePath = "Assets/_Project/Scenes/Main/LocalLobby.unity";
        public const string IslandScenePath = "Assets/_Project/Scenes/Main/Island.unity";
        private const string PrefabPath = "Assets/_Project/Features/LocalMulti/Prefabs/Player/NetworkSurvivor.prefab";
        private const string FontPath = "Assets/_Project/Shared/Art/Fonts/Pretendard/public/static/Pretendard-Regular.otf";
        private const string BoldFontPath = "Assets/_Project/Shared/Art/Fonts/Pretendard/public/static/Pretendard-Bold.otf";

        // 가방 창과 같은 톤(어두운 청록 패널 + 금색 강조).
        private static readonly Color Background = new Color(.035f, .05f, .05f, 1f);
        private static readonly Color PanelColor = new Color(.07f, .1f, .1f, .94f);
        private static readonly Color RowColor = new Color(.11f, .15f, .14f, 1f);
        private static readonly Color ButtonColor = new Color(.15f, .2f, .19f, 1f);
        private static readonly Color Accent = new Color(.93f, .76f, .42f, 1f);
        private static readonly Color AccentText = new Color(.12f, .09f, .04f, 1f);
        private static readonly Color Muted = new Color(1f, 1f, 1f, .55f);
        private static readonly Color Warning = new Color(1f, .62f, .45f, 1f);

        private static Font _font, _bold;

        [MenuItem("ProjectCE/LocalMulti/Build Local Multi Scenes")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!PureNatureProfileBuilder.BuildAll()) return;

            _font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
            _bold = AssetDatabase.LoadAssetAtPath<Font>(BoldFontPath) ?? _font;
            if (_font == null) Debug.LogWarning("[LocalMultiSceneBuilder] Pretendard 폰트를 찾지 못해 기본 폰트를 씁니다: " + FontPath);

            var prefab = BuildPrefab();
            if (!BuildIslandScene()) return;
            BuildLobbyScene(prefab);
            UpdateBuildSettings();
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(LobbyScenePath);
            Debug.Log("[LocalMultiSceneBuilder] 완료: " + LobbyScenePath + ", " + IslandScenePath + ", " + PrefabPath +
                      " — LocalLobby 씬에서 Play하세요. 두 번째 창은 ParrelSync 클론에서 엽니다.");
        }

        // ---- 네트워크 아바타 프리팹 ----

        private static GameObject BuildPrefab()
        {
            EnsureFolder(System.IO.Path.GetDirectoryName(PrefabPath).Replace('\\', '/'));
            var go = new GameObject("NetworkSurvivor");
            go.AddComponent<NetworkIdentity>();
            // 각자 PC가 자기 생존자를 움직이고 결과를 보낸다(클라이언트 권한). 협동 게임이라 이 방식이 가장 단순하다.
            var nt = go.AddComponent<NetworkTransformReliable>();
            nt.syncDirection = SyncDirection.ClientToServer;
            nt.syncPosition = true;
            nt.syncRotation = true;
            nt.syncScale = false;
            nt.coordinateSpace = CoordinateSpace.World;
            var survivor = go.AddComponent<NetworkSurvivor>();
            var so = new SerializedObject(survivor);
            so.FindProperty("_font").objectReferenceValue = _bold;
            so.ApplyModifiedPropertiesWithoutUndo();
            var saved = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
            Object.DestroyImmediate(go);
            return saved;
        }

        // ---- 섬 씬 ----

        private static bool BuildIslandScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            if (!WorldGenTestSceneBuilder.PopulateScene(out var world, out var survivor)) return false;

            // 섬은 LocalIslandBootstrap이 받은 시드로 Awake에서 만든다. IslandWorld가 따로 만들지 않게 끈다.
            var wso = new SerializedObject(world);
            wso.FindProperty("_buildOnAwake").boolValue = false;
            wso.FindProperty("_randomSeedOnPlay").boolValue = false;
            wso.ApplyModifiedPropertiesWithoutUndo();

            var atmosphere = Object.FindFirstObjectByType<IslandAtmosphere>();
            if (atmosphere != null) atmosphere.Apply();

            var root = new GameObject("LocalMulti");
            var bootstrap = root.AddComponent<LocalIslandBootstrap>();
            var bso = new SerializedObject(bootstrap);
            bso.FindProperty("_world").objectReferenceValue = world;
            bso.FindProperty("_survivor").objectReferenceValue = survivor.transform;
            bso.ApplyModifiedPropertiesWithoutUndo();
            var hud = root.AddComponent<LocalSessionHud>();
            var hso = new SerializedObject(hud);
            hso.FindProperty("_font").objectReferenceValue = _font;
            hso.ApplyModifiedPropertiesWithoutUndo();

            EnsureFolder(System.IO.Path.GetDirectoryName(IslandScenePath).Replace('\\', '/'));
            EditorSceneManager.SaveScene(scene, IslandScenePath);
            return true;
        }

        // ---- 로비 씬 ----

        private static void BuildLobbyScene(GameObject prefab)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var light = Object.FindFirstObjectByType<Light>();
            if (light != null) Object.DestroyImmediate(light.gameObject);
            var cam = Camera.main;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Background;

            // NetworkManager: 섬 씬으로 넘어가도 남는다. 인증·방 찾기·KCP 전송이 같은 오브젝트에 있어야 한다.
            var netGo = new GameObject("LocalNetworkManager");
            var kcp = netGo.AddComponent<KcpTransport>();
            kcp.Port = LocalSession.GamePort;
            var manager = netGo.AddComponent<LocalNetworkManager>();
            var auth = netGo.GetComponent<LocalAuthenticator>() ?? netGo.AddComponent<LocalAuthenticator>();
            var discovery = netGo.GetComponent<LocalRoomDiscovery>() ?? netGo.AddComponent<LocalRoomDiscovery>();
            manager.transport = kcp;
            manager.authenticator = auth;
            manager.offlineScene = LobbyScenePath;
            manager.onlineScene = IslandScenePath;
            manager.playerPrefab = prefab;
            manager.autoCreatePlayer = true;
            manager.maxConnections = LocalSession.MaxPlayers;
            discovery.transport = kcp;
            EditorUtility.SetDirty(manager);
            EditorUtility.SetDirty(discovery);

            BuildLobbyUi();

            EnsureFolder(System.IO.Path.GetDirectoryName(LobbyScenePath).Replace('\\', '/'));
            EditorSceneManager.SaveScene(scene, LobbyScenePath);
        }

        private static void BuildLobbyUi()
        {
            var canvasGo = new GameObject("LobbyCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            var root = (RectTransform)canvasGo.transform;

            // 제목
            MakeLabel(root, "Title", "CAST EMBER", 96, _bold, Accent, TextAnchor.MiddleCenter, Top(0, -130, 1200, 120));
            MakeLabel(root, "Subtitle", "로컬 멀티 · 같은 공유기에 연결된 PC끼리 함께 플레이", 28, _font, Muted, TextAnchor.MiddleCenter, Top(0, -210, 1200, 44));

            // 첫 화면: 방 만들기 / 방 찾기 (+ 개발용 시드)
            var main = MakePanel(root, "MainPanel", Color.clear, Center(0, -20, 640, 380));
            var create = MakeButton(main, "CreateButton", "방 만들기", 44, Accent, AccentText, Center(0, 110, 560, 112));
            var find = MakeButton(main, "FindButton", "방 찾기", 44, ButtonColor, Color.white, Center(0, -22, 560, 112));
            var seedRow = MakePanel(main, "SeedRow", Color.clear, Center(0, -150, 560, 56));
            MakeLabel(seedRow, "SeedLabel", "시드 (개발용)", 22, _font, Muted, TextAnchor.MiddleLeft, Left(0, 0, 160, 56));
            var seedInput = MakeInput(seedRow, "SeedInput", "비우면 자동", 24, Right(0, 0, 390, 56));
            seedInput.contentType = InputField.ContentType.IntegerNumber;

            // 방 찾기
            var findPanel = MakePanel(root, "FindPanel", PanelColor, Center(0, 10, 1100, 600));
            MakeLabel(findPanel, "Header", "열린 방", 40, _bold, Color.white, TextAnchor.MiddleCenter, Top(0, -24, 600, 60));
            var back = MakeButton(findPanel, "BackButton", "← 뒤로", 26, ButtonColor, Color.white, TopLeft(24, -24, 160, 56));
            var list = ScrollList(findPanel, Top(0, -100, 1020, 380), out var content);
            var empty = MakeLabel(list, "EmptyText", "열린 방을 찾는 중이에요…\n같은 공유기(와이파이)에 연결돼 있는지 확인해 주세요.", 26, _font, Muted, TextAnchor.MiddleCenter, Stretch());
            var row = RoomRow(content);
            var ipRow = MakePanel(findPanel, "AddressRow", Color.clear, Bottom(0, 30, 1020, 64));
            MakeLabel(ipRow, "AddressLabel", "IP 직접 입력", 24, _font, Muted, TextAnchor.MiddleLeft, Left(0, 0, 180, 64));
            var address = MakeInput(ipRow, "AddressInput", "예: 192.168.0.12", 26, Left(190, 0, 560, 64));
            var addressJoin = MakeButton(ipRow, "AddressJoinButton", "참가", 28, Accent, AccentText, Right(0, 0, 240, 64));

            // 닉네임 (아래)
            var nickRow = MakePanel(root, "NicknameRow", PanelColor, Bottom(0, 70, 760, 84));
            MakeLabel(nickRow, "NicknameLabel", "닉네임", 28, _bold, Color.white, TextAnchor.MiddleLeft, Left(28, 0, 140, 84));
            var nickname = MakeInput(nickRow, "NicknameInput", "2~16자", 30, Right(-16, 0, 560, 60));
            nickname.characterLimit = 16;

            // 안내 문구와 로딩
            var message = MakeLabel(root, "Message", "", 26, _font, Warning, TextAnchor.MiddleCenter, Bottom(0, 172, 1400, 44));
            var loading = MakePanel(root, "LoadingOverlay", new Color(0f, 0f, 0f, .78f), Stretch());
            var loadingText = MakeLabel(loading, "LoadingText", "섬을 만드는 중…", 40, _bold, Color.white, TextAnchor.MiddleCenter, Stretch());

            var view = canvasGo.AddComponent<LocalLobbyView>();
            var so = new SerializedObject(view);
            so.FindProperty("_mainPanel").objectReferenceValue = main.gameObject;
            so.FindProperty("_createButton").objectReferenceValue = create;
            so.FindProperty("_findButton").objectReferenceValue = find;
            so.FindProperty("_nicknameInput").objectReferenceValue = nickname;
            so.FindProperty("_seedRow").objectReferenceValue = seedRow.gameObject;
            so.FindProperty("_seedInput").objectReferenceValue = seedInput;
            so.FindProperty("_findPanel").objectReferenceValue = findPanel.gameObject;
            so.FindProperty("_roomList").objectReferenceValue = content;
            so.FindProperty("_rowTemplate").objectReferenceValue = row;
            so.FindProperty("_emptyText").objectReferenceValue = empty;
            so.FindProperty("_addressInput").objectReferenceValue = address;
            so.FindProperty("_addressJoinButton").objectReferenceValue = addressJoin;
            so.FindProperty("_backButton").objectReferenceValue = back;
            so.FindProperty("_messageText").objectReferenceValue = message;
            so.FindProperty("_loadingOverlay").objectReferenceValue = loading.gameObject;
            so.FindProperty("_loadingText").objectReferenceValue = loadingText;
            so.ApplyModifiedPropertiesWithoutUndo();

            findPanel.gameObject.SetActive(false);
            loading.gameObject.SetActive(false);
            message.gameObject.SetActive(false);
        }

        private static RectTransform ScrollList(RectTransform parent, Placement place, out RectTransform content)
        {
            var area = MakePanel(parent, "RoomList", new Color(0f, 0f, 0f, .25f), place);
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

        private static LocalRoomRow RoomRow(RectTransform content)
        {
            var row = MakePanel(content, "RoomRowTemplate", RowColor, default);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 96;
            var name = MakeLabel(row, "Name", "방 이름", 32, _bold, Color.white, TextAnchor.LowerLeft, Left(24, 14, 700, 44));
            var detail = MakeLabel(row, "Detail", "방장 · 1/4명", 22, _font, Muted, TextAnchor.UpperLeft, Left(24, -26, 700, 34));
            var join = MakeButton(row, "JoinButton", "참가", 30, Accent, AccentText, Right(-16, 0, 180, 64));
            var component = row.gameObject.AddComponent<LocalRoomRow>();
            var so = new SerializedObject(component);
            so.FindProperty("_name").objectReferenceValue = name;
            so.FindProperty("_detail").objectReferenceValue = detail;
            so.FindProperty("_join").objectReferenceValue = join;
            so.ApplyModifiedPropertiesWithoutUndo();
            row.gameObject.SetActive(false);
            return component;
        }

        // ---- UI 조각 ----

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
            var text = MakeLabel(rect, "Text", "", size, _font, Color.white, TextAnchor.MiddleLeft, Stretch(14));
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            var hint = MakeLabel(rect, "Placeholder", placeholder, size, _font, new Color(1f, 1f, 1f, .3f), TextAnchor.MiddleLeft, Stretch(14));
            hint.fontStyle = FontStyle.Italic;
            field.textComponent = text;
            field.placeholder = hint;
            field.caretColor = Accent;
            field.selectionColor = new Color(Accent.r, Accent.g, Accent.b, .35f);
            return field;
        }

        // ---- 공통 ----

        // 로비를 0번(빌드 시작 씬)으로, 섬을 1번으로 둔다. 원래 있던 씬은 뒤에 그대로 남긴다.
        private static void UpdateBuildSettings()
        {
            var keep = EditorBuildSettings.scenes.Where(s => s.path != LobbyScenePath && s.path != IslandScenePath);
            var scenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(LobbyScenePath, true),
                new EditorBuildSettingsScene(IslandScenePath, true),
            };
            scenes.AddRange(keep);
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
