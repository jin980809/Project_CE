using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    // 지도에 동료 위치를 보이려고(UI/UX 기획서 5장 지도) 남의 아바타를 Core PartyMembers에 알린다. 내 아바타는 넣지 않는다.
    public sealed partial class NetworkSurvivor : IPartyMember
    {
        string IPartyMember.Name => _nickname;

        Color IPartyMember.Color => NameColor;

        Vector3 IPartyMember.Position => transform.position;

        bool IPartyMember.Down => _down;
    }
}
