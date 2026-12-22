using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 내 채팅 입력. Enter로 내 머리 위에 구름 글 칸을 열고, 다시 Enter로 보낸다(빈칸이면 그냥 닫음). Esc는 보내지 않고 닫는다.
    /// 여는 동안 PlayerFocus.Typing을 켜서 이동·상호작용·단축키를 막는다. 시점 회전은 된다. 기절해 있어도 쓸 수 있다.
    /// 내 아바타에만 NetworkSurvivor가 실행 중에 붙인다.
    /// </summary>
    internal sealed class ChatInput : MonoBehaviour
    {
        private const string FieldName = "ProjectCE.Chat";
        private const string Placeholder = "Enter 보내기 · Esc 취소";
        private const float MinTextWidth = 175f;
        // Enter를 누른 뒤 조합 중이던 한글이 글 칸에 들어오기를 기다리는 프레임 수(최소, 최대).
        private const int SendDelay = 2, SendDelayMax = 20;

        private readonly Queue<double> _sent = new Queue<double>();
        private NetworkSurvivor _avatar;
        private ChatBubbles _bubbles;
        private bool _open;
        // 메뉴를 닫은 Enter로 채팅이 같이 열리지 않게 지난 프레임에 막혀 있었는지 본다(기능마다 Update 순서가 다름).
        private bool _blockedLastFrame = true;
        private string _text = "";
        private int _sendFrame = -1;
        private GUIStyle _style, _hintStyle;

        internal void Init(NetworkSurvivor avatar, ChatBubbles bubbles)
        {
            _avatar = avatar;
            _bubbles = bubbles;
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || _avatar == null) return;
            // 가방 창이 열리거나 기믹 연출이 시작되면 그쪽이 먼저다.
            bool blocked = PlayerFocus.CursorWanted && !PlayerFocus.ReviveShown || GimmickCutscene.Playing || ProjectCE.Shared.UI.GameUi.Covered || LocalIslandBootstrap.LocalSurvivor == null;
            bool wasBlocked = _blockedLastFrame;
            _blockedLastFrame = blocked;
            // 글 칸이 받는 키 대신 키보드를 직접 본다. 누르고 있을 때 반복되는 Enter로 열렸다 닫혔다 하지 않게.
            bool enter = keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame;
            if (!_open)
            {
                // Alt+Enter는 전체 화면 전환이다.
                if (enter && !blocked && !wasBlocked && Application.isFocused && !keyboard.altKey.isPressed) Open();
                return;
            }
            if (blocked || keyboard.escapeKey.wasPressedThisFrame)
            {
                Close();
                return;
            }
            if (_sendFrame < 0)
            {
                if (enter) _sendFrame = Time.frameCount;
                return;
            }
            // 한글은 조합 중인 마지막 글자가 Enter 뒤에야 들어온다. 바로 보내면 그 글자가 빠진다.
            int waited = Time.frameCount - _sendFrame;
            string composing = Input.compositionString;
            if (waited < SendDelay || !string.IsNullOrEmpty(composing) && waited < SendDelayMax) return;
            Send(_text + composing);
        }

        private void Open()
        {
            _open = true;
            _text = "";
            _sendFrame = -1;
            PlayerFocus.Typing = true;
            Input.imeCompositionMode = IMECompositionMode.On;
            _avatar.SetChatting(true);
        }

        private void Send(string text)
        {
            text = ChatRules.Clean(text);
            if (text.Length > 0 && !ChatRules.TryPass(_sent, Time.unscaledTimeAsDouble, ChatRules.SendBurst))
            {
                // 너무 빨리 많이 보냈다. 쓴 글은 그대로 두고 다시 누를 수 있게 한다.
                _sendFrame = -1;
                return;
            }
            Close();
            if (text.Length > 0) _avatar.Say(text);
        }

        private void Close()
        {
            if (!_open) return;
            _open = false;
            _text = "";
            _sendFrame = -1;
            PlayerFocus.Typing = false;
            Input.imeCompositionMode = IMECompositionMode.Auto;
            if (_bubbles != null)
            {
                _bubbles.Lift = _bubbles.LiftWidth = _bubbles.LiftShift = 0f;
                _bubbles.LiftRight = null;
            }
            if (_avatar != null) _avatar.SetChatting(false);
        }

        // 방을 나가거나 접속이 끊겨 아바타가 사라질 때 조작이 막힌 채 남지 않게 한다.
        private void OnDisable() => Close();

        private void OnGUI()
        {
            if (!_open || ProjectCE.Shared.UI.GameUi.Covered) return;
            var e = Event.current;
            // Enter·Tab·Esc가 글자로 들어가지 않게, 커서가 잠겨 있을 때의 클릭이 글자 사이 커서를 옮기지 않게 여기서 거른다.
            if (e.type == EventType.KeyDown && IsControlKey(e) || e.isMouse && Cursor.lockState == CursorLockMode.Locked) e.Use();

            GUI.depth = 0;
            float s = ChatArt.Scale;
            EnsureStyles(s);

            float edge = ChatArt.CloudEdgeSize(s), tail = ChatArt.CloudTailSize(s);
            string composing = Input.compositionString;
            string shown = _text + composing;
            var size = ChatArt.Measure(_style, shown.Length > 0 ? shown : " ", MinTextWidth * s, ChatArt.MaxTextWidth * s);
            var head = HeadOnScreen();
            // 머리가 화면 밖이어도 쓰는 글은 보여야 하므로 화면 안으로 민다.
            float want = _bubbles.LiftRight.HasValue ? _bubbles.LiftRight.Value - edge - size.x : head.x + _bubbles.LiftShift - size.x * .5f;
            float x = Mathf.Clamp(want, edge, Mathf.Max(edge, Screen.width - edge - size.x));
            float y = Mathf.Clamp(head.y - tail - edge - size.y, edge, Mathf.Max(edge, Screen.height - edge - tail - size.y));
            var body = new Rect(x, y, size.x, size.y);
            _bubbles.Lift = head.y - (body.y - edge - 4f * s);
            _bubbles.LiftWidth = body.width + edge * 2f;

            if (e.type == EventType.Repaint)
            {
                ChatArt.Cloud(body, head.x, s);
                if (shown.Length == 0) GUI.Label(body, Placeholder, _hintStyle);
            }

            // 기본 커서는 흰색이라 흰 구름에서 보이지 않는다. 다른 창에 영향이 없게 그린 뒤 되돌린다.
            var settings = GUI.skin.settings;
            var oldCursor = settings.cursorColor;
            settings.cursorColor = ChatArt.Ink;
            GUI.SetNextControlName(FieldName);
            _text = GUI.TextArea(body, _text, ChatRules.MaxLength, _style);
            settings.cursorColor = oldCursor;
            if (GUI.GetNameOfFocusedControl() != FieldName) GUI.FocusControl(FieldName);
        }

        private Vector2 HeadOnScreen()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                var screen = cam.WorldToScreenPoint(_avatar.ChatPoint);
                if (screen.z > 0f) return new Vector2(screen.x, Screen.height - screen.y);
            }
            return new Vector2(Screen.width * .5f, Screen.height * .5f);
        }

        private static bool IsControlKey(Event e) =>
            e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Tab || e.keyCode == KeyCode.Escape
            || e.character == '\n' || e.character == '\r' || e.character == '\t';

        private void EnsureStyles(float s)
        {
            if (_style == null)
            {
                _style = ChatArt.TextStyle(_avatar.ChatFont);
                _hintStyle = new GUIStyle(_style);
                _hintStyle.normal.textColor = new Color(ChatArt.Ink.r, ChatArt.Ink.g, ChatArt.Ink.b, .45f);
            }
            _style.fontSize = Mathf.RoundToInt(15f * s);
            _hintStyle.fontSize = Mathf.RoundToInt(13f * s);
        }
    }
}
