using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>먹거나 들 수 있게 놓인 요리 하나. 모닥불 옆 자리(<see cref="FireDish"/>)와 들어서 옮겨 놓은 것(<see cref="FieldDish"/>)을 같이 다룬다.</summary>
    interface IServedDish
    {
        /// <summary>놓여 있는 요리. 다 먹었거나 누가 들고 갔으면 null.</summary>
        Meal Meal { get; }

        Vector3 Spot { get; }

        /// <summary>먹던 자리에서 통째로 없어졌는지(누가 들고 감, 모닥불 철거). 다 먹은 것은 아니다.</summary>
        bool Gone { get; }

        /// <summary>한 그릇 뜬다. 뜬 그릇은 <see cref="Core.Meal.Served"/>로 온다. 남은 것이 없으면 false.</summary>
        bool TakeBowl();

        /// <summary>내가 두 손으로 든다.</summary>
        void Lift();
    }
}
