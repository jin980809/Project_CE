using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>멀티플레이: 참여하기(방 목록), 방 생성하기.</summary>
    public sealed class MultiplayerScreen : OutgameScreen
    {
        [SerializeField] private Button _join;
        [SerializeField] private Button _create;
        [SerializeField] private Button _back;

        public override OutgameStep Step => OutgameStep.Multiplayer;

        protected override void OnBind()
        {
            Click(_join, Flow.OpenJoin);
            Click(_create, Flow.OpenCreateRoom);
            Click(_back, Flow.BackToMainMenu);
        }

        public override void Refresh()
        {
        }
    }
}
