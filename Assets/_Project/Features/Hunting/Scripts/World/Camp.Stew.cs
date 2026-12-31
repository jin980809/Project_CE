using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 모닥불 요리(GDD 5-2). 냄비나 프라이팬을 들고 E를 누르면 조리 화면(CookingWindow)이 뜨고, 다 만든 요리는 불 옆에 놓인다(12-29 사용자).
    // 불에는 아무것도 걸지 않으므로 그동안에도 고기를 구울 수 있다. 상태와 규칙은 Core의 MealSpots·Meal, 모습은 MealView.
    public sealed partial class Camp
    {
        /// <summary>든 것으로 여기서 요리할 수 있는지(불이 꺼져 있어도 true: E를 누르면 불부터 살리라고 알린다).</summary>
        public bool CanCook(ResourceType? held) => Store != null && !Retired && held.HasValue && ResourceTypeNames.IsPot(held.Value);

        string CookHint(ResourceType? held) => CanCook(held) ? "[E] " + ResourceTypeNames.Korean(held.Value) + (held == ResourceType.FryingPan ? "으로" : "로") + " 요리하기" : null;

        // ---- 불 옆에 놓인 요리

        // 불 가운데에서 요리까지(m). 돌 테두리 바로 바깥이다. 불 높이와 이만큼 넘게 다르면 땅이 아니라 불과 같은 높이에 둔다(지은 바닥 위).
        const float MealAway = 1.02f, MealStep = .25f;

        /// <summary>땅 높이를 재는 법(섬이 알려 준다).</summary>
        public System.Func<Vector3, Vector3?> Ground { get; set; }

        public Vector3 MealSpot(int side) => MealSpot(side, out _);

        /// <summary>side 쪽 요리 자리. level은 거기 땅이 불과 비슷한 높이인지.</summary>
        public Vector3 MealSpot(int side, out bool level)
        {
            var at = fire.Position + Quaternion.Euler(0, side * 360f / MealSpots.Sides, 0) * Vector3.forward * MealAway;
            var land = Ground?.Invoke(at);
            level = land.HasValue && Mathf.Abs(land.Value.y - fire.Position.y) <= MealStep;
            return level ? land.Value : at;
        }

        /// <summary>side 자리의 요리. 없으면 null.</summary>
        public Meal MealAt(int side) => Retired ? null : Station.Meals.At(side);

        /// <summary>놓인 요리 앞의 안내. 불 옆이든 옮겨 놓은 것이든 같다.</summary>
        internal static string MealHint(Meal meal)
        {
            if (meal == null) return null;
            meal.PerBowl(out float hunger, out float thirst);
            // 섬에서 독 열매가 밝혀지기 전에는 알려 주지 않는다(BerryLore).
            return "[E] " + meal.Name + " 먹기 · 길게 들기 · " + meal.Left + "그릇 남음   " + (meal.HasPoisonBerry && BerryLore.Known ? "독 열매가 들어 있다"
                : "체력 +" + Mathf.RoundToInt(meal.Heal) + " 포만감 +" + Mathf.RoundToInt(hunger) + " 수분 +" + Mathf.RoundToInt(thirst));
        }

        /// <summary>한 그릇 뜬다. 멀티에서는 방장에게 부탁한다. 뜬 그릇은 <see cref="Meal.Served"/>로 온다. 남은 것이 없으면 false.</summary>
        public bool TakeBowl(int side)
        {
            if (MealAt(side) == null) return false;
            if (ProcessStation.Net != null) ProcessStation.Net.RequestBowl(Station, side);
            else if (Station.Meals.TakeBowl(side, out var bowl)) Meal.Serve(bowl);
            return true;
        }
    }
}
