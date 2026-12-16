using System;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 보여 주기용 플레이어 모델(대기실 등)을 만드는 창구. 움직임·입력·네트워크는 없고 겉모습만 있다.
    ///
    /// 몸·옷은 Hunting, 신발은 Inventory가 만들 줄 안다. 아웃게임이 그 기능들을 직접 참조하지 않도록
    /// 각자 여기에 만드는 방법을 등록하고, 쓰는 쪽은 <see cref="Create"/>만 부른다.
    /// 꾸미기 옷(대기실에서 고른 색·무늬)은 만든 모델에 <see cref="CharacterDresser.Dress"/>로 입힌다.
    /// </summary>
    public static class CharacterModels
    {
        /// <summary>게임을 시작할 때 입고 있는 차림(모자·셔츠·반바지·운동화).</summary>
        public static readonly TravelWear StarterWear =
            new TravelWear(TravelWear.Hat | TravelWear.Top | TravelWear.Bottom | TravelWear.Shoes);

        private static Func<Transform, TravelWear, GameObject> _body;
        private static Func<GameObject, GameObject> _shoes;

        /// <summary>몸과 옷을 만드는 방법을 등록한다. 모델을 못 만들면 null을 돌려준다.</summary>
        public static void RegisterBody(Func<Transform, TravelWear, GameObject> create) => _body = create;

        /// <summary>만든 모델에 운동화를 신기는 방법을 등록한다. 신긴 신발을 돌려주고, 못 신기면 null.</summary>
        public static void RegisterShoes(Func<GameObject, GameObject> wear) => _shoes = wear;

        /// <summary>parent 밑에 wear 차림의 모델을 만든다. 등록된 것이 없거나 모델이 없으면 null.</summary>
        public static GameObject Create(Transform parent, TravelWear wear)
        {
            var model = _body?.Invoke(parent, wear);
            if (model != null && wear.Has(TravelWear.Shoes))
            {
                WearShoes(model);
            }

            return model;
        }

        /// <summary>이미 있는 모델에 운동화를 신긴다. 신긴 신발(켜고 끌 수 있음)을 돌려주고, 못 신기면 null.</summary>
        public static GameObject WearShoes(GameObject model) => _shoes?.Invoke(model);
    }
}
