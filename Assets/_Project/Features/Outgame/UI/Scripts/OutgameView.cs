using ProjectCE.Core.Api;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 아웃게임 진짜 화면(uGUI)의 뿌리. 지금 단계에 맞는 화면(<see cref="OutgameScreen"/>) 하나만 켜고,
    /// 모든 화면 위에 뜨는 것(실패 문구, 요청 중 가림막, 가입 직후 복구 코드)을 그린다.
    ///
    /// 화면 오브젝트는 빌더(ProjectCE > Outgame > Build Outgame Scene)가 만들고 연결한다.
    /// </summary>
    public sealed class OutgameView : MonoBehaviour
    {
        [SerializeField] private OutgameFlow _flow;

        [Header("모든 화면 위")]
        [SerializeField] private GameObject _errorBar;
        [SerializeField] private Text _errorText;
        [SerializeField] private NoticeBar _notice;
        [SerializeField] private Button _errorClose;
        [SerializeField] private GameObject _busyOverlay;
        [SerializeField] private GameObject _recoveryPopup;
        [SerializeField] private InputField _recoveryCode;
        [SerializeField] private Button _recoveryConfirm;

        // 요청이 아주 짧으면 가림막이 깜빡이지 않게 조금 기다렸다 보인다.
        private const float BusyDelay = .25f;

        private OutgameScreen[] _screens;
        private OutgameStep? _shown;
        private bool _loadingShown;
        private float _busySince = -1f;

        // 지금 선택된 칸과, 그게 비밀번호 칸이면 그 칸(선택이 바뀔 때만 다시 찾는다).
        private GameObject _selected;
        private InputField _passwordField;

        // OutgameFlow.Awake에서 Step들이 만들어진 뒤에 붙어야 해서 Start에서 연결한다.
        private void Start()
        {
            EnsureEventSystem();
            if (_flow == null)
            {
                _flow = FindFirstObjectByType<OutgameFlow>();
            }

            if (_flow == null)
            {
                Debug.LogError("[Outgame] OutgameFlow가 씬에 없어 화면을 그릴 수 없습니다.");
                enabled = false;
                return;
            }

            _screens = GetComponentsInChildren<OutgameScreen>(true);
            foreach (var screen in _screens)
            {
                screen.Bind(_flow);
            }

            if (_errorClose != null)
            {
                _errorClose.onClick.AddListener(_flow.ClearError);
            }

            if (_recoveryConfirm != null)
            {
                _recoveryConfirm.onClick.AddListener(_flow.Login.DismissRecoveryCode);
            }

            _flow.Changed += Redraw;
            Redraw();
        }

        private void OnDestroy()
        {
            if (_flow != null)
            {
                _flow.Changed -= Redraw;
            }
        }

        private void Update()
        {
            KeepPasswordEnglish();
            TickEscape();

            if (_busyOverlay == null)
            {
                return;
            }

            var show = _busySince >= 0f && Time.unscaledTime - _busySince >= BusyDelay;
            if (_busyOverlay.activeSelf != show)
            {
                _busyOverlay.SetActive(show);
            }
        }

        // 요청 중에는 버튼과 마찬가지로 받지 않는다.
        private void TickEscape()
        {
            if (_flow.Busy || Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                return;
            }

            foreach (var screen in _screens)
            {
                if (screen.Step == _flow.Current && screen.gameObject.activeSelf)
                {
                    screen.OnEscape();
                    return;
                }
            }
        }

        // 목업으로 도는 동안 화면 아래에 늘 표시한다. 목업은 아무 비밀번호나 받아 줘서, 표시가 없으면 진짜 서버의 로그인 오류로 보였다(12-22).
        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || !LobbyApi.IsMock || LobbyApi.ServerConfigMissing)
            {
                return;
            }

            const string text = "연습용 가짜 서버 · 아무 비밀번호로나 로그인되고 계정은 저장되지 않아요 (Config/client.secret.json 없음 또는 useMock)";
            float s = GameUi.Scale, w = GameUi.TextWidth(text, 12, true) + 28 * s, h = 24 * s;
            var bar = new Rect((Screen.width - w) * .5f, Screen.height - h - 6 * s, w, h);
            GameUi.Rounded(bar, new Color(0f, 0f, 0f, .75f), 6 * s);
            GameUi.Text(bar, text, 12, GameUi.Gold, TextAnchor.MiddleCenter, true);
        }

        // 비밀번호 칸에서는 한글 입력(IME)을 끈다.
        // 왜: 한/영이 한글인 채로 치면 "testpass"가 "ㅅㄷㄴ셈ㄴㄴ"로 들어가는데, 별표라 보이지 않아서 가입·로그인 비밀번호가 몰래 달라졌다.
        // 또 uGUI InputField는 비밀번호 칸에서 한글 조합 중에 글자 위치가 어긋나 ArgumentOutOfRangeException(InputField.Append)을 낸다.
        // InputField가 선택될 때 IME를 On으로 켜므로, 선택된 뒤에 Off로 바꾼다. 칸을 떠나면 InputField가 Auto로 되돌린다.
        private void KeepPasswordEnglish()
        {
            var eventSystem = EventSystem.current;
            if (eventSystem == null)
            {
                return;
            }

            var selected = eventSystem.currentSelectedGameObject;
            if (selected != _selected)
            {
                _selected = selected;
                _passwordField = selected != null && selected.TryGetComponent(out InputField field) && IsPassword(field) ? field : null;
                if (_passwordField != null)
                {
                    // 입력기를 끄기 전 틈이나 PC 환경 때문에 한글이 들어와도 영어로 바꾸거나 막는다(아래 EnglishOnly).
                    _passwordField.onValidateInput = EnglishOnly;
                }
            }

            if (_passwordField == null || !_passwordField.isFocused)
            {
                return;
            }

            var input = eventSystem.currentInputModule != null ? eventSystem.currentInputModule.input : null;
            if (input != null && input.imeCompositionMode != IMECompositionMode.Off)
            {
                input.imeCompositionMode = IMECompositionMode.Off;
            }
        }

        // 두벌식 자판에서 한글 자모가 있는 키의 영어 글자. ㄱ(U+3131)부터 ㅣ(U+3163)까지 순서대로. 키 하나로 치지 않는 겹자음·겹모음(ㄳ, ㅘ 등)은 0(버림).
        private const string JamoKeys = "rR0s00eEf0000000aqQ0tTdwWczxvgkoiOjpuPh000yn000bm0l";

        // 비밀번호 칸 글자 검사: 영문·숫자·기호(공백 없는 ASCII)만 받는다. 한글 자모는 같은 자리의 영어 키로 바꾼다
        // (한/영이 한글인 채로 "ㅅㄷㄴㅅ"를 쳐도 "test"가 들어가게). 완성된 한글(가~힣)이나 그 밖의 글자는 버린다(0).
        // 서버도 같은 규칙으로 가입·재설정을 막는다(AccountRules.IsValidPassword).
        private static char EnglishOnly(string text, int charIndex, char addedChar)
        {
            if (addedChar >= '!' && addedChar <= '~')
            {
                return addedChar;
            }

            int jamo = addedChar - '\u3131';
            if (jamo >= 0 && jamo < JamoKeys.Length)
            {
                char key = JamoKeys[jamo];
                return key == '0' ? '\0' : key;
            }

            return '\0';
        }

        private static bool IsPassword(InputField field) =>
            field.contentType == InputField.ContentType.Password || field.inputType == InputField.InputType.Password;

        private void Redraw()
        {
            if (_screens == null)
            {
                return;
            }

            var step = _flow.Current;
            var entered = _shown != step;
            _shown = step;
            var loading = step == OutgameStep.InGame && !_flow.Departing;
            if (loading && !_loadingShown)
            {
                // 출발: 씬이 바뀌어도 남는 로딩 화면을 띄운다. 임시 로비 씬을 거쳐 섬이 열릴 때까지 가린다.
                IslandLoadingScreen.Show(_errorText != null ? _errorText.font : null);
            }

            _loadingShown = loading;
            foreach (var screen in _screens)
            {
                var show = screen.Shows(step);
                if (screen.gameObject.activeSelf != show)
                {
                    screen.gameObject.SetActive(show);
                }

                if (!show)
                {
                    continue;
                }

                if (entered)
                {
                    screen.OnShow();
                }

                screen.Refresh();
            }

            // 실패 문구(화면 안에서 직접 보여 주는 것은 빼고) 또는 섬에서 돌아온 이유 같은 안내
            var error = _flow.ErrorCode;
            foreach (var screen in _screens)
            {
                if (error != null && screen.gameObject.activeSelf && screen.HandlesError(error))
                {
                    error = null;
                }
            }

            var message = error != null ? OutgameTexts.Error(error) : _flow.Notice;
            if (_errorBar != null)
            {
                _errorBar.SetActive(message != null);
            }

            if (_notice != null && message != null)
            {
                _notice.Show(message, step == OutgameStep.MainMenu);
            }

            // 요청 중
            if (_flow.Busy && _busySince < 0f)
            {
                _busySince = Time.unscaledTime;
            }
            else if (!_flow.Busy)
            {
                _busySince = -1f;
            }

            // 가입 직후 복구 코드 (한 번만 보여 줌)
            var code = _flow.Login.RecoveryCode;
            if (_recoveryPopup != null)
            {
                _recoveryPopup.SetActive(!string.IsNullOrEmpty(code));
            }

            if (_recoveryCode != null && !string.IsNullOrEmpty(code))
            {
                _recoveryCode.text = code;
            }
        }

        // uGUI 버튼을 누르려면 EventSystem이 있어야 한다. 이 프로젝트는 새 Input System만 쓰므로 그 입력 모듈을 붙인다.
        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindFirstObjectByType<EventSystem>() != null)
            {
                return;
            }

            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<InputSystemUIInputModule>();
        }
    }
}
