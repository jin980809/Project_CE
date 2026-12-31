using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>방장이 알려 주는 동물 한 마리(번호, 종류, 위치·방향, 이미 죽어 누워 있는지).</summary>
    public struct WildlifeAnimal
    {
        public long Id;
        public WildlifeKind Kind;
        public Vector3 Position;
        public Quaternion Rotation;
        public bool Dead;
        /// <summary>죽은 뒤 지난 시간(초). 늦게 들어온 사람도 같은 만큼 썩은 몸을 보게 한다.</summary>
        public float DeadAge;
    }
}
