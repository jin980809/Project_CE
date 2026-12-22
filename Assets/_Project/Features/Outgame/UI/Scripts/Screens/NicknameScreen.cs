using ProjectCE.Core.Api;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 닉네임 정하기(와이어프레임 14p, 닉네임이 없는 계정만).
    /// - 확인: 중복·금칙어를 확인해 쓸 수 있으면 바로 정하고 타이틀로, 아니면 "이미 사용 중" 같은 문구를 입력칸 아래에 보인다.
    /// - 취소: 로그아웃하고 로그인으로 돌아간다(닉네임 없이는 게임을 할 수 없음).
    /// - 막 가입한 계정이면 복구 코드를 오른쪽에 한 번 더 보여 준다(닉네임을 정하면 사라짐).
    /// </summary>
    public sealed class NicknameScreen : OutgameScreen
    {
        private static readonly Color AvailableColor = new Color(.16f, .48f, .2f, 1f); // 양피지 위라 짙게
        private static readonly Color UnavailableColor = new Color(.72f, .16f, .1f, 1f);

        [SerializeField] private InputField _nickname;
        [SerializeField] private Text _status;
        [SerializeField] private Button _confirm;
        [SerializeField] private Button _cancel;

        [Header("막 가입한 계정의 복구 코드")]
        [SerializeField] private GameObject _recoveryPanel;
        [SerializeField] private InputField _recoveryCode;

        public override OutgameStep Step => OutgameStep.Nickname;

        protected override void OnBind()
        {
            Click(_confirm, Submit);
            Click(_cancel, () => Flow.Run(Flow.Login.LogoutAsync));
            if (_nickname != null)
            {
                _nickname.onValueChanged.AddListener(_ =>
                {
                    LimitNickname(_nickname);
                    Refresh();
                });
                _nickname.onSubmit.AddListener(_ => Submit());
            }
        }

        public override void OnShow()
        {
            if (_nickname != null)
            {
                _nickname.text = "";
            }
        }

        // 닉네임 규칙·중복 실패는 입력칸 아래에 보이므로 알림 줄에는 띄우지 않는다.
        public override bool HandlesError(string code) => IsNicknameError(code);

        public override void Refresh()
        {
            var typed = Value(_nickname).Trim();
            var check = Flow.Nickname.LastCheck;
            string text;
            var ok = false;
            if (IsNicknameError(Flow.ErrorCode))
            {
                // 확인과 정하기 사이에 다른 사람이 먼저 가져간 경우 등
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

            SetText(_status, text);
            if (_status != null)
            {
                _status.color = ok ? AvailableColor : UnavailableColor;
            }

            var code = Flow.Login.NewAccountRecoveryCode;
            SetActive(_recoveryPanel, !string.IsNullOrEmpty(code));
            if (_recoveryCode != null && !string.IsNullOrEmpty(code))
            {
                _recoveryCode.text = code;
            }
        }

        private void Submit() => Flow.Run(() => Flow.Nickname.ConfirmAsync(Value(_nickname)));

        private static bool IsNicknameError(string code) =>
            code == ApiErrorCodes.NicknameTaken || code == ApiErrorCodes.NicknameInvalid || code == ApiErrorCodes.NicknameProfanity;
    }
}
