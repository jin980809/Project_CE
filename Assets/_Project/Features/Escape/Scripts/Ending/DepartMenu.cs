using ProjectCE.Core;
using ProjectCE.Shared.UI;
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

        // 떠난다를 고르면 되돌릴 수 없다는 확인 팝업을 한 번 더 띄운다(UI/UX 기획서 5.4 "탈출하기 선택 시 1회 확인 팝업").
        private static void Choose(bool depart)
        {
            SetOpen(false);
            if (!depart) return;
            string body = EscapeFuel.Ready
                ? "비행기에 오르면 되돌릴 수 없어요.\n정말 섬을 떠날까요?"
                : "연료가 모자라 돌아오게 될 거예요.\n그래도 떠날까요?";
            GamePopup.Close("탈출", body, "떠나기", EscapeFuel.RequestDepart, "취소", null, danger: true);
        }

        private static Texture2D _portrait;
        private static bool _portraitLoaded;

        // 시안 21 톤: 왼쪽 기장 초상화, 오른쪽 말과 연료 게이지(탈출 기준선), 아래 [1] 떠난다 [2] 아직 남는다.
        private void OnGUI()
        {
            if (!IsOpen) return;
            if (!_portraitLoaded)
            {
                _portraitLoaded = true;
                _portrait = Resources.Load<Texture2D>("Shared/UI/Portraits/Pilot");
            }

            GUI.depth = -8;
            float s = GameUi.Scale, w = 460 * s, h = 210 * s, pad = 16 * s;
            var box = new Rect((Screen.width - w) * .5f, Screen.height * .62f - h * .5f, w, h);
            GameUi.Panel(box);

            float portraitW = 0;
            if (_portrait != null)
            {
                portraitW = 130 * s;
                float ph = portraitW * _portrait.height / _portrait.width;
                // 초상화는 상자 왼쪽 위로 조금 튀어나오게.
                GUI.DrawTexture(new Rect(box.x + 6 * s, box.yMax - ph - 6 * s, portraitW, ph), _portrait, ScaleMode.ScaleToFit, true);
            }

            float x = box.x + pad + portraitW, cw = box.xMax - pad - x;
            GameUi.Text(new Rect(x, box.y + pad, cw, 22 * s), "기장", 11, GameUi.Gold, TextAnchor.MiddleLeft, true);
            GameUi.Text(new Rect(x, box.y + pad + 20 * s, cw, 24 * s), "비행기로 떠날까?", 15, GameUi.Paper, TextAnchor.MiddleLeft, true);

            // 연료 게이지: 넣은 연료통 / 필요한 연료통, 탈출 기준선.
            int cans = EscapeFuel.CansPoured, need = Mathf.Max(1, T.RequiredCans);
            var gauge = new Rect(x, box.y + pad + 54 * s, cw, 12 * s);
            if (Event.current.type == EventType.Repaint)
            {
                GameUi.Rounded(gauge, GameUi.Slot, 6 * s);
                float t = Mathf.Clamp01(cans / (float)need);
                GameUi.Rounded(new Rect(gauge.x, gauge.y, gauge.width * t, gauge.height), EscapeFuel.Ready ? GameUi.Good : GameUi.Gold, 6 * s);
                GameUi.Rounded(gauge, Texture2D.whiteTexture, GameUi.GoldLine, 6 * s, Mathf.Max(1, s));
            }
            GameUi.Text(new Rect(x, gauge.yMax + 2 * s, cw, 18 * s), "연료통 " + cans + " / " + need, 10, GameUi.Muted, TextAnchor.MiddleRight);

            string info = EscapeFuel.Ready ? "연료가 충분해. 지금 떠나면 섬을 벗어날 수 있어." : "연료가 모자라. 지금 떠나면 돌아오게 될 거야.";
            GameUi.Text(new Rect(x, gauge.yMax + 22 * s, cw, 34 * s), info, 11, EscapeFuel.Ready ? GameUi.Paper : GameUi.Muted, TextAnchor.UpperLeft, false, true);

            float bh = 30 * s, gap = 8 * s, bw = (cw - gap) * .5f, by = box.yMax - pad - bh;
            if (GameUi.Button(new Rect(x, by, bw, bh), "[1] 떠난다", GameUi.ButtonKind.Primary)) Choose(true);
            if (GameUi.Button(new Rect(x + bw + gap, by, bw, bh), "[2] 아직 남는다")) Choose(false);
        }
    }
}
