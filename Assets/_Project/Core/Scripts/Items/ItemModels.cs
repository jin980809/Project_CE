using System;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 아이템 모델(프리팹)을 찾는 곳. 모델 목록은 인벤토리(ItemHeldModels)가 갖고 있고, 사냥 쪽(헤엄치는 물고기·창 등)도
    /// 같은 모델을 쓰고 싶어서 기능끼리 직접 참조하지 않게 Core에 둡니다. 인벤토리가 시작할 때 SetSource로 등록합니다.
    /// 등록이 없거나 모델이 없으면 null이라, 부르는 쪽은 예전 임시 모양을 그대로 씁니다.
    /// </summary>
    public static class ItemModels
    {
        private static Func<ResourceType, GameObject> _source;

        public static void SetSource(Func<ResourceType, GameObject> source) => _source = source;

        public static GameObject Prefab(ResourceType item) => _source?.Invoke(item);
    }
}
