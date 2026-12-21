using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.UI
{
    /// <summary>
    /// Core <see cref="GamePopup"/>에 들어온 팝업을 그린다(UI/UX 기획서 3장).
    /// 숏 팝업은 화면 위 가운데에 잠깐 떴다가 사라지고, 클로즈 팝업은 가운데에 떠서 버튼(또는 Enter/Esc)을 눌러야 닫힌다.
    /// SurvivalHud가 같은 오브젝트에 붙인다.
    /// </summary>
    public sealed class PopupHud : MonoBehaviour
    {
        const float ToastWidth = 320, ToastHeight = 30, ToastGap = 6, ToastTop = 64, FadeSeconds = .25f;
        const float PopupWidth = 300, Pad = 18, ButtonHeight = 32;

        // 팝업을 띄우기 전 커서 요청. 팝업이 닫힐 때 원래대로 돌려 다른 창(가방 등)의 커서를 끄지 않게 한다.
        bool cursorBefore, holdingCursor;
        int selected;

        private void Update()
        {
            GamePopup.Expire();
            var keys = Keyboard.current;
            if (!GamePopup.IsOpen || keys == null) return;
            if (keys.escapeKey.wasPressedThisFrame) Answer(false);
            else if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame) Answer(selected == 0);
            else if (GamePopup.Current.Cancel != null && (keys.leftArrowKey.wasPressedThisFrame || keys.rightArrowKey.wasPressedThisFrame)) selected = 1 - selected;
        }

        private void LateUpdate()
        {
            if (GamePopup.IsOpen)
            {
                if (!holdingCursor)
                {
                    holdingCursor = true;
                    cursorBefore = PlayerFocus.CursorNeeded;
                    selected = 0;
                }
                PlayerFocus.CursorNeeded = true;
            }
            else if (holdingCursor)
            {
                holdingCursor = false;
                PlayerFocus.CursorNeeded = cursorBefore;
            }
        }

        void Answer(bool confirm)
        {
            GamePopup.Answer(confirm);
            selected = 0;
        }

        private void OnGUI()
        {
            GUI.depth = -20;
            float s = GameUi.Scale;
            DrawToasts(s);
            var popup = GamePopup.Current;
            if (popup != null) DrawPopup(popup, s);
        }

        void DrawToasts(float s)
        {
            var toasts = GamePopup.Toasts;
            float y = ToastTop * s;
            for (int i = 0; i < toasts.Count; i++)
            {
                var t = toasts[i];
                float now = Time.unscaledTime;
                float alpha = Mathf.Clamp01(Mathf.Min((now - t.Shown) / FadeSeconds, (t.Until - now) / FadeSeconds));
                float w = Mathf.Max(ToastWidth * s, GameUi.TextWidth(t.Text, 12) + 40 * s);
                // 나타날 때 위에서 조금 내려온다.
                var r = new Rect((Screen.width - w) * .5f, y - (1 - alpha) * 8 * s, w, ToastHeight * s);
                var old = GUI.color;
                GUI.color = new Color(1, 1, 1, alpha);
                GameUi.Panel(r);
                GameUi.Text(r, t.Text, 12, GameUi.Paper);
                GUI.color = old;
                y += (ToastHeight + ToastGap) * s;
            }
        }

        void DrawPopup(GamePopup.Closing popup, float s)
        {
            GameUi.Backdrop(.5f);
            float w = PopupWidth * s, pad = Pad * s, bh = ButtonHeight * s;
            float bodyH = string.IsNullOrEmpty(popup.Body) ? 0 : GameUi.TextHeight(popup.Body, 12, w - pad * 2) + 8 * s;
            float h = pad + 26 * s + 8 * s + bodyH + 12 * s + bh + 10 * s + 22 * s + pad * .5f;
            var box = new Rect((Screen.width - w) * .5f, (Screen.height - h) * .5f, w, h);
            GameUi.Panel(box);
            float y = box.y + pad;
            GameUi.Title(new Rect(box.x + pad, y, w - pad * 2, 26 * s), popup.Title, 16);
            y += 34 * s;
            if (bodyH > 0)
            {
                GameUi.Text(new Rect(box.x + pad, y, w - pad * 2, bodyH), popup.Body, 12, GameUi.Muted, TextAnchor.UpperCenter, false, true);
                y += bodyH;
            }
            y += 12 * s;
            var confirmKind = popup.Danger ? GameUi.ButtonKind.Danger : GameUi.ButtonKind.Primary;
            if (popup.Cancel == null)
            {
                float bw = 140 * s;
                if (GameUi.Button(new Rect(box.center.x - bw * .5f, y, bw, bh), popup.Confirm, confirmKind, true, true)) Answer(true);
            }
            else
            {
                float gap = 8 * s, bw = (w - pad * 2 - gap) * .5f;
                if (GameUi.Button(new Rect(box.x + pad, y, bw, bh), popup.Cancel, GameUi.ButtonKind.Secondary, true, selected == 1)) Answer(false);
                if (GameUi.Button(new Rect(box.x + pad + bw + gap, y, bw, bh), popup.Confirm, confirmKind, true, selected == 0)) Answer(true);
            }
            GameUi.KeyHint(new Rect(box.x, y + bh + 10 * s, w, 22 * s), "ESC", popup.Cancel == null ? "닫기" : popup.Cancel);
        }
    }
}
