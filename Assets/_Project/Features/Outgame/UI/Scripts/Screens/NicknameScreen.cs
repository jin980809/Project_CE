using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>닉네임 정하기 (닉네임이 없는 계정만). 확인(중복·금칙어) → 정하기.</summary>
    public sealed class NicknameScreen : OutgameScreen
    {
        [SerializeField] private InputField _nickname;
        [SerializeField] private Button _check;
        [SerializeField] private Button _submit;
        [SerializeField] private Text _status;

        public override OutgameStep Step => OutgameStep.Nickname;

        protected override void OnBind()
        {
            Click(_check, () => Flow.Run(() => Flow.Nickname.CheckAsync(Value(_nickname))));
            Click(_submit, () => Flow.Run(() => Flow.Nickname.SubmitAsync(Value(_nickname))));
            if (_nickname != null)
            {
                _nickname.onValueChanged.AddListener(_ => Refresh());
            }
        }

        public override void Refresh()
        {
            SetText(_status, NicknameTexts.Status(Flow.Nickname.LastCheck, Value(_nickname)));
        }
    }
}
