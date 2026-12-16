using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;

namespace ProjectCE.Features.LocalMulti
{
    // 전원 기절 되돌리기: 아침 뒤에 피운 모닥불 치우기.
    // 저장 칸(build.fires)은 저장본에 없는 모닥불을 치우지 못하고, 모닥불은 다른 건축물과 달리 없어진 것을 참가자에게 알리지 않는다.
    public sealed partial class LocalBuildSync
    {
        // 저장 칸(BuildFireSaveSection)이 같은 모닥불로 보는 거리(m)와 같다.
        private const float SameFireSpot = .5f;

        /// <summary>방장: saved 자리에 없는 모닥불을 모든 PC에서 치운다. null이면 아무것도 하지 않는다.</summary>
        internal void RemoveFiresNotIn(List<Vector3> saved)
        {
            if (saved == null) return;
            foreach (var fire in new List<FireSource>(FireSource.All))
            {
                if (fire == null || !fire.Feedable || fire.KeepsEmber || NearAny(fire.Position, saved)) continue;
                // 방금 피워 아직 번호가 없으면 먼저 번호를 붙여야 치울 수 있다.
                if (FireId(fire) == 0) PollFires();
                long id = FireId(fire);
                if (id == 0) continue;
                ApplyFireRemoved(id);
                MorningRollback.SendToGuests(new Msg.FireRemoved { Id = id });
            }
        }

        private static bool NearAny(Vector3 at, List<Vector3> spots)
        {
            foreach (var spot in spots)
            {
                var gap = spot - at;
                gap.y = 0f;
                if (gap.magnitude <= SameFireSpot) return true;
            }
            return false;
        }
    }
}
