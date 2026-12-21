using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 사람·동물·화살·건축은 막지만 삽으로 밑을 파낼 수는 있는 충돌체 표시(나무 그루터기).
    /// 땅 파기(WorldGen)는 채집(Inventory)을 모르므로 이것만 보고 건너뛴다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoftObstacle : MonoBehaviour
    {
    }
}
