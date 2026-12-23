using UnityEngine;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 머리 위 말풍선. 화면에 그리는 UI(IMGUI)라 카메라가 돌아도 늘 정면으로 보이고, 멀거나 뒤에 있으면 그리지 않는다.
    /// 다른 HUD(닉네임·안내)와 같은 방식이라 Canvas·프리팹 없이 붙이기만 하면 된다.
    /// 머리 위치는 Humanoid Head 뼈로 찾고(IDLE 호흡에 맞춰 같이 움직임), 없으면 모델 높이로 잡는다.
    /// </summary>
    public sealed class SpeechBubble : MonoBehaviour
    {
        private const float FadeIn = .15f, FadeOut = .4f;
        private const float AboveHead = .42f;

        private static Texture2D _round, _tail;
        private static readonly Color Paper = new Color(.98f, .96f, .9f, 1f);
        private static readonly Color Ink = new Color(.16f, .13f, .1f, 1f);

        private string _text;
        private float _shownAt, _until, _maxDistance = 40f;
        private Transform _head;
        private float _height = 1.8f;
        private GUIStyle _style;

        private void Start()
        {
            var animator = GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman) _head = animator.GetBoneTransform(HumanBodyBones.Head);
            var renderers = GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                _height = Mathf.Max(.5f, bounds.max.y - transform.position.y);
            }
        }

        public void Show(string text, float seconds, float maxDistance)
        {
            _text = text;
            _shownAt = Time.time;
            _until = Time.time + seconds;
            _maxDistance = maxDistance;
        }

        private void OnGUI()
        {
            if (ProjectCE.Shared.UI.GameUi.Covered) return;
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(_text) || Time.time >= _until) return;
            var cam = Camera.main;
            if (cam == null) return;
            var top = _head != null ? _head.position + Vector3.up * AboveHead : transform.position + Vector3.up * (_height + .25f);
            if ((top - cam.transform.position).sqrMagnitude > _maxDistance * _maxDistance) return;
            var screen = cam.WorldToScreenPoint(top);
            if (screen.z <= 0f) return;

            EnsureStyle();
            float s = Mathf.Clamp(Screen.width / 1280f, .6f, 1.5f);
            _style.fontSize = Mathf.RoundToInt(17 * s);
            _style.padding = new RectOffset(Mathf.RoundToInt(14 * s), Mathf.RoundToInt(14 * s), Mathf.RoundToInt(9 * s), Mathf.RoundToInt(10 * s));
            var content = new GUIContent(_text);
            float maxWidth = 320 * s;
            float width = Mathf.Min(maxWidth, _style.CalcSize(content).x + 2f);
            float height = _style.CalcHeight(content, width);
            float tail = 12 * s;
            // IMGUI는 왼쪽 위가 원점이라 y를 뒤집는다. 꼬리 끝이 머리 위 점에 오게 한다.
            float x = screen.x - width * .5f;
            float y = Screen.height - screen.y - height - tail;
            float alpha = Mathf.Min(Mathf.Clamp01((Time.time - _shownAt) / FadeIn), Mathf.Clamp01((_until - Time.time) / FadeOut));

            var oldColor = GUI.color;
            var oldBackground = GUI.backgroundColor;
            // 그림자 → 종이(둥근 사각형 + 꼬리) → 글자. 흰 텍스처에 색을 입혀 그린다.
            GUI.color = new Color(0f, 0f, 0f, .25f * alpha);
            GUI.DrawTexture(new Rect(x + 2 * s, y + 3 * s, width, height), _round);
            GUI.color = new Color(Paper.r, Paper.g, Paper.b, alpha);
            GUI.DrawTexture(new Rect(screen.x - tail * .6f, y + height - 1, tail * 1.2f, tail), _tail);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.backgroundColor = Paper;
            GUI.Label(new Rect(x, y, width, height), content, _style);
            GUI.color = oldColor;
            GUI.backgroundColor = oldBackground;
        }

        private void EnsureStyle()
        {
            if (_round == null) _round = MakeRound(32, 12);
            if (_tail == null) _tail = MakeTail(16, 12);
            if (_style != null) return;
            _style = new GUIStyle(GUI.skin.label)
            {
                font = ProjectCE.Shared.UI.GameUi.Font,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                border = new RectOffset(12, 12, 12, 12),
            };
            _style.normal.background = _round;
            _style.normal.textColor = Ink;
        }

        // 흰 둥근 사각형(가장자리 부드럽게). 색은 GUI.color로 입힌다. 9칸 늘이기(border)로 크기에 맞춘다.
        private static Texture2D MakeRound(int size, int radius)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x + .5f, radius, size - radius);
                    float cy = Mathf.Clamp(y + .5f, radius, size - radius);
                    float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(cx, cy));
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(radius - d + .5f)));
                }
            texture.Apply();
            return texture;
        }

        // 아래를 가리키는 꼬리(흰 삼각형). 위쪽이 넓고 아래 끝이 뾰족하다.
        private static Texture2D MakeTail(int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < height; y++)
            {
                // 텍스처 y=0이 아래(뾰족한 끝).
                float half = width * .5f * (y + .5f) / height;
                for (int x = 0; x < width; x++)
                {
                    float dx = Mathf.Abs(x + .5f - width * .5f);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(half - dx + .5f)));
                }
            }
            texture.Apply();
            return texture;
        }
    }
}
