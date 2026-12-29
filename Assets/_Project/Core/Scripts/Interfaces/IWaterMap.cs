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
        /// <summary>
        /// position이 연못 물 안이면 그 연못의 수면 높이와 바닥까지의 수심(물가 모양 그대로). 바다는 TryGetWaterColumn이 본다.
        /// 생존자가 물속에 서 있는지, 짐승이 얕은 물가까지 들어올 수 있는지 볼 때 씁니다.
        /// </summary>
        bool TryGetPondColumn(Vector3 position, out float surfaceY, out float depth);
        /// <summary>position이 고인 민물(연못·샘) 안인지. 흐르는 강과 바다는 false. 물고기는 고인 물에 살지 않는다(12-29).</summary>
        bool InStillWater(Vector3 position);
        /// <summary>
        /// position에서 reach(m) 안의 가장 가까운 물가. edge는 물이 시작되는 곳(땅 높이), toWater는 그 물 쪽 수평 방향.
        /// 생존자가 물가에 엎드려 마실 자리를 정할 때 씁니다. 물이 없으면 false.
        /// </summary>
        bool TryFindShore(Vector3 position, float reach, out Vector3 edge, out Vector3 toWater);
    }
}
