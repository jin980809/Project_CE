using ProjectCE.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 떠나기 결과 연출(12-10 임시 엔딩). 방장이 기장에게 '떠난다'를 고르면 모든 PC에서 <see cref="Play"/>가 불린다.
    /// - 실패(연료통 부족): 화면이 어두워지고 → 실패 문구 → 다시 밝아지며 섬으로 돌아온다(섬 상태는 그대로).
    /// - 성공(연료통 충분): 화면이 어두워지고 → 성공 문구 → 방에서 나와 로비 씬(LocalLobby)으로 간다. 로비가 열리면 밝아진다.
    /// 씬이 바뀌어도 검은 화면이 이어지도록 DontDestroyOnLoad로 둔다. 시간은 timeScale과 상관없이 흐른다.
    /// </summary>
    public sealed class EscapeEnding : MonoBehaviour
    {
        private const string LobbyScene = "LocalLobby";
        // 로비 씬이 이만큼 지나도 안 열리면(나가기 실패 등) 그냥 밝힌다.
        private const float LobbyWaitSeconds = 10f;

        private enum Phase { FadeOut, Result, Leaving, FadeIn }

        private bool _success;
        private Phase _phase;
        private float _time;
        private float _alpha;
        private GUIStyle _style;

        private static EscapeTuning T => EscapeTuning.Current;

        public static void Play(bool success)
        {
            var go = new GameObject("EscapeEnding");
            DontDestroyOnLoad(go);
            go.AddComponent<EscapeEnding>()._success = success;
        }

        private void OnEnable() => SceneManager.activeSceneChanged += OnSceneChanged;

        private void OnDisable() => SceneManager.activeSceneChanged -= OnSceneChanged;

        private void Update()
        {
            _time += Time.unscaledDeltaTime;
            switch (_phase)
            {
                case Phase.FadeOut:
                    _alpha = Mathf.Clamp01(_time / T.FadeSeconds);
                    if (_time >= T.FadeSeconds) Next(Phase.Result);
                    break;
                case Phase.Result:
                    _alpha = 1f;
                    if (_time < T.ResultSeconds) break;
                    if (_success)
                    {
                        Next(Phase.Leaving);
                        Leave();
                    }
                    else Next(Phase.FadeIn);
                    break;
                case Phase.Leaving:
                    _alpha = 1f;
                    if (_time >= LobbyWaitSeconds) Next(Phase.FadeIn);
                    break;
                case Phase.FadeIn:
                    _alpha = 1f - Mathf.Clamp01(_time / T.FadeSeconds);
                    if (_time >= T.FadeSeconds)
                    {
                        EscapeFuel.Departing = false;
                        Destroy(gameObject);
                    }
                    break;
            }
        }

        private void Next(Phase phase)
        {
            _phase = phase;
            _time = 0f;
        }

        private static void Leave()
        {
            // 커서를 쓰던 창이 있었다면 로비에서 커서가 잠긴 채로 남지 않게 푼다.
            PlayerFocus.CursorNeeded = false;
            if (EscapeFuel.Net != null) EscapeFuel.Net.LeaveToLobby();
            else SceneManager.LoadScene(LobbyScene);
        }

        private void OnSceneChanged(Scene from, Scene to)
        {
            if (_phase == Phase.Leaving) Next(Phase.FadeIn);
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || _alpha <= 0f) return;
            GUI.depth = -1000;
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, _alpha);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = old;
            if (_phase != Phase.Result && _phase != Phase.Leaving) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
                _style.normal.textColor = Color.white;
            }
            float s = Mathf.Clamp(Screen.width / 1280f, .6f, 1.5f);
            _style.fontSize = Mathf.RoundToInt(34 * s);
            // 문구는 결과 단계 처음 0.5초 동안 서서히 나타난다.
            float textAlpha = _phase == Phase.Result ? Mathf.Clamp01(_time / .5f) : 1f;
            GUI.color = new Color(1f, 1f, 1f, textAlpha);
            GUI.Label(new Rect(0, 0, Screen.width, Screen.height), _success ? T.EscapeSuccessText : T.EscapeFailText, _style);
            GUI.color = old;
        }
    }
}
