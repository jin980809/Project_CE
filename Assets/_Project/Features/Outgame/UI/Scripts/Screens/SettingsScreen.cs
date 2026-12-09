using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>설정: 닉네임 바꾸기, 계정 삭제(두 번 눌러야 함). 소리·화면 설정은 나중에.</summary>
    public sealed class SettingsScreen : OutgameScreen
    {
        [Header("닉네임")]
        [SerializeField] private Text _current;
        [SerializeField] private InputField _nickname;
        [SerializeField] private Button _check;
        [SerializeField] private Button _rename;
        [SerializeField] private Text _status;

        [Header("계정 삭제")]
        [SerializeField] private InputField _password;
        [SerializeField] private Button _delete;
        [SerializeField] private Text _deleteHint;

        [SerializeField] private Button _back;

        // 계정 삭제는 되돌릴 수 없어서 한 번 더 눌러야 한다.
        private bool _deleteArmed;

        public override OutgameStep Step => OutgameStep.Settings;

        protected override void OnBind()
        {
            Click(_check, () => Flow.Run(() => Flow.Settings.CheckNicknameAsync(Value(_nickname))));
            Click(_rename, () => Flow.Run(() => Flow.Settings.RenameAsync(Value(_nickname))));
            Click(_delete, OnDelete);
            Click(_back, Flow.BackToMainMenu);
            if (_nickname != null)
            {
                _nickname.onValueChanged.AddListener(_ => Refresh());
            }
        }

        public override void OnShow()
        {
            _deleteArmed = false;
            if (_nickname != null)
            {
                _nickname.text = "";
            }

            if (_password != null)
            {
                _password.text = "";
            }
        }

        public override void Refresh()
        {
            SetText(_current, $"지금 닉네임: {Flow.Me?.Nickname}");
            SetText(_status, Flow.Settings.Renamed ? "닉네임을 바꿨어요." : NicknameTexts.Status(Flow.Settings.LastCheck, Value(_nickname)));
            SetButtonText(_delete, _deleteArmed ? "정말 삭제" : "계정 삭제");
            SetText(_deleteHint, _deleteArmed
                ? "한 번 더 누르면 계정과 내 월드가 지워지고 되돌릴 수 없어요."
                : "비밀번호를 입력하고 누르세요.");
        }

        private void OnDelete()
        {
            if (!_deleteArmed)
            {
                _deleteArmed = true;
                Refresh();
                return;
            }

            _deleteArmed = false;
            Flow.Run(() => Flow.Settings.DeleteAccountAsync(Value(_password)));
        }
    }
}
