using Mirror;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>모닥불 옆에서 들어 옮기는 요리(FieldDish) 메시지(12-31, LocalDishSync). Deck이 0이 아니면 Ground·Yaw는 그 뗏목 기준이다.</summary>
    public static class LocalDishMessages
    {
        /// <summary>→ 방장: 요리를 들겠다. Dish가 0이면 모닥불(Kind, Station) 옆 Side 자리의 요리다.</summary>
        public struct DishLift : NetworkMessage
        {
            public long Dish;
            public byte Kind;
            public long Station;
            public int Side;
        }

        /// <summary>→ 방장: 들고 있던 요리를 내려놓겠다.</summary>
        public struct DishPut : NetworkMessage
        {
            public long Dish;
            public Vector3 Ground;
            public float Yaw;
            public long Deck;
        }

        /// <summary>→ 방장: 한 그릇 떠 달라. 답은 LocalStationMessages.MealServed로 간다.</summary>
        public struct DishEat : NetworkMessage
        {
            public long Dish;
        }

        /// <summary>방장 → 모두: 요리 하나의 지금 상태. Meal(Meal.Write)이 비었으면 없어졌다. Slot은 든 사람, 놓여 있으면 -1.</summary>
        public struct DishState : NetworkMessage
        {
            public long Dish;
            public int[] Meal;
            public int Slot;
            public Vector3 Ground;
            public float Yaw;
            public long Deck;
        }

        /// <summary>방장 → 모두: 옮긴 요리를 모두 치운다. 이 뒤에 남은 요리의 DishState가 온다(늦게 들어옴, 저장본 되살리기).</summary>
        public struct DishClear : NetworkMessage
        {
        }
    }
}
