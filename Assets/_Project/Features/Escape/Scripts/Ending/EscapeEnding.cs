using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 떠나기 결과 연출(12-10 임시 엔딩). 방장이 기장에게 '떠난다'를 고르면 모든 PC에서 <see cref="Play"/>가 불린다.
    /// - 실패(연료통 부족): 화면이 어두워지고 → 실패 문구 → 다시 밝아지며 섬으로 돌아온다(섬 상태는 그대로). "섬으로" 버튼을 누르면 돌아간다.
    /// - 성공(연료통 충분): 화면이 어두워지고 → 성공 문구 → "타이틀로"를 누르면 방에서 나와 메인 화면으로 간다. 방장이 누르면 방이 닫히고 모두 나간다(GDD 4-2).
    /// 씬이 바뀌어도 검은 화면이 이어지도록 DontDestroyOnLoad로 둔다. 시간은 timeScale과 상관없이 흐른다.
    /// </summary>
    public sealed class EscapeEnding : MonoBehaviour
    {
        private const string LobbyScene = "LocalLobby";
        // 로비 씬이 이만큼 지나도 안 열리면(나가기 실패 등) 그냥 밝힌다.
        private const float LobbyWaitSeconds = 10f;
        // 로비 씬은 메인 화면으로 가는 길에 잠깐 거친다. 이만큼 지나도 다음 씬이 안 열리면(로비에서 바로 시작한 테스트) 로비에서 밝힌다.
        private const float LobbyPassSeconds = 2f;

        private enum Phase { FadeOut, Result, Leaving, FadeIn }

        private bool _success;
        private Phase _phase;
        private float _time;
        private float _alpha;
        private Texture2D _plane;
        private bool _planeLoaded;

        private static EscapeTuning T => EscapeTuning.Current;

        public static void Play(bool success)
        {
            var go = new GameObject("EscapeEnding");
            DontDestroyOnLoad(go);
            _current = go.AddComponent<EscapeEnding>();
            _current._success = success;
        }

        private static EscapeEnding _current;

        /// <summary>방장이 방을 닫는다고 알려 왔다: 버튼을 기다리지 않고 나간다.</summary>
        public static void LeaveNow()
        {
            if (_current != null && _current._phase == Phase.Leaving) return;
            if (_current != null) _current.Next(Phase.Leaving);
            Leave();
        }

        private void OnEnable()
        {
            SceneManager.activeSceneChanged += OnSceneChanged;
            GimmickCutscene.EndingShown = true;
        }

        private void OnDisable()
        {
            SceneManager.activeSceneChanged -= OnSceneChanged;
            GimmickCutscene.EndingShown = false;
            if (_phase == Phase.Result) PlayerFocus.CursorNeeded = false;
        }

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
                    // 버튼을 누를 수 있게 커서를 꺼내 둔다. 다른 창이 닫히며 커서를 가져가도 다시 꺼낸다.
                    PlayerFocus.CursorNeeded = true;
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

        private void Confirm()
        {
            if (_phase != Phase.Result) return;
            PlayerFocus.CursorNeeded = false;
            if (_success)
            {
                Next(Phase.Leaving);
                Leave();
            }
            else Next(Phase.FadeIn);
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
            else SceneManager.LoadScene(Application.CanStreamedLevelBeLoaded(SessionLaunch.OutgameScene) ? SessionLaunch.OutgameScene : LobbyScene);
        }

        private void OnSceneChanged(Scene from, Scene to)
        {
            if (_phase != Phase.Leaving) return;
            if (to.name == LobbyScene) _time = Mathf.Max(_time, LobbyWaitSeconds - LobbyPassSeconds);
            else Next(Phase.FadeIn);
        }

        private void OnGUI()
        {
            if (_alpha <= 0f) return;
            GUI.depth = -1000;
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, _alpha);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = old;
            if (_phase != Phase.Result && _phase != Phase.Leaving) return;
            // 결과 화면(기획서 5.3): 비행기 그림, 탈출 성공/실패, 결과 문구, 버틴 일수. 결과 단계 처음 0.5초 동안 서서히 나타난다.
            float textAlpha = _phase == Phase.Result ? Mathf.Clamp01(_time / .5f) : 1f;
            GUI.color = new Color(1f, 1f, 1f, textAlpha);
            if (!_planeLoaded)
            {
                _planeLoaded = true;
                _plane = Resources.Load<Texture2D>("Shared/UI/Relics/Plane");
            }

            float s = GameUi.Scale, w = 420 * s, h = 250 * s;
            var box = new Rect((Screen.width - w) * .5f, (Screen.height - h) * .5f + 30 * s, w, h);
            if (_plane != null)
            {
                float pw = 220 * s, ph = pw * _plane.height / _plane.width;
                GUI.DrawTexture(new Rect(box.center.x - pw * .5f, box.y - ph + 18 * s, pw, ph), _plane, ScaleMode.ScaleToFit, true, 0, _success ? Color.white : new Color(.55f, .55f, .55f, 1f), 0, 0);
            }
            GameUi.Panel(box);
            GameUi.Title(new Rect(box.x, box.y + 18 * s, box.width, 30 * s), _success ? "탈출 성공" : "탈출 실패", 20);
            GameUi.Text(new Rect(box.x + 24 * s, box.y + 58 * s, box.width - 48 * s, 90 * s), _success ? T.EscapeSuccessText : T.EscapeFailText, 13, _success ? GameUi.Paper : GameUi.Muted, TextAnchor.MiddleCenter, false, true);
            var days = new Rect(box.center.x - 90 * s, box.y + 156 * s, 180 * s, 30 * s);
            GameUi.Well(days);
            GameUi.Text(days, "버틴 일수  " + WorldClock.Day + "일", 13, GameUi.Gold, TextAnchor.MiddleCenter, true);
            if (_phase == Phase.Result && GameUi.Button(new Rect(box.center.x - 80 * s, box.yMax - 46 * s, 160 * s, 32 * s), _success ? "타이틀로" : "섬으로", GameUi.ButtonKind.Primary)) Confirm();
            GUI.color = old;
        }
    }
}
