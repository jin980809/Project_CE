using Mirror;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 대기실 출발 → 섬이 열릴 때까지 화면을 가리는 로딩 화면.
    ///
    /// 왜 이렇게: 섬 방은 팀장님 LocalMulti의 네트워크 관리자로 연다. 그 관리자가 임시 로비 씬(LocalLobby)에 있어서
    /// 아웃게임 → 임시 로비 → 섬 순서로 씬을 거친다. 임시 로비 화면이 보이지 않게, 씬이 바뀌어도 남는(DontDestroyOnLoad) 화면으로 덮는다.
    /// 씬·프리팹 없이 코드로 만든다(임시 로비 씬을 고치지 않으려고).
    ///
    /// 모양(UI/UX 기획서 5.8): 종이 질감 배경 위에 섬 지도가 진행률만큼 노이즈 모양으로 그려지고(그려지는 경계는 연필선처럼 짙게),
    /// 다 되면 구름이 화면을 덮었다가 걷히며 섬이 보인다. 셰이더 대신 작은 텍스처를 CPU로 고쳐 그린다(지도 1장, 구름 1장).
    /// 너무 빨리 끝나도 지도가 다 그려지는 모습은 보이게 최소 시간을 둔다. 닫힐 때 만든 텍스처를 모두 지운다.
    ///
    /// 다 됐다고 보는 때: 아웃게임·임시 로비가 아닌 씬(섬)이 열리고 Mirror 접속이 준비(ready)된 뒤 잠깐.
    /// (Mirror localPlayer는 쓰지 않는다: 로컬 멀티는 씬의 생존자를 쓰고 네트워크 아바타는 따로 따라간다.)
    /// </summary>
    public sealed class IslandLoadingScreen : MonoBehaviour
    {
        // 임시 로비 씬 이름(OutgameFlow._islandLobbyScene 기본값과 같다).
        private const string LobbyScene = "LocalLobby";
        private const string OutgameScene = "Outgame";
        // 생존자가 생긴 뒤 화면이 자리 잡을 시간(카메라·HUD 첫 프레임).
        private const float SettleSeconds = .5f;
        // 이 시간이 지나도 섬에 못 들어가면 실패로 본다. 빌드에서 섬 생성이 50초 넘게 걸려 40초에서 3분으로 늘렸다(12-18).
        private const float GiveUpSeconds = 180f;
        // 1초 안에 끝나는 빠른 로딩에서도 지도가 그려지는 모습이 보이게 하는 최소 시간(기획서 5.8 확인 사항).
        private const float MinSeconds = 2.5f;
        // 다 된 뒤 구름이 덮는 시간, 구름이 걷히는 시간.
        private const float CloudInSeconds = .7f;
        private const float CloudOutSeconds = .6f;

        // 로딩바 구간. 섬에 들어가기 전(방 열기·방장 기다리기·이동)은 얼마나 걸릴지 몰라 천천히 차오르게 하고,
        // 섬을 만드는 동안은 실제 진행률(IslandLoadProgress)을 따라가고, 마지막 조금은 생존자를 깨우는 몫이다.
        private const float HostBeforeIsland = .08f;
        private const float GuestBeforeIsland = .35f;
        private const float IslandDone = .95f;
        // 로딩바가 목표를 따라가는 빠르기(초당). 최소 시간 동안 끝까지 차오르지 않게 이보다 빨라지지 않는다.
        private const float BarSpeed = .5f;

        // 로딩 화면 팁(기획서 6.01). 몇 초마다 바뀐다.
        private static readonly string[] Tips =
        {
            "{Bag} 키를 누르면 옷을 갈아입거나 아이템을 교체할 수 있어요.",
            "{Map} 키를 누르면 맵을 더 크게 확인해볼 수 있어요.",
            "피곤하거나 아플 때에는 쉬어야 합니다. 모닥불 옆에서 {Rest} 키를 누르세요. 물론 모닥불 옆이 아니어도 됩니다!",
        };
        private const float TipSeconds = 6f;

        private static readonly Color Ink = new Color(.24f, .16f, .08f, 1f);
        private static readonly Color InkMuted = new Color(.24f, .16f, .08f, .95f);
        private static readonly Color32 Pencil = new Color32(70, 52, 34, 255);

        private static IslandLoadingScreen _instance;

        private Text _title;
        private Text _status;
        private Text _tip;
        private RectTransform _barFill;
        private Button _close;
        private CanvasGroup _group;
        private RawImage _map;
        private RawImage _clouds;
        private float _startedAt;
        private float _readyAt = -1f;
        private float _doneAt = -1f;
        private bool _failed;
        private float _shown;
        // 섬 씬에 들어온 순간의 로딩바 값. 섬 만들기 진행률은 여기서부터 IslandDone까지 채운다.
        private float _islandFrom = -1f;

        // 지도 드로잉: 원본 픽셀, 같은 크기의 노이즈(0~1), 그려 넣을 텍스처.
        private Color32[] _mapSource;
        private float[] _mapNoise;
        private Color32[] _mapPixels;
        private Texture2D _mapTexture;
        private float _drawn = -1f;
        // 구름: 노이즈(0~1)와 텍스처.
        private float[] _cloudNoise;
        private Color32[] _cloudPixels;
        private Texture2D _cloudTexture;
        private Texture2D _paper;
        private Texture2D _logo;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _instance = null;

        /// <summary>로딩 화면을 띄운다. 이미 떠 있으면 처음부터 다시 잰다.</summary>
        public static void Show(Font font)
        {
            if (_instance == null)
            {
                var go = new GameObject(nameof(IslandLoadingScreen));
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<IslandLoadingScreen>();
                _instance.BuildUi(font);
            }

            _instance.Restart();
        }

        // 구름까지 다 걷혀 이 화면이 없어진 뒤에 섬 HUD가 나온다.
        private void OnEnable() => ProjectCE.Shared.UI.GameUi.Cover(this, true);

        private void OnDisable() => ProjectCE.Shared.UI.GameUi.Cover(this, false);

        private void Restart()
        {
            _startedAt = Time.unscaledTime;
            _readyAt = -1f;
            _doneAt = -1f;
            _failed = false;
            _shown = 0f;
            _islandFrom = -1f;
            _drawn = -1f;
            _title.text = "섬으로 가는 중";
            _close.gameObject.SetActive(false);
            _barFill.parent.gameObject.SetActive(true);
            _group.alpha = 1f;
            _clouds.enabled = false;
            SetBar(0f);
            DrawMap(0f);
            gameObject.SetActive(true);
        }

        private void Update()
        {
            ShowTip();
            if (_failed)
            {
                return;
            }

            if (_doneAt >= 0f)
            {
                Finish();
                return;
            }

            var scene = SceneManager.GetActiveScene().name;
            var onIsland = scene != LobbyScene && scene != OutgameScene;
            var elapsed = Time.unscaledTime - _startedAt;
            // 섬은 여러 프레임에 나눠 만든다(12-18). 다 만들고 접속 준비(Ready)까지 끝나야 놀 수 있다.
            var building = onIsland && IslandLoadProgress.Building;

            if (onIsland && !building && (NetworkClient.ready || !NetworkClient.active))
            {
                if (_readyAt < 0f)
                {
                    _readyAt = Time.unscaledTime;
                }

                Show(1f, "생존자를 깨우는 중");
                // 지도가 끝까지 그려지고 최소 시간이 지난 뒤 구름을 덮는다.
                if (Time.unscaledTime - _readyAt >= SettleSeconds && elapsed >= MinSeconds && _shown >= 1f)
                {
                    _doneAt = Time.unscaledTime;
                }
                return;
            }

            if (elapsed >= GiveUpSeconds)
            {
                Fail();
                return;
            }

            var host = NetworkServer.active || SessionLaunch.Role == SessionLaunch.Kind.Host;
            if (onIsland)
            {
                if (_islandFrom < 0f)
                {
                    _islandFrom = _shown;
                }

                if (building)
                {
                    Show(Mathf.Lerp(_islandFrom, IslandDone, IslandLoadProgress.Fraction), IslandLoadProgress.Step);
                }
                else
                {
                    // 섬은 다 됐고 방장과 접속 준비를 맞추는 중.
                    Show(IslandDone, "생존자를 깨우는 중");
                }
            }
            // 참가자는 접속해도 방장이 섬을 다 열 때까지 참가 확인(인증)을 기다린다. 그동안은 아래 "방장이 섬을 여는 중"을 보여 준다.
            else if (NetworkClient.isConnected && (host || (NetworkClient.connection != null && NetworkClient.connection.isAuthenticated)))
            {
                Show(Creep(elapsed, host ? HostBeforeIsland : GuestBeforeIsland, 1f), "섬으로 이동하는 중");
            }
            else if (host)
            {
                Show(Creep(elapsed, 0f, HostBeforeIsland, 2f), "방을 여는 중");
            }
            else
            {
                // 참가자는 방장이 섬을 다 열어야 들어갈 수 있다. 방장 진행률은 모르므로 천천히 차오르게만 한다.
                Show(Creep(elapsed, 0f, GuestBeforeIsland, 15f), "방장이 섬을 여는 중");
            }
        }

        // 구름이 덮고(지도·글자는 그 뒤에서 사라짐) → 화면 전체가 걷히며 섬이 보인다 → 닫는다.
        private void Finish()
        {
            float t = Time.unscaledTime - _doneAt;
            _clouds.enabled = true;
            if (t < CloudInSeconds)
            {
                DrawClouds(Smooth(t / CloudInSeconds));
                return;
            }

            DrawClouds(1f);
            float fade = (t - CloudInSeconds) / CloudOutSeconds;
            _group.alpha = 1f - Smooth(Mathf.Clamp01(fade));
            if (fade >= 1f)
            {
                Destroy(gameObject);
            }
        }

        private static float Smooth(float x) => x * x * (3f - 2f * x);

        // 로딩바를 목표 쪽으로 움직이고(뒤로 가지 않음) 밑에 지금 하는 일과 몇 %인지 적는다. 지도도 같은 만큼 그린다.
        private void Show(float target, string step)
        {
            if (target > _shown)
            {
                _shown = Mathf.Min(target, _shown + BarSpeed * Mathf.Min(Time.unscaledDeltaTime, .1f));
            }

            SetBar(_shown);
            DrawMap(_shown);
            _status.text = $"{step}{Dots()}  {Mathf.FloorToInt(_shown * 100f)}%";
        }

        private void SetBar(float value)
        {
            _barFill.anchorMax = new Vector2(Mathf.Clamp01(value), 1f);
        }

        private void ShowTip()
        {
            int index = (int)((Time.unscaledTime - _startedAt) / TipSeconds) % Tips.Length;
            _tip.text = "TIP  " + Tips[index]
                .Replace("{Bag}", GameKeys.Name(GameAction.Bag))
                .Replace("{Map}", GameKeys.Name(GameAction.Map))
                .Replace("{Rest}", GameKeys.Name(GameAction.Rest));
        }

        // 얼마나 걸릴지 모르는 기다림: from에서 to 쪽으로 차오르되 갈수록 느려진다(닿지는 않음).
        private static float Creep(float seconds, float from, float to, float tau = 4f) =>
            from + (to - from) * (1f - Mathf.Exp(-seconds / tau));

        // 실패해도 씬은 그대로 둔다(임시 로비에서 직접 다시 시도할 수 있게). 화면만 알려 주고 닫을 수 있게 한다.
        private void Fail()
        {
            _failed = true;
            _title.text = "섬에 들어가지 못했어요";
            _status.text = "방장이 방을 닫았거나 접속이 끊겼을 수 있어요.\n닫고 임시 로비에서 다시 시도해 주세요.";
            _close.gameObject.SetActive(true);
            _barFill.parent.gameObject.SetActive(false);
            Debug.LogWarning("[Outgame] 출발 뒤 " + GiveUpSeconds + "초 안에 섬에 들어가지 못했습니다. 현재 씬: " + SceneManager.GetActiveScene().name);
        }

        private static string Dots() => new string('.', 1 + (int)(Time.unscaledTime * 2f) % 3);

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }

            // 로딩이 끝나면 로딩 리소스를 바로 놓는다(기획서 5.8 확인 사항).
            if (_mapTexture != null) Destroy(_mapTexture);
            if (_cloudTexture != null) Destroy(_cloudTexture);
            if (_paper != null) Resources.UnloadAsset(_paper);
            if (_logo != null) Resources.UnloadAsset(_logo);
        }

        // ---- 지도 드로잉·구름

        // 진행률 t만큼 지도를 드러낸다. 노이즈 값이 t보다 작은 곳이 그려진 곳이고, 그 경계 띠는 연필색으로 칠해 선을 긋는 것처럼 보인다.
        private void DrawMap(float t)
        {
            if (_mapTexture == null || Mathf.Abs(t - _drawn) < .004f) return;
            _drawn = t;
            // 0에서도 몇 군데는 연필선이 보이고, 1이면 전부 드러나게 범위를 조금 넓힌다.
            float edge = t * 1.08f - .04f, band = .045f;
            for (int i = 0; i < _mapSource.Length; i++)
            {
                var src = _mapSource[i];
                float n = _mapNoise[i];
                if (n > edge + band)
                {
                    _mapPixels[i] = new Color32(src.r, src.g, src.b, 0);
                }
                else if (n > edge)
                {
                    // 연필선: 원래 그림의 모양(알파) 그대로 짙은 갈색.
                    float k = 1f - (n - edge) / band;
                    _mapPixels[i] = new Color32(Pencil.r, Pencil.g, Pencil.b, (byte)(src.a * Mathf.Clamp01(k * 1.4f) * .9f));
                }
                else
                {
                    _mapPixels[i] = src;
                }
            }

            _mapTexture.SetPixels32(_mapPixels);
            _mapTexture.Apply(false);
        }

        // 구름이 덮는 정도 k(0~1). 구름 노이즈가 1-k보다 큰 곳부터 하얗게 덮인다.
        private void DrawClouds(float k)
        {
            if (_cloudTexture == null) return;
            float edge = 1f - k * 1.15f;
            for (int i = 0; i < _cloudNoise.Length; i++)
            {
                float a = Mathf.Clamp01((_cloudNoise[i] - edge) / .12f);
                byte shade = (byte)(226 + 29 * Mathf.Clamp01(_cloudNoise[i]));
                _cloudPixels[i] = new Color32(shade, shade, (byte)Mathf.Min(255, shade + 6), (byte)(255 * a));
            }

            _cloudTexture.SetPixels32(_cloudPixels);
            _cloudTexture.Apply(false);
        }

        // 여러 겹의 값 노이즈(0~1). 지도·구름 디졸브가 같이 쓴다(기획서의 "노이즈 마스크 1장 공용").
        private static float[] Noise(int width, int height, float scale, int seed)
        {
            var result = new float[width * height];
            float ox = seed * 13.7f, oy = seed * 7.3f;
            float min = float.MaxValue, max = float.MinValue;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float u = x / scale, v = y / scale, sum = 0f, amp = 1f, total = 0f;
                    for (int o = 0; o < 4; o++)
                    {
                        sum += Mathf.PerlinNoise(ox + u, oy + v) * amp;
                        total += amp;
                        u *= 2.1f;
                        v *= 2.1f;
                        amp *= .5f;
                    }

                    float value = sum / total;
                    result[y * width + x] = value;
                    if (value < min) min = value;
                    if (value > max) max = value;
                }
            }

            // 0~1로 고르게 펴서 진행률과 그려진 넓이가 비슷하게 맞도록.
            float range = Mathf.Max(.0001f, max - min);
            for (int i = 0; i < result.Length; i++) result[i] = (result[i] - min) / range;
            return result;
        }

        // 작은 노이즈(가로 sw)를 width x height로 부드럽게(bilinear) 늘린다.
        private static float[] Upsample(float[] small, int sw, int width, int height)
        {
            int sh = small.Length / sw;
            var result = new float[width * height];
            for (int y = 0; y < height; y++)
            {
                float fy = Mathf.Min(y / 4f, sh - 1.001f);
                int y0 = (int)fy;
                float ty = fy - y0;
                for (int x = 0; x < width; x++)
                {
                    float fx = Mathf.Min(x / 4f, sw - 1.001f);
                    int x0 = (int)fx;
                    float tx = fx - x0;
                    float a = Mathf.Lerp(small[y0 * sw + x0], small[y0 * sw + x0 + 1], tx);
                    float b = Mathf.Lerp(small[(y0 + 1) * sw + x0], small[(y0 + 1) * sw + x0 + 1], tx);
                    result[y * width + x] = Mathf.Lerp(a, b, ty);
                }
            }

            return result;
        }

        private void LoadArt()
        {
            _paper = Resources.Load<Texture2D>("Shared/UI/Loading/PaperBack");
            _logo = Resources.Load<Texture2D>("Shared/UI/Loading/Logo");

            // 지도는 픽셀을 고쳐 그려야 해서 PNG 바이트(.bytes)로 읽어 읽기 가능한 텍스처를 만든다.
            var bytes = Resources.Load<TextAsset>("Shared/UI/Loading/IslandMap");
            if (bytes != null)
            {
                var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (source.LoadImage(bytes.bytes, false))
                {
                    _mapSource = source.GetPixels32();
                    _mapPixels = new Color32[_mapSource.Length];
                    // 큰 그림 크기 그대로 노이즈를 만들면 출발을 누른 순간 끊기므로 1/4 크기로 만들어 늘린다.
                    _mapNoise = Upsample(Noise(source.width / 4 + 1, source.height / 4 + 1, 22f, Random.Range(0, 1000)), source.width / 4 + 1, source.width, source.height);
                    _mapTexture = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                }

                Destroy(source);
                Resources.UnloadAsset(bytes);
            }

            // 구름은 화면 비율(16:9)의 작은 텍스처를 늘려 쓴다(부드럽게 퍼져 보이게 bilinear).
            const int cw = 192, ch = 108;
            _cloudNoise = Noise(cw, ch, 26f, Random.Range(0, 1000));
            _cloudPixels = new Color32[cw * ch];
            _cloudTexture = new Texture2D(cw, ch, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        }

        private void BuildUi(Font font)
        {
            LoadArt();
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // 임시 로비 UI·섬 HUD보다 위
            canvas.sortingOrder = 1000;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            gameObject.AddComponent<GraphicRaycaster>();
            _group = gameObject.AddComponent<CanvasGroup>();

            // 뒤 화면을 누르지 못하게 배경도 클릭을 받는다. 그림이 없으면 어두운 단색.
            var background = Panel(transform, "Background", new Color(.12f, .1f, .07f, 1f));
            Stretch(background);
            if (_paper != null)
            {
                var paper = Raw(background, "Paper", _paper, Color.white);
                Stretch(paper.rectTransform);
                // 화면 비율이 달라도 종이가 찌그러지지 않게 화면을 덮도록 키운다.
                var fitter = paper.gameObject.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fitter.aspectRatio = _paper.width / (float)_paper.height;
                // 가장자리를 어둡게(책상 위 종이처럼).
                var shade = Panel(background, "Shade", new Color(.1f, .07f, .03f, .18f));
                Stretch(shade);
                shade.GetComponent<Image>().raycastTarget = false;
            }

            if (_logo != null)
            {
                var logo = Raw(background, "Logo", _logo, Color.white);
                // 12-22 피드백: 로고는 오른쪽 위(왼쪽 위는 지도 그림과 가까워 답답해 보였다).
                Corner(logo.rectTransform, new Vector2(1f, 1f), new Vector2(-40f, -26f), new Vector2(380f, 380f * _logo.height / _logo.width));
            }

            if (_mapTexture != null)
            {
                _map = Raw(background, "Map", _mapTexture, Color.white);
                float h = 640f, w = h * _mapTexture.width / _mapTexture.height;
                Place(_map.rectTransform, new Vector2(0f, 90f), new Vector2(w, h));
            }

            _title = Label(background, "Title", 52, font, Ink, FontStyle.Bold);
            Place(_title.rectTransform, new Vector2(0f, -268f), new Vector2(1400f, 70f));
            // 로딩바: 연필로 그린 듯한 얇은 틀 안에 짙은 잉크가 왼쪽부터 찬다(anchorMax.x가 진행률).
            var barFrame = Panel(background, "ProgressBar", new Color(Ink.r, Ink.g, Ink.b, .55f));
            Place(barFrame, new Vector2(0f, -318f), new Vector2(904f, 18f));
            barFrame.GetComponent<Image>().raycastTarget = false;
            var barBack = Panel(barFrame, "Back", new Color(.93f, .87f, .72f, 1f));
            Stretch(barBack);
            barBack.offsetMin = new Vector2(2f, 2f);
            barBack.offsetMax = new Vector2(-2f, -2f);
            barBack.GetComponent<Image>().raycastTarget = false;
            _barFill = Panel(barBack, "Fill", new Color(.78f, .45f, .16f, 1f));
            _barFill.GetComponent<Image>().raycastTarget = false;
            _barFill.anchorMin = Vector2.zero;
            _barFill.anchorMax = new Vector2(0f, 1f);
            _barFill.offsetMin = _barFill.offsetMax = Vector2.zero;

            // 로딩바 밑에 지금 하는 일과 %를 적는다.
            _status = Label(background, "Status", 28, font, InkMuted, FontStyle.Normal);
            Place(_status.rectTransform, new Vector2(0f, -372f), new Vector2(1400f, 90f));

            _tip = Label(background, "Tip", 24, font, InkMuted, FontStyle.Normal);
            Corner(_tip.rectTransform, new Vector2(.5f, 0f), new Vector2(0f, 34f), new Vector2(1500f, 60f));

            var closeRect = Panel(background, "CloseButton", new Color(.42f, .28f, .17f, 1f));
            Place(closeRect, new Vector2(0f, -470f), new Vector2(320f, 80f));
            _close = closeRect.gameObject.AddComponent<Button>();
            _close.targetGraphic = closeRect.GetComponent<Image>();
            var closeText = Label(closeRect, "Text", 30, font, Color.white, FontStyle.Bold);
            closeText.text = "닫기";
            Stretch(closeText.rectTransform);
            _close.onClick.AddListener(() => Destroy(gameObject));

            // 구름은 모든 것 위(다 되면 덮는다).
            _clouds = Raw(background, "Clouds", _cloudTexture, Color.white);
            Stretch(_clouds.rectTransform);
            _clouds.enabled = false;
        }

        private static RectTransform Panel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.AddComponent<Image>().color = color;
            return (RectTransform)go.transform;
        }

        private static RawImage Raw(Transform parent, string name, Texture texture, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<RawImage>();
            image.texture = texture;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static Text Label(Transform parent, string name, int size, Font font, Color color, FontStyle style)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            return text;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void Place(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void Corner(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
