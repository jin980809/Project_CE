using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 기절한 뒤 깨어나는 자리: 마지막으로 앉았던 모닥불 곁(12-17 사용자). 앉은 적이 없거나 그 모닥불이 없어졌으면 처음 자리.
    // 누가 어디에 앉았는지는 방장이 정해 알려 준다(로컬 멀티 PlayerSpotKeeper). 저장본에도 사람마다 남는다.
    public sealed partial class IslandField
    {
        // 모닥불은 움직이지 않으므로 이만큼(m) 안이면 같은 불로 본다.
        const float SameFire = 1.5f;

        Vector3? respawnSeat;
        Vector3 respawnFire;

        /// <summary>깨어날 자리를 정한다. seat는 앉았던 자리, fire는 그 모닥불. announce면 화면에 알린다.</summary>
        public void SetRespawn(Vector3 seat, Vector3 fire, bool announce)
        {
            respawnSeat = seat;
            respawnFire = fire;
            if (announce) camp?.Notify("기절하면 이 모닥불에서 깨어나요");
        }

        /// <summary>깨어날 자리를 처음 자리로 되돌린다(앉기 전의 아침으로 되감았을 때).</summary>
        public void ClearRespawn() => respawnSeat = null;

        bool RespawnFireStands
        {
            get
            {
                if (!respawnSeat.HasValue) return false;
                foreach (var fire in FireSource.All)
                    if (fire != null && fire.Feedable && Across(fire.Position, respawnFire) <= SameFire) return true;
                return false;
            }
        }

        bool TryRespawnPoint(out Vector3 point)
        {
            point = default;
            return RespawnFireStands && TrySafeSpot(respawnSeat.Value, out point);
        }
    }
}
