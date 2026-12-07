using Mirror;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 섬 씬 오른쪽 위의 방 정보(방 이름, 인원)와 F8 "방 나가기" 창. 개발용 IMGUI라 진짜 UI가 나오면 바꾼다.
    /// Esc는 가방 창이, F10은 낮밤 빨리 감기(에디터)가 쓰므로 F8을 쓴다.
    /// </summary>
    public sealed class LocalSessionHud : MonoBehaviour
    {
        [SerializeField] private Font _font;
        [SerializeField, Min(.2f)] private float _countSeconds = 1f;

        private bool _confirmOpen;
        private int _players;
        private float _nextCount;
        private GUIStyle _text, _button, _title;

        private void Update()
        {
            if (!NetworkClient.active && !NetworkServer.active) return;
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f8Key.wasPressedThisFrame) SetConfirm(!_confirmOpen);
            if (_confirmOpen && keyboard != null && keyboard.escapeKey.wasPressedThisFrame) SetConfirm(false);
            if (Time.unscaledTime >= _nextCount)
            {
                _nextCount = Time.unscaledTime + _countSeconds;
                _players = FindObjectsByType<NetworkSurvivor>(FindObjectsSortMode.None).Length;
            }
        }

        private void SetConfirm(bool open)
        {
            _confirmOpen = open;
            PlayerFocus.CursorNeeded = open;
        }

        private void OnDisable()
        {
            if (_confirmOpen) SetConfirm(false);
        }

        private void OnGUI()
        {
            if (!NetworkClient.active && !NetworkServer.active) return;
            float s = Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);
            EnsureStyles(s);

            string role = NetworkServer.active ? "방장" : "참가";
            string line = LocalSession.RoomName + "  ·  " + _players + "/" + LocalSession.MaxPlayers + "명  ·  " + role + "\nF8: 방 나가기";
            var box = new Rect(Screen.width - 270 * s - 12 * s, 12 * s, 270 * s, 46 * s);
            GUI.color = new Color(0, 0, 0, .45f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(box.x + 10 * s, box.y + 4 * s, box.width - 20 * s, box.height - 8 * s), line, _text);

            if (!_confirmOpen) return;
            var panel = new Rect(Screen.width * .5f - 170 * s, Screen.height * .5f - 70 * s, 340 * s, 140 * s);
            GUI.color = new Color(.055f, .075f, .075f, .95f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = Color.white;
            string question = NetworkServer.active ? "방을 닫고 로비로 나갈까요?\n(모두 로비로 돌아가요)" : "로비로 나갈까요?";
            GUI.Label(new Rect(panel.x + 16 * s, panel.y + 12 * s, panel.width - 32 * s, 56 * s), question, _title);
            float bw = (panel.width - 48 * s) * .5f;
            if (GUI.Button(new Rect(panel.x + 16 * s, panel.yMax - 52 * s, bw, 38 * s), "나가기", _button))
            {
                SetConfirm(false);
                LocalNetworkManager.Instance?.Leave();
            }
            if (GUI.Button(new Rect(panel.x + 32 * s + bw, panel.yMax - 52 * s, bw, 38 * s), "취소", _button)) SetConfirm(false);
        }

        private void EnsureStyles(float s)
        {
            if (_text == null)
            {
                _text = new GUIStyle(GUI.skin.label);
                _title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                _button = new GUIStyle(GUI.skin.button);
                if (_font != null) _text.font = _title.font = _button.font = _font;
                _text.normal.textColor = _title.normal.textColor = Color.white;
            }
            _text.fontSize = Mathf.RoundToInt(13 * s);
            _title.fontSize = Mathf.RoundToInt(16 * s);
            _button.fontSize = Mathf.RoundToInt(15 * s);
        }
    }
}
