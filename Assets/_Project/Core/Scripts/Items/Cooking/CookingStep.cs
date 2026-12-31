using System.Collections.Generic;

namespace ProjectCE.Core
{
    /// <summary>
    /// 조리 미니게임의 한 단계(12-29 사용자: 시간 순서대로 넣는 미니게임). 요리마다 순서가 다르고, 대표 요리가 아닌 냄비 요리는 넣은 재료로 순서를 만든다.
    /// </summary>
    public sealed class CookingStep
    {
        /// <summary>하는 일. 넣는 것(Water~Salt)은 재료 카드로, 손질(Flip~Baste)은 그림 위를 직접 눌러서 한다(12-31 사용자).</summary>
        public enum Act { Water, Main, Side, Salt, Flip, Stir, Skim, Baste }

        public Act Do;
        /// <summary>넣는 재료(물·소금 포함). 손질 동작이면 비어 있다.</summary>
        public IReadOnlyList<ResourceType> Items;
        public string Text;
        /// <summary>재료를 넣는 것이 아니라 손질하는 단계인지.</summary>
        public bool ByHand => Items.Count == 0;
        /// <summary>바늘이 끝까지 가는 시간(초).</summary>
        public float Seconds;

        private const float PutSeconds = 3.2f, HandSeconds = 2.8f;
        // 대표 요리가 아닌 냄비 요리의 순서. 없는 재료의 단계는 빠진다.
        private const string PlainOrder = "WMKOST";
        private static readonly IReadOnlyList<ResourceType> Nothing = new ResourceType[0];

        /// <summary>items는 Meal의 칸 순서. dish는 대표 요리가 아니면 null.</summary>
        public static List<CookingStep> Plan(IReadOnlyList<ResourceType?> items, SignatureDishes.Tool tool, SignatureDishes.Dish dish)
        {
            var main = new List<ResourceType>();
            var side = new List<ResourceType>();
            for (int i = Meal.FirstIngredient; i < Meal.FirstIngredient + Meal.Ingredients; i++)
                if (items[i] is ResourceType type)
                {
                    bool isMain = dish != null ? SignatureDishes.Counts(type, dish.Main) : !StewRules.IsFruit(type);
                    (isMain ? main : side).Add(type);
                }
            var steps = new List<CookingStep>();
            foreach (char code in dish != null ? dish.Order : PlainOrder)
            {
                var step = Make(code, items, main, side, tool == SignatureDishes.Tool.Pan);
                if (step != null) steps.Add(step);
            }
            return steps;
        }

        private static CookingStep Make(char code, IReadOnlyList<ResourceType?> items, List<ResourceType> main, List<ResourceType> side, bool pan)
        {
            switch (code)
            {
                case 'W': return items[Meal.WaterSlot] is ResourceType water ? Put(Act.Water, new[] { water }, "물 붓기") : null;
                case 'M': return main.Count > 0 ? Put(Act.Main, main, Names(main) + " 넣기") : null;
                case 'O': return side.Count > 0 ? Put(Act.Side, side, Names(side) + " 넣기") : null;
                case 'S': return items[Meal.SaltSlot].HasValue ? Put(Act.Salt, new[] { ResourceType.Salt }, "소금 뿌리기") : null;
                case 'F': return Hand(Act.Flip, "뒤집기");
                case 'T': return Hand(Act.Stir, pan ? "볶기" : "젓기");
                case 'R': return Hand(Act.Stir, "소스 졸이기");
                case 'K': return Hand(Act.Skim, "거품 걷기");
                default: return Hand(Act.Baste, "기름 끼얹기");
            }
        }

        private static CookingStep Put(Act act, IReadOnlyList<ResourceType> items, string text) => new CookingStep { Do = act, Items = items, Text = text, Seconds = PutSeconds };

        private static CookingStep Hand(Act act, string text) => new CookingStep { Do = act, Items = Nothing, Text = text, Seconds = HandSeconds };

        // "토끼고기", 종류가 섞이면 "토끼고기·게". 독 열매는 이름에서 드러나지 않게 가방의 이름을 그대로 쓴다.
        private static string Names(List<ResourceType> items)
        {
            var text = new List<string>();
            foreach (var item in items)
            {
                string name = ResourceTypeNames.Korean(item);
                if (!text.Contains(name)) text.Add(name);
            }
            return string.Join("·", text);
        }
    }
}
