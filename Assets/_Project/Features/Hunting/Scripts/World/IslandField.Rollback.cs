using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 전원 기절 되돌리기(H-04): 내 생존자를 깨어나는 자리에 다시 세운다. 로컬 멀티(NetworkSurvivor.Rollback)가 부른다.
    public sealed partial class IslandField
    {
        /// <summary>
        /// 아침 저장본의 가방·수치를 받은 뒤에 부른다. 아침에 서 있던 자리가 아니라 깨어나는 자리(WakePoint)로 옮긴다.
        /// WakeAtBase와 달리 가방은 그대로 둔다(이미 아침 것). 허리에 매단 짐승과 타던 횃불은 아침 뒤에 생긴 것이라 치운다.
        /// </summary>
        public void RollbackToStart()
        {
            while (hungOrder.Count > 0) RemoveCarcass(PutDown());
            carcass = null;
            butchering = false;
            treating = false;
            reviving = false;
            wasCarried = false;
            wakeAlone = false;
            awaitingRescue = false;
            reviveAsked = false;
            torch?.Lose();
            rest = RestPose.None;
            knock = Vector3.zero;
            stunned = 0;
            ClearPin();
            TeleportPlayer(WakePoint());
            // 아침 저장 때 이미 쓰러져 있던 사람은 저장된 HP가 0이다. 그대로 두면 다시 전원 기절이 되어 끝없이 되돌아간다.
            bool fainted = Health.Fainted;
            if (fainted) Vitals.WakeUp();
            if (fainted || wasFainted) StandUp();
            hungerStage = Vitals.HungerNoticeStage;
            wasFainted = false;
            snapCamera = true;
            camp.Notify("모두 쓰러져서 오늘 아침으로 돌아왔어요");
        }
    }
}
