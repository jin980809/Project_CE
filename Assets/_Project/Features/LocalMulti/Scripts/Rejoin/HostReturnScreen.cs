using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 방장을 기다리는 화면(<see cref="HostReturnWait"/>). 남은 시간과 "메인 화면으로" 버튼이 있다. 섬에서 나갈 때도 이 화면으로 임시 로비를 가린다(<see cref="LocalSessionWatch"/>).
    /// 모양은 섬 로딩 화면과 같게 맞췄다(12-28).
    /// 씬·프리팹 없이 코드로 만든다: 끊기면 임시 로비 씬이 열리는데, 그 씬을 고치지 않고 위를 덮으려고.
    /// </summary>
    public sealed class HostReturnScreen : MonoBehaviour
    {
        private static readonly Color Ink = new Color(.24f, .16f, .08f, 1f);
        private static readonly Color TimeInk = new Color(.62f, .3f, .08f, 1f);

        private Text _title;
        private Text _status;
        private Text _time;
        private Button _leave;
        private Texture2D _mapTexture;

        /// <summary>남은 시간을 세는 중인지.</summary>
        public bool Counting { get; private set; }

        /// <summary>"메인 화면으로"를 눌렀는지. 확인 창 없이 바로 나간다(기획 답변 12/02).</summary>
        public bool LeavePressed { get; private set; }

        // 섬으로 돌아왔을 때 이 화면이 없어진 뒤에 섬 HUD가 나온다.
        private void OnEnable() => GameUi.Cover(this, true);

        private void OnDisable() => GameUi.Cover(this, false);

        private void OnDestroy()
        {
            if (_mapTexture != null) Destroy(_mapTexture);
        }

        public static HostReturnScreen Show(Transform owner)
        {
            var go = new GameObject(nameof(HostReturnScreen));
            go.transform.SetParent(owner, false);
            var screen = go.AddComponent<HostReturnScreen>();
            screen.Build();
            return screen;
        }

        /// <param name="left">남은 시간(초). null이면 시간을 세지 않는다.</param>
        public void SetStatus(string text, float? left)
        {
            _title.text = "방장을 기다리는 중";
            _status.text = text;
            _leave.gameObject.SetActive(!LeavePressed);
            Counting = left != null;
            _time.gameObject.SetActive(Counting);
            if (left != null) SetLeft(left.Value);
        }

        public void SetLeft(float seconds)
        {
            int whole = Mathf.CeilToInt(seconds);
            _time.text = $"{whole / 60}:{whole % 60:00}";
        }

        /// <summary>방장과 다시 이어져 섬을 여는 중. 이제 나가기 버튼이 필요 없다.</summary>
        public void ShowEntering() => Only("섬으로 돌아가는 중", "잠시만 기다려 주세요.");

        /// <summary>기다리기를 끝내고 메인 화면으로 가는 중.</summary>
        public void ShowLeaving() => Only("메인 화면으로 가는 중", "");

        private void Only(string title, string status)
        {
            _title.text = title;
            _status.text = status;
            Counting = false;
            _time.gameObject.SetActive(false);
            _leave.gameObject.SetActive(false);
        }

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // 임시 로비 UI·섬 HUD보다 위
            canvas.sortingOrder = 1000;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = .5f;
            gameObject.AddComponent<GraphicRaycaster>();

            BuildPaper(out var background);

            _title = Label(background, "Title", 52, GameUi.BoldFont, Ink);
            Place(_title.rectTransform, new Vector2(0f, -268f), new Vector2(1400f, 70f));
            _status = Label(background, "Status", 28, GameUi.Font, Ink);
            Place(_status.rectTransform, new Vector2(0f, -328f), new Vector2(1500f, 50f));
            _time = Label(background, "Time", 44, GameUi.BoldFont, TimeInk);
            Place(_time.rectTransform, new Vector2(0f, -384f), new Vector2(600f, 60f));

            var button = Panel(background, "LeaveButton", Color.white);
            Place(button, new Vector2(0f, -468f), new Vector2(320f, 80f));
            var face = button.GetComponent<Image>();
            face.sprite = Resources.Load<Sprite>("Shared/UI/Ingame/Frames/Button");
            if (face.sprite != null) face.type = Image.Type.Sliced;
            else face.color = new Color(.42f, .28f, .17f, 1f);
            _leave = button.gameObject.AddComponent<Button>();
            _leave.targetGraphic = face;
            _leave.onClick.AddListener(() => LeavePressed = true);
            var text = Label(button, "Text", 28, GameUi.BoldFont, GameUi.Paper);
            text.text = "메인 화면으로";
            Stretch(text.rectTransform);
        }

        // 섬 로딩 화면(IslandLoadingScreen)과 같은 그림·자리: 종이 배경, 가운데 섬 지도, 오른쪽 위 로고.
        // 그 화면은 다른 어셈블리(Outgame.UI)에 있어 부를 수 없어서 같은 그림을 여기서 놓는다.
        private void BuildPaper(out RectTransform background)
        {
            // 뒤의 임시 로비 버튼을 누르지 못하게 배경이 클릭을 받는다.
            background = Panel(transform, "Background", new Color(.86f, .78f, .62f, 1f));
            Stretch(background);

            var paper = Resources.Load<Texture2D>("Shared/UI/Loading/PaperBack");
            if (paper != null)
            {
                var sheet = Raw(background, "Paper", paper);
                Stretch(sheet.rectTransform);
                // 화면 비율이 달라도 종이가 찌그러지지 않게 화면을 덮도록 키운다.
                var fitter = sheet.gameObject.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fitter.aspectRatio = paper.width / (float)paper.height;
                var shade = Panel(background, "Shade", new Color(.1f, .07f, .03f, .18f));
                Stretch(shade);
                shade.GetComponent<Image>().raycastTarget = false;
            }

            var logo = Resources.Load<Texture2D>("Shared/UI/Loading/Logo");
            if (logo != null)
            {
                var rect = Raw(background, "Logo", logo).rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
                rect.anchoredPosition = new Vector2(-40f, -26f);
                rect.sizeDelta = new Vector2(380f, 380f * logo.height / logo.width);
            }

            // 지도는 로딩 화면이 픽셀을 고쳐 그리려고 PNG 바이트로 두었다.
            var bytes = Resources.Load<TextAsset>("Shared/UI/Loading/IslandMap");
            if (bytes == null) return;
            _mapTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            if (!_mapTexture.LoadImage(bytes.bytes, true)) return;
            const float height = 640f;
            Place(Raw(background, "Map", _mapTexture).rectTransform, new Vector2(0f, 90f),
                new Vector2(height * _mapTexture.width / _mapTexture.height, height));
        }

        private static RawImage Raw(Transform parent, string name, Texture texture)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
            return image;
        }

        private static RectTransform Panel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.AddComponent<Image>().color = color;
            return (RectTransform)go.transform;
        }

        private static Text Label(Transform parent, string name, int size, Font font, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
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
