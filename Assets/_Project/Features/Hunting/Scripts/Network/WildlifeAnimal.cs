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
    }
}
