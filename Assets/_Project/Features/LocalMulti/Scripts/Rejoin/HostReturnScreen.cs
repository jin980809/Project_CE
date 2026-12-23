using System;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 방장을 기다리는 화면(<see cref="HostReturnWait"/>). 남은 시간과 "메인 화면으로" 버튼이 있다.
    /// 씬·프리팹 없이 코드로 만든다: 끊기면 임시 로비 씬이 열리는데, 그 씬을 고치지 않고 위를 덮으려고.
    /// </summary>
    public sealed class HostReturnScreen : MonoBehaviour
    {
        private Text _title;
        private Text _status;
        private Text _time;
        private Button _leave;

        /// <summary>남은 시간을 세는 중인지.</summary>
        public bool Counting { get; private set; }

        /// <summary>"메인 화면으로"를 눌렀는지. 확인 창 없이 바로 나간다(기획 답변 12/02).</summary>
        public bool LeavePressed { get; private set; }

        // 섬으로 돌아왔을 때 이 화면이 없어진 뒤에 섬 HUD가 나온다.
        private void OnEnable() => ProjectCE.Shared.UI.GameUi.Cover(this, true);

        private void OnDisable() => ProjectCE.Shared.UI.GameUi.Cover(this, false);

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

            var font = FindFont();
            // 뒤의 임시 로비 버튼을 누르지 못하게 배경이 클릭을 받는다.
            var background = Panel(transform, "Background", new Color(.035f, .05f, .05f, 1f));
            Stretch(background);

            _title = Label(background, "Title", 64, font, new Color(.93f, .76f, .42f, 1f), FontStyle.Bold);
            Place(_title.rectTransform, new Vector2(0f, 150f), new Vector2(1400f, 90f));
            _status = Label(background, "Status", 32, font, new Color(1f, 1f, 1f, .7f), FontStyle.Normal);
            Place(_status.rectTransform, new Vector2(0f, 60f), new Vector2(1500f, 60f));
            _time = Label(background, "Time", 72, font, Color.white, FontStyle.Bold);
            Place(_time.rectTransform, new Vector2(0f, -50f), new Vector2(600f, 100f));

            var button = Panel(background, "LeaveButton", new Color(.15f, .2f, .19f, 1f));
            Place(button, new Vector2(0f, -200f), new Vector2(360f, 84f));
            _leave = button.gameObject.AddComponent<Button>();
            _leave.targetGraphic = button.GetComponent<Image>();
            _leave.onClick.AddListener(() => LeavePressed = true);
            var text = Label(button, "Text", 30, font, Color.white, FontStyle.Bold);
            text.text = "메인 화면으로";
            Stretch(text.rectTransform);
        }

        // 끊긴 순간에는 섬 HUD가 쓰던 Pretendard가 메모리에 있다. 없으면 기본 글꼴(한글은 윈도우 글꼴로 보임).
        private static Font FindFont()
        {
            foreach (var font in Resources.FindObjectsOfTypeAll<Font>())
                if (font.name.StartsWith("Pretendard", StringComparison.Ordinal)) return font;
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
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
            text.font = font;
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
