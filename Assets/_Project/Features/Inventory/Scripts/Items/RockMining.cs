using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 섬에 놓인 바위를 채집물로 만든다(12-15 사용자). 줍는 돌(FieldRock 모델)만 E로 줍고, 나머지 바위는 크기와 상관없이 곡괭이로 캔다.
    /// 크기로 줍기·캐기를 나눴을 때는 비슷해 보이는 바위가 서로 달라 헷갈렸다. 절벽·돌산 기둥은 지형이라 섬 생성이 내놓지 않는다.
    /// 섬 생성(WorldGen)이 Core <see cref="MineableRocks"/>로 바위를 하나씩 내놓는다.
    /// </summary>
    internal static class RockMining
    {
        // 줍는 돌: 나오는 돌 수와 다시 생기는 시간(초). 예전 작은 돌무더기 프리팹과 같게.
        private const int PickupAmount = 2;
        private const float PickupRespawnSeconds = 45f;
        // 다 캔 바위가 다시 생기는 시간(초). 돌이 3~8개나 나오므로 줍는 돌보다 길게.
        private const float RespawnSeconds = 300f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register() => MineableRocks.Prepare = Prepare;

        private static bool Prepare(GameObject rock, bool pickup)
        {
            if (rock.GetComponentInChildren<ResourceNode>(true) != null) return false;
            var renderers = rock.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return false;
            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            ResourceNode.AddRock(rock, ResourceType.Stone, !pickup, pickup ? PickupAmount : 1,
                Mathf.Max(bounds.extents.x, bounds.extents.z), pickup ? PickupRespawnSeconds : RespawnSeconds);
            return true;
        }
    }
}
