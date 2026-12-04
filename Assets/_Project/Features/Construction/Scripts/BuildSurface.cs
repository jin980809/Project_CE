using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>섬 지형만 설치 표면으로 허용하고 건물 지붕·바위·바다에는 설치하지 않습니다.</summary>
    public class BuildSurface : MonoBehaviour
    {
        /// <summary>
        /// 설치 표면인지. BuildSurface가 붙은 물체 아래이거나 Unity Terrain이면 지면으로 봅니다.
        /// 시드 섬은 Terrain을 Play 때 새로 만들 수 있어 컴포넌트 대신 콜라이더 종류로도 판별합니다.
        /// </summary>
        public static bool Is(Collider collider) =>
            collider is TerrainCollider || collider.GetComponentInParent<BuildSurface>() != null;
    }
}
