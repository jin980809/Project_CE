using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 같은 섬에 있는 동료 목록(UI/UX 기획서 5장 지도 "멀티일 때는 파티원 위치 포함").
    /// 멀티 접속 쪽이 동료 아바타가 생길 때 <see cref="Add"/>, 사라질 때 <see cref="Remove"/>한다.
    /// </summary>
    public static class PartyMembers
    {
        static readonly List<IPartyMember> all = new List<IPartyMember>();

        public static IReadOnlyList<IPartyMember> All => all;

        public static void Add(IPartyMember member)
        {
            if (member != null && !all.Contains(member)) all.Add(member);
        }

        public static void Remove(IPartyMember member) => all.Remove(member);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() => all.Clear();
    }
}
