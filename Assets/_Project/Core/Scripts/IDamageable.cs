using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 피해를 받을 수 있는 것(지금은 생존자). 멧돼지 같은 적대 동물(Hunting)이 플레이어 쪽 구현을 몰라도 때릴 수 있게 Core에 둡니다.
    /// 나중에 팀 체력·전투 시스템(Combat)이 생기면 그쪽이 이 인터페이스를 구현하면 됩니다.
    /// </summary>
    public interface IDamageable
    {
        /// <summary>쓰러지지 않아 공격 대상이 될 수 있으면 true.</summary>
        bool Alive { get; }

        /// <summary>source 쪽에서 amount만큼 피해를 준다. 무적 시간이거나 이미 쓰러져 있어서 받지 않았으면 false.</summary>
        bool TakeDamage(float amount, Vector3 source);
    }
}
