using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 섬 전체를 위에서 본 지도 그림. 섬 생성(WorldGen)이 그리고, 미니맵·전체 지도(UI)가 씁니다.
    /// 두 기능이 서로를 직접 참조하지 않도록 Core에 둡니다.
    /// </summary>
    public interface IIslandMap
    {
        /// <summary>지도 그림. 섬이 아직 없으면 null. 위쪽(v = 1)이 +Z(북쪽)입니다.</summary>
        Texture2D MapTexture { get; }

        /// <summary>
        /// 아직 밝히지 않은 곳에 보여 줄 섬 실루엣(바다는 같고 땅은 양피지색 한 가지). MapTexture와 크기·범위가 같다.
        /// 두 그림 모두 CPU에서 읽을 수 있다(밝힌 곳만 섞어 그리려고).
        /// </summary>
        Texture2D SilhouetteTexture { get; }

        /// <summary>그림이 덮는 월드 XZ 범위(x = 최소 X, y = 최소 Z, width·height = m).</summary>
        Rect MapArea { get; }
    }
}
