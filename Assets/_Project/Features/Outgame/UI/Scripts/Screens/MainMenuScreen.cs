using ProjectCE.Core.Api;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 타이틀(와이어프레임 7p): 닉네임, 플레이, 설정, 로그아웃, 게임종료.
    /// 싱글·멀티를 합쳐서 "플레이"는 플레이 로비로 간다(혼자 하려면 방을 만들어 바로 출발).
    /// 닉네임을 누르면 닉네임 바꾸기 창이 뜬다(처음 닉네임 정하기와 같은 방식).
    /// - 바꾸기: 중복·금칙어를 확인해 쓸 수 있으면 바로 바꾸고 창을 닫는다. 아니면 입력칸 아래에 이유를 보인다.
    /// - 취소: 창을 닫고 타이틀로.
    /// </summary>
    public sealed class MainMenuScreen : OutgameScreen
    {
        private static readonly Color AvailableColor = new Color(.16f, .48f, .2f, 1f); // 양피지 위라 짙게
        private static readonly Color UnavailableColor = new Color(.72f, .16f, .1f, 1f);

        [SerializeField] private Text _nickname;
        [SerializeField] private Button _nicknameButton;
        [SerializeField] private Button _play;
        [SerializeField] private Button _settings;
        [SerializeField] private Button _logout;
        [SerializeField] private Button _quit;

        [Header("닉네임 바꾸기 창")]
        [SerializeField] private GameObject _renamePopup;
        [SerializeField] private InputField _renameInput;
        [SerializeField] private Text _renameStatus;
        [SerializeField] private Button _renameConfirm;
        [SerializeField] private Button _renameCancel;

        private bool _renaming;

        public override OutgameStep Step => OutgameStep.MainMenu;

        protected override void OnBind()
        {
            Click(_nicknameButton, OpenRename);
            Click(_play, Flow.OpenLobby);
            Click(_settings, Flow.OpenSettings);
            Click(_logout, () => Flow.Run(Flow.Login.LogoutAsync));
            Click(_quit, Flow.Quit);
            Click(_renameConfirm, SubmitRename);
            Click(_renameCancel, CloseRename);
            if (_renameInput != null)
            {
                _renameInput.onValueChanged.AddListener(_ =>
                {
                    LimitNickname(_renameInput);
                    Refresh();
                });
                _renameInput.onSubmit.AddListener(_ => SubmitRename());
            }
        }

        public override void OnShow()
        {
            _renaming = false;
        }

        public override void OnEscape()
        {
            if (_renaming)
            {
                CloseRename();
            }
        }

        // 창이 열려 있으면 닉네임 실패는 창 안에 보이므로 알림 줄에는 띄우지 않는다.
        public override bool HandlesError(string code) => _renaming && IsNicknameError(code);

        public override void Refresh()
        {
            SetText(_nickname, Flow.Me?.Nickname ?? "");

            // 바꾸기에 성공하면 창을 닫는다(타이틀의 닉네임이 새 닉네임으로 바뀜).
            if (_renaming && Flow.Settings.Renamed)
            {
                _renaming = false;
            }

            SetActive(_renamePopup, _renaming);
            if (!_renaming)
            {
                return;
            }

            var typed = Value(_renameInput).Trim();
            var check = Flow.Settings.LastCheck;
            string text;
            var ok = false;
            if (IsNicknameError(Flow.ErrorCode))
            {
                text = OutgameTexts.Error(Flow.ErrorCode);
            }
            else if (check != null && check.Nickname == typed && typed.Length > 0)
            {
                ok = check.Available;
                text = ok ? "사용 가능한 닉네임입니다." : OutgameTexts.Error(check.Reason);
            }
            else
            {
                text = "";
            }

            SetText(_renameStatus, text);
            if (_renameStatus != null)
            {
                _renameStatus.color = ok ? AvailableColor : UnavailableColor;
            }
        }

        private void OpenRename()
        {
            // "방금 바꿨음"(Renamed)을 먼저 지운다. 남아 있으면 아래 ClearError가 다시 그릴 때 창이 바로 닫혀 버린다
            // (한 번 바꾼 뒤 다시 누르면 창이 안 뜨던 문제).
            Flow.Settings.BeginRename();
            _renaming = true;
            if (_renameInput != null)
            {
                _renameInput.text = "";
            }

            Flow.ClearError();
            Refresh();
            if (_renameInput != null)
            {
                _renameInput.ActivateInputField();
            }
        }

        private void CloseRename()
        {
            _renaming = false;
            Flow.ClearError();
            Refresh();
        }

        private void SubmitRename()
        {
            if (_renaming)
            {
                Flow.Run(() => Flow.Settings.ConfirmRenameAsync(Value(_renameInput)));
            }
        }

        private static bool IsNicknameError(string code) =>
            code == ApiErrorCodes.NicknameTaken || code == ApiErrorCodes.NicknameInvalid || code == ApiErrorCodes.NicknameProfanity ||
            code == OutgameErrors.NicknameSame || code == OutgameErrors.InputRequired;
    }
}
