using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 조리를 마쳐 모닥불 옆에 놓인 요리 하나(GDD 5-2, 12-29 사용자: 냄비·프라이팬은 불에 걸지 않고 들고 조리한다).
    /// 넣은 재료와 조리 솜씨(별 1~3)로 이름과 회복량이 정해지고, 누구나 한 그릇씩 먹는다. 가방에는 담지 못한다.
    /// 멀티·저장은 <see cref="Write"/>한 숫자나 같은 값으로 옮긴다.
    /// </summary>
    public sealed class Meal
    {
        /// <summary>칸: 0 물, 1~3 재료, 4 소금.</summary>
        public const int WaterSlot = 0, FirstIngredient = 1, Ingredients = 3, SaltSlot = 4, SlotCount = 5;
        public const int MaxStars = 3;
        /// <summary><see cref="Write"/>가 쓰는 숫자 개수: 도구, 별, 남은 그릇, 칸 다섯.</summary>
        public const int DataSize = 3 + SlotCount;

        private readonly ResourceType?[] _items;
        private readonly List<ResourceType> _ingredients = new List<ResourceType>(Ingredients);

        public SignatureDishes.Tool Tool { get; }
        public int Stars { get; }
        public int Left { get; private set; }
        /// <summary>대표 요리. 아니면 null.</summary>
        public SignatureDishes.Dish Dish { get; }

        public int Bowls => StewRules.Bowls(_ingredients.Count, Tool);
        public string Name => StewRules.Name(_ingredients, Dish);
        public float Heal => StewRules.Heal(Dish) * StewRules.StarScale(Stars);
        public bool HasPoisonBerry => _ingredients.Contains(ResourceType.PoisonBerry);
        /// <summary>모델·그림 이름.</summary>
        public string ArtId => Dish != null ? Dish.Id : SignatureDishes.PlainId;
        public ResourceType? Item(int slot) => _items[slot];

        private Meal(ResourceType?[] items, SignatureDishes.Tool tool, int stars)
        {
            _items = items;
            Tool = tool;
            Stars = Mathf.Clamp(stars, 1, MaxStars);
            for (int i = FirstIngredient; i < FirstIngredient + Ingredients; i++)
                if (items[i].HasValue) _ingredients.Add(items[i].Value);
            Dish = SignatureDishes.Find(_ingredients, items[SaltSlot].HasValue, tool);
            Left = Bowls;
        }

        /// <summary>items(칸 순서)로 요리가 되면 만든다. 냄비는 물과 재료가 있어야 하고, 프라이팬은 대표 요리 조합이어야 한다. 안 되면 null.</summary>
        public static Meal Make(IReadOnlyList<ResourceType?> items, SignatureDishes.Tool tool, int stars)
        {
            if (items == null || items.Count != SlotCount) return null;
            var copy = new ResourceType?[SlotCount];
            for (int i = 0; i < SlotCount; i++)
            {
                if (items[i] is ResourceType type && !Fits(i, type, tool)) return null;
                copy[i] = items[i];
            }
            var meal = new Meal(copy, tool, stars);
            bool made = tool == SignatureDishes.Tool.Pan ? meal.Dish != null : copy[WaterSlot].HasValue && meal._ingredients.Count > 0;
            return made ? meal : null;
        }

        /// <summary>이 칸에 넣을 수 있는 종류인지.</summary>
        public static bool Fits(int slot, ResourceType type, SignatureDishes.Tool tool) =>
            slot == WaterSlot ? tool == SignatureDishes.Tool.Pot && StewRules.IsWater(type)
            : slot == SaltSlot ? type == ResourceType.Salt : StewRules.IsIngredient(type);

        public void PerBowl(out float hunger, out float thirst)
        {
            StewRules.PerBowl(_ingredients, _items[WaterSlot], _items[SaltSlot].HasValue, Tool, Dish, out hunger, out thirst);
            hunger *= StewRules.StarScale(Stars);
            thirst *= StewRules.StarScale(Stars);
        }

        /// <summary>한 그릇 뜬다. 남은 것이 없으면 false.</summary>
        public bool TakeBowl(out StewBowl bowl)
        {
            bowl = default;
            if (Left <= 0) return false;
            Left--;
            PerBowl(out float hunger, out float thirst);
            bowl = new StewBowl { Name = Name, Hunger = hunger, Thirst = thirst, Heal = Heal, PoisonBerry = HasPoisonBerry };
            return true;
        }

        /// <summary>조리에 든 것(물은 그릇째). 조리한 사람 가방에서 뺀다.</summary>
        public List<ResourceCost> Costs()
        {
            var costs = new List<ResourceCost>();
            foreach (var item in _items)
            {
                if (!item.HasValue) continue;
                int at = costs.FindIndex(c => c.Type == item.Value);
                if (at < 0) costs.Add(new ResourceCost(item.Value, 1));
                else costs[at] = new ResourceCost(item.Value, costs[at].Amount + 1);
            }
            return costs;
        }

        /// <summary>물을 붓고 돌려받는 빈 그릇. 물이 안 드는 요리면 null.</summary>
        public ResourceType? Vessel => _items[WaterSlot] is ResourceType water ? WaterVessels.Empty(water) : (ResourceType?)null;

        public void Write(List<int> to)
        {
            to.Add((int)Tool);
            to.Add(Stars);
            to.Add(Left);
            foreach (var item in _items) to.Add(item.HasValue ? (int)item.Value : -1);
        }

        /// <summary><see cref="Write"/>한 숫자를 from부터 읽는다. 요리가 될 수 없는 값이면 null.</summary>
        public static Meal Read(IReadOnlyList<int> data, int from = 0)
        {
            if (data == null || from < 0 || data.Count < from + DataSize) return null;
            var items = new ResourceType?[SlotCount];
            for (int i = 0; i < SlotCount; i++)
                if (data[from + 3 + i] is var raw && raw >= 0) items[i] = (ResourceType)raw;
            var tool = data[from] == (int)SignatureDishes.Tool.Pan ? SignatureDishes.Tool.Pan : SignatureDishes.Tool.Pot;
            return Make(items, tool, data[from + 1])?.WithLeft(data[from + 2]);
        }

        /// <summary>남은 그릇 수를 맞춘다(저장·동기화).</summary>
        public Meal WithLeft(int left)
        {
            Left = Mathf.Clamp(left, 1, Bowls);
            return this;
        }

        // ---- 떠먹기: 동기화(로컬 멀티)가 생존 수치(사냥)를 몰라도 되게 잇는다.

        /// <summary>이 PC의 사람이 한 그릇을 떴다.</summary>
        public static event Action<StewBowl> Served;

        public static void Serve(StewBowl bowl) => Served?.Invoke(bowl);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetHooks() => Served = null;
    }
}
