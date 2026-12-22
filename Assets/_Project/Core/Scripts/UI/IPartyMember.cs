using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>지도·플레이어 목록에 보여 줄 동료 한 명(나 말고). 멀티 접속 쪽이 구현해 <see cref="PartyMembers"/>에 넣는다.</summary>
    public interface IPartyMember
    {
        string Name { get; }
        /// <summary>이 사람을 구분하는 색(PlayerColors).</summary>
        Color Color { get; }
        Vector3 Position { get; }
        /// <summary>기절해 쓰러져 있음.</summary>
        bool Down { get; }
    }
}
