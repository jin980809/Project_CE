using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 어디에 바다와 민물(연못)이 있는지. 섬 생성(WorldGen)이 알려 주고, 생존자(Hunting)가 물을 뜰 때 씁니다.
    /// 두 기능이 서로를 직접 참조하지 않도록 Core에 둡니다.
    /// </summary>
    public interface IWaterMap
    {
        /// <summary>position에서 reach(m) 안에 물이 있으면 그 종류. 민물을 바다보다 먼저 봅니다.</summary>
        WaterKind WaterNear(Vector3 position, float reach);
        /// <summary>해당 지점의 수면 높이와 바닥까지의 수심을 월드 단위로 반환한다.</summary>
        bool TryGetWaterColumn(Vector3 position, out float surfaceY, out float depth);
    }
}
