using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>설정: 계정 삭제(두 번 눌러야 함). 닉네임 바꾸기는 타이틀의 닉네임을 누르면 뜬다. 소리·화면 설정은 나중에.</summary>
    public sealed class SettingsScreen : OutgameScreen
    {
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
            Click(_delete, OnDelete);
            Click(_back, Flow.BackToMainMenu);
        }

        public override void OnShow()
        {
            _deleteArmed = false;
            if (_password != null)
            {
                _password.text = "";
            }
        }

        public override void Refresh()
        {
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
