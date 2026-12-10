using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 비행기를 고친 뒤 방장이 기장에게 말을 걸면 뜨는 선택지(떠난다 / 아직 남는다). <see cref="FuelCarrier"/>가 연다.
    /// 지금 넣은 연료통 개수를 함께 보여 주고, 모자라면 실패한다고 미리 알려 준다.
    /// 마우스로 누르거나 1(떠난다)·2/Esc(남는다)로 고른다.
    /// </summary>
    public sealed class DepartMenu : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }

        private static DepartMenu _instance;
        private GUIStyle _title, _body, _button;
        private int _openedFrame;

        private static EscapeTuning T => EscapeTuning.Current;

        public static void Open(GameObject owner)
        {
            if (IsOpen || EscapeFuel.Departing) return;
            if (_instance == null)
            {
                _instance = owner.GetComponent<DepartMenu>();
                if (_instance == null) _instance = owner.AddComponent<DepartMenu>();
            }
            _instance._openedFrame = Time.frameCount;
            _instance.enabled = true;
            SetOpen(true);
        }

        private static void SetOpen(bool open)
        {
            IsOpen = open;
            PlayerFocus.CursorNeeded = open;
            if (!open && _instance != null) _instance.enabled = false;
        }

        private void OnDisable()
        {
            if (IsOpen) SetOpen(false);
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void Update()
        {
            if (!IsOpen) return;
            // 기장이 멀어지거나(밀려남 등) 이미 떠나는 중이면 닫는다.
            var captain = CaptainNpc.Current;
            if (EscapeFuel.Departing || captain == null || !captain.InRange(transform.position))
            {
                SetOpen(false);
                return;
            }
            var keyboard = Keyboard.current;
            // 연 프레임의 E가 다른 키로 읽히지 않게 한 프레임 넘긴다.
            if (keyboard == null || Time.frameCount == _openedFrame) return;
            if (keyboard.digit1Key.wasPressedThisFrame) Choose(true);
            else if (keyboard.digit2Key.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame) Choose(false);
        }

        private static void Choose(bool depart)
        {
            SetOpen(false);
            if (depart) EscapeFuel.RequestDepart();
        }

        private void OnGUI()
        {
            if (!IsOpen) return;
            float s = Mathf.Clamp(Screen.width / 1280f, .6f, 1.5f);
            if (_title == null)
            {
                _title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                _title.normal.textColor = Color.white;
                _body = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
                _body.normal.textColor = new Color(.9f, .9f, .9f);
                _button = new GUIStyle(GUI.skin.button);
            }
            _title.fontSize = Mathf.RoundToInt(22 * s);
            _body.fontSize = Mathf.RoundToInt(16 * s);
            _button.fontSize = Mathf.RoundToInt(17 * s);

            var box = new Rect(Screen.width * .5f - 220 * s, Screen.height * .5f - 110 * s, 440 * s, 220 * s);
            var old = GUI.color;
            GUI.color = new Color(.03f, .04f, .05f, .9f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = old;

            int cans = EscapeFuel.CansPoured;
            string info = EscapeFuel.Ready
                ? "연료통 " + cans + " / " + T.RequiredCans + "\n연료가 충분해. 지금 떠나면 섬을 벗어날 수 있어."
                : "연료통 " + cans + " / " + T.RequiredCans + "\n연료가 모자라. 지금 떠나면 돌아오게 될 거야.";
            GUI.Label(new Rect(box.x, box.y + 14 * s, box.width, 34 * s), "비행기로 떠날까?", _title);
            GUI.Label(new Rect(box.x + 20 * s, box.y + 52 * s, box.width - 40 * s, 80 * s), info, _body);
            float bw = 170 * s, bh = 42 * s, by = box.yMax - bh - 18 * s;
            if (GUI.Button(new Rect(box.center.x - bw - 10 * s, by, bw, bh), "[1] 떠난다", _button)) Choose(true);
            if (GUI.Button(new Rect(box.center.x + 10 * s, by, bw, bh), "[2] 아직 남는다", _button)) Choose(false);
        }
    }
}
