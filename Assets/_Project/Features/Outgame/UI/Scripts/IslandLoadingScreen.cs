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
    /// 다 됐다고 보는 때: 아웃게임·임시 로비가 아닌 씬(섬)이 열리고 Mirror 접속이 준비(ready)된 뒤 잠깐.
    /// 섬은 씬 Awake에서 바로 만들어지고 내 생존자는 씬에 처음부터 있어서, 씬이 열리고 준비되면 놀 수 있다.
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

        private static IslandLoadingScreen _instance;

        // 로딩바 구간. 섬에 들어가기 전(방 열기·방장 기다리기·이동)은 얼마나 걸릴지 몰라 천천히 차오르게 하고,
        // 섬을 만드는 동안은 실제 진행률(IslandLoadProgress)을 따라가고, 마지막 조금은 생존자를 깨우는 몫이다.
        private const float HostBeforeIsland = .08f;
        private const float GuestBeforeIsland = .35f;
        private const float IslandDone = .95f;
        // 로딩바가 목표를 따라가는 빠르기(초당). 섬 만들기의 한 단계가 끝나면 튀지 않고 조금씩 따라간다.
        private const float BarSpeed = 1.2f;

        private Text _title;
        private Text _status;
        private RectTransform _barFill;
        private Button _close;
        private float _startedAt;
        private float _readyAt = -1f;
        private bool _failed;
        private float _shown;
        // 섬 씬에 들어온 순간의 로딩바 값. 섬 만들기 진행률은 여기서부터 IslandDone까지 채운다.
        private float _islandFrom = -1f;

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

        private void Restart()
        {
            _startedAt = Time.unscaledTime;
            _readyAt = -1f;
            _failed = false;
            _shown = 0f;
            _islandFrom = -1f;
            _title.text = "섬으로 가는 중";
            _close.gameObject.SetActive(false);
            _barFill.parent.gameObject.SetActive(true);
            SetBar(0f);
            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (_failed)
            {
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

                if (Time.unscaledTime - _readyAt >= SettleSeconds)
                {
                    Destroy(gameObject);
                }

                Show(1f, "생존자를 깨우는 중");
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

        // 로딩바를 목표 쪽으로 움직이고(뒤로 가지 않음) 밑에 지금 하는 일과 몇 %인지 적는다.
        private void Show(float target, string step)
        {
            if (target > _shown)
            {
                _shown = Mathf.Min(target, _shown + BarSpeed * Mathf.Min(Time.unscaledDeltaTime, .1f));
            }

            SetBar(_shown);
            _status.text = $"{step}{Dots()}  {Mathf.FloorToInt(_shown * 100f)}%";
        }

        private void SetBar(float value)
        {
            _barFill.anchorMax = new Vector2(Mathf.Clamp01(value), 1f);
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
        }

        private void BuildUi(Font font)
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // 임시 로비 UI·섬 HUD보다 위
            canvas.sortingOrder = 1000;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            gameObject.AddComponent<GraphicRaycaster>();

            // 뒤 화면을 누르지 못하게 배경도 클릭을 받는다.
            var background = Panel(transform, "Background", new Color(.035f, .05f, .05f, 1f));
            Stretch(background);

            _title = Label(background, "Title", 64, font, new Color(.93f, .76f, .42f, 1f), FontStyle.Bold);
            Place(_title.rectTransform, new Vector2(0f, 60f), new Vector2(1400f, 90f));
            // 로딩바: 어두운 틀 안에 제목과 같은 색으로 왼쪽부터 찬다(anchorMax.x가 진행률).
            var barBack = Panel(background, "ProgressBar", new Color(1f, 1f, 1f, .08f));
            Place(barBack, new Vector2(0f, -30f), new Vector2(900f, 18f));
            barBack.GetComponent<Image>().raycastTarget = false;
            _barFill = Panel(barBack, "Fill", new Color(.93f, .76f, .42f, 1f));
            _barFill.GetComponent<Image>().raycastTarget = false;
            _barFill.anchorMin = Vector2.zero;
            _barFill.anchorMax = new Vector2(0f, 1f);
            _barFill.offsetMin = _barFill.offsetMax = Vector2.zero;

            // 로딩바 밑에 지금 하는 일과 %를 적는다.
            _status = Label(background, "Status", 32, font, new Color(1f, 1f, 1f, .7f), FontStyle.Normal);
            Place(_status.rectTransform, new Vector2(0f, -100f), new Vector2(1400f, 110f));

            var closeRect = Panel(background, "CloseButton", new Color(.15f, .2f, .19f, 1f));
            Place(closeRect, new Vector2(0f, -240f), new Vector2(320f, 80f));
            _close = closeRect.gameObject.AddComponent<Button>();
            _close.targetGraphic = closeRect.GetComponent<Image>();
            var closeText = Label(closeRect, "Text", 30, font, Color.white, FontStyle.Bold);
            closeText.text = "닫기";
            Stretch(closeText.rectTransform);
            _close.onClick.AddListener(() => Destroy(gameObject));
        }

        private static RectTransform Panel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.AddComponent<Image>().color = color;
            return (RectTransform)go.transform;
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
    }
}
