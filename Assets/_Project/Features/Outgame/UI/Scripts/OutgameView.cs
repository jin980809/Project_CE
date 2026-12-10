using UnityEngine;
using UnityEngine.EventSystems;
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
        [SerializeField] private Button _errorClose;
        [SerializeField] private GameObject _busyOverlay;
        [SerializeField] private GameObject _recoveryPopup;
        [SerializeField] private InputField _recoveryCode;
        [SerializeField] private Button _recoveryConfirm;

        // 요청이 아주 짧으면 가림막이 깜빡이지 않게 조금 기다렸다 보인다.
        private const float BusyDelay = .25f;

        private OutgameScreen[] _screens;
        private OutgameStep? _shown;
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
            if (entered && step == OutgameStep.InGame)
            {
                // 출발: 씬이 바뀌어도 남는 로딩 화면을 띄운다. 임시 로비 씬을 거쳐 섬이 열릴 때까지 가린다.
                IslandLoadingScreen.Show(_errorText != null ? _errorText.font : null);
            }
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

            // 실패 문구
            var error = _flow.ErrorCode;
            if (_errorBar != null)
            {
                _errorBar.SetActive(error != null);
            }

            if (_errorText != null && error != null)
            {
                _errorText.text = OutgameTexts.Error(error);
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
