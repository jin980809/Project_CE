using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 바닥에 떨어졌을 때만 다르게 보이는 재료의 모델과 크기(12-29 요청서, GDD 8-1). 손에 드는 모델은 바뀌지 않는다.
    /// 여기 없는 재료는 손에 드는 모델을 그대로 쓰고, 작으면 GroundItem의 최소 크기까지 키운다.
    /// </summary>
    internal static class GroundItemLook
    {
        // 바닥에서 보이는 가장 긴 쪽 길이(m). 풀잎은 색이 풀밭과 비슷해 더 크게 한다.
        private const float WoodSize = .5f, BerrySize = .45f, HerbSize = .6f;
        // 어떤 나무를 베어도 같은 토막을 쓴다.
        private const string WoodModel = "CE_WoodChunk", CutName = "WoodCut";

        /// <summary>바닥에서 보일 크기를 따로 정해 둔 재료면 true.</summary>
        public static bool TrySize(ResourceType type, out float size)
        {
            switch (type)
            {
                case ResourceType.Wood: size = WoodSize; return true;
                // 크기로 독 열매를 가려낼 수 없게 둘을 같게 둔다.
                case ResourceType.Berry:
                case ResourceType.PoisonBerry: size = BerrySize; return true;
                case ResourceType.Herb: size = HerbSize; return true;
                default: size = 0f; return false;
            }
        }

        /// <summary>바닥에서만 쓰는 모델. 없으면 null(손에 드는 모델을 쓴다).</summary>
        public static GameObject Model(ResourceType type) => type == ResourceType.Wood ? WorldPropModels.Load(WoodModel) : FarmModel(type);

        internal static GameObject FarmModel(ResourceType type)
        {
            if (!Crops.IsCrop(type) && !Crops.IsSeed(type) && type is not (ResourceType.Hoe or ResourceType.Lasso or ResourceType.TroughKit)) return null;
            return Resources.Load<GameObject>("CEFarm/Ready/" + type);
        }

        /// <summary>토막의 잘린 면에 통나무와 같은 나이테를 입힌다. 나무껍질 재질을 못 찾으면 모델의 단색 그대로 둔다.</summary>
        public static void Dress(GameObject model)
        {
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                var materials = renderer.sharedMaterials;
                var cut = CutMaterials.Wood(materials);
                if (cut == null) continue;
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i] != null && materials[i].name == CutName) materials[i] = cut;
                renderer.sharedMaterials = materials;
            }
        }
    }
}
