using System;
using System.Collections.Generic;

namespace ProjectCE.Core
{
    /// <summary>
    /// 모닥불 둘레에 놓인 요리들(<see cref="ProcessStation.Meals"/>). 북쪽(z)에서 오른쪽으로 45도씩 여덟 자리에 하나씩 놓는다.
    /// 불을 쓰지 않으므로 그동안 불에는 계속 고기를 구울 수 있고, 여러 사람이 저마다 조리해 놓을 수 있다.
    /// 멀티: 방장만 놓고 뜨며, 참가자는 <see cref="Write"/>한 숫자를 받아 <see cref="Apply"/>한다.
    /// </summary>
    public sealed class MealSpots
    {
        public const int Sides = 8;

        private readonly Meal[] _meals = new Meal[Sides];

        public event Action Changed;

        /// <summary>side 자리의 요리. 비었거나 없는 자리면 null.</summary>
        public Meal At(int side) => side >= 0 && side < Sides ? _meals[side] : null;

        public bool Any
        {
            get
            {
                foreach (var meal in _meals)
                    if (meal != null) return true;
                return false;
            }
        }

        /// <summary>side 자리에 놓는다. 그사이 다른 사람이 썼으면 가까운 빈자리에 놓는다. 자리가 없으면 false.</summary>
        public bool Place(int side, Meal meal)
        {
            if (meal == null || side < 0 || side >= Sides) return false;
            for (int step = 0; step < Sides; step++)
            {
                int turn = (step + 1) / 2 * (step % 2 == 0 ? 1 : -1), at = (side + turn + Sides) % Sides;
                if (_meals[at] != null) continue;
                _meals[at] = meal;
                Changed?.Invoke();
                return true;
            }
            return false;
        }

        /// <summary>한 그릇 뜬다. 마지막 그릇이면 자리가 빈다.</summary>
        public bool TakeBowl(int side, out StewBowl bowl)
        {
            bowl = default;
            var meal = At(side);
            if (meal == null || !meal.TakeBowl(out bowl)) return false;
            if (meal.Left <= 0) _meals[side] = null;
            Changed?.Invoke();
            return true;
        }

        /// <summary>side 자리의 요리를 통째로 들어낸다. 비었으면 null.</summary>
        public Meal Remove(int side)
        {
            var meal = At(side);
            if (meal == null) return null;
            _meals[side] = null;
            Changed?.Invoke();
            return meal;
        }

        public void Clear()
        {
            Array.Clear(_meals, 0, Sides);
            Changed?.Invoke();
        }

        /// <summary>놓인 요리마다 자리 번호와 <see cref="Meal.Write"/>.</summary>
        public int[] Write()
        {
            var data = new List<int>();
            for (int side = 0; side < Sides; side++)
            {
                if (_meals[side] == null) continue;
                data.Add(side);
                _meals[side].Write(data);
            }
            return data.ToArray();
        }

        public void Apply(IReadOnlyList<int> data)
        {
            Array.Clear(_meals, 0, Sides);
            if (data != null)
                for (int i = 0; i + Meal.DataSize < data.Count; i += Meal.DataSize + 1)
                    if (data[i] >= 0 && data[i] < Sides) _meals[data[i]] = Meal.Read(data, i + 1);
            Changed?.Invoke();
        }
    }
}
