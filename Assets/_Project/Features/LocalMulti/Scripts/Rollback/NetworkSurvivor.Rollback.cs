using Mirror;
using ProjectCE.Features.Hunting;

namespace ProjectCE.Features.LocalMulti
{
    // 전원 기절 되돌리기: 방장이 각자에게 "아침으로 돌아갔다"고 알린다(판정은 MorningRollback).
    // 가방·수치(PlayerRestore)를 먼저 보내고 같은 순서 보장 채널로 보내므로, 받았을 때는 이미 되돌아와 있다.
    public sealed partial class NetworkSurvivor
    {
        // 쓰러진 채 부활 버튼을 눌렀는지. 모두 눌러야 되돌린다(12-22).
        [SyncVar] private bool _reviveAsked;
        private bool _sentReviveAsked;

        /// <summary>쓰러진 채 부활 버튼을 눌렀는지.</summary>
        internal bool ReviveAsked => _down && _reviveAsked;

        // ReportDown 뒤에 부른다. 같은 순서로 도착하므로 방장은 늘 쓰러진 것을 먼저 안다.
        private void ReportReviveAsked()
        {
            bool asked = Field != null && Field.ReviveAsked;
            if (asked == _sentReviveAsked) return;
            _sentReviveAsked = asked;
            CmdSetReviveAsked(asked);
        }

        [Command]
        private void CmdSetReviveAsked(bool asked) => _reviveAsked = asked && _down;

        /// <summary>방장: 되돌리지 못했으니 각자 거점에서 깨어나게 한다.</summary>
        [Server]
        internal void SendWakeAlone() => TargetWakeAlone();

        [TargetRpc]
        private void TargetWakeAlone()
        {
            if (Field != null) Field.WakeWithoutRollback();
        }

        [Server]
        internal void SendRolledBack(bool restored, BushState[] bushes) => TargetRolledBack(restored, bushes);

        [TargetRpc]
        private void TargetRolledBack(bool restored, BushState[] bushes)
        {
            var field = Field;
            if (field == null) return;
            // 방장 섬의 덤불은 저장 칸이 이미 맞췄다.
            if (!isServer) field.RestoreBushStates(bushes ?? System.Array.Empty<BushState>());
            // 아침으로 돌아간다는 것은 사망 화면의 버튼이 알려 준다(12-22). 예전 팝업은 뺐다.
            if (restored) field.RollbackToStart();
            else field.WakeWithoutRollback();
        }
    }
}
