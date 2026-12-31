using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>모닥불 둘레 자리(<see cref="MealSpots"/>)에 놓인 요리.</summary>
    sealed class FireDish : IServedDish
    {
        readonly Camp camp;
        readonly int side;

        public FireDish(Camp camp, int side)
        {
            this.camp = camp;
            this.side = side;
        }

        public Meal Meal => camp.MealAt(side);
        public Vector3 Spot => camp.MealSpot(side);
        public bool Gone => camp.Retired;
        public bool TakeBowl() => camp.TakeBowl(side);
        public void Lift() => FieldDishes.RequestLift(camp.Station, side);
    }
}
