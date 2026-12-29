using System.Collections.Generic;

namespace ProjectCE.Core
{
    /// <summary>
    /// 날고기 종류마다 하나씩 있는 대표 요리(12-29 사용자). 섬에서 구하는 재료만 쓴다.
    /// 냄비 요리는 아무 재료나 섞을 수 있고(StewRules), 재료가 여기 적힌 조합이면 이름만 대표 요리로 바뀐다. 회복량은 StewRules 그대로다.
    /// 프라이팬 요리는 프라이팬이 들어올 때까지 레시피만 적어 둔다. 모델 주문서는 Tools/Blender/model_requests.json이고 Id가 파일 이름이다.
    /// </summary>
    public static class SignatureDishes
    {
        public enum Tool { Pot, Pan }

        public sealed class Dish
        {
            public string Id, Name;
            public Tool Tool;
            public bool Salt;
            /// <summary>필요한 재료와 최소 개수. 첫째가 대표 날고기.</summary>
            public ResourceCost[] Needs;
            public ResourceType Main => Needs[0].Type;
        }

        public static readonly IReadOnlyList<Dish> All = new[]
        {
            Make("RabbitBerryStew", "토끼 열매 스튜", Tool.Pot, new ResourceCost(ResourceType.RabbitMeat, 1), new ResourceCost(ResourceType.Berry, 1)),
            Make("WolfHotpot", "늑대 전골", Tool.Pot, new ResourceCost(ResourceType.WolfMeat, 2)),
            Make("BirdBananaSoup", "새고기 바나나 수프", Tool.Pot, new ResourceCost(ResourceType.BirdMeat, 1), new ResourceCost(ResourceType.Banana, 1)),
            Make("CoconutChickenStew", "코코넛 닭 스튜", Tool.Pot, new ResourceCost(ResourceType.ChickenMeat, 1), new ResourceCost(ResourceType.CoconutFlesh, 1)),
            Make("CrabPot", "통게탕", Tool.Pot, new ResourceCost(ResourceType.Crab, 2)),
            Make("CoconutPikeSoup", "강꼬치 코코넛 수프", Tool.Pot, new ResourceCost(ResourceType.Pike, 1), new ResourceCost(ResourceType.CoconutFlesh, 1)),
            Make("VenisonBerrySteak", "사슴 열매 스테이크", Tool.Pan, new ResourceCost(ResourceType.Venison, 1), new ResourceCost(ResourceType.Berry, 1)),
            Make("BoarBananaFry", "멧돼지 바나나 볶음", Tool.Pan, new ResourceCost(ResourceType.BoarMeat, 1), new ResourceCost(ResourceType.Banana, 1)),
            Make("SharkCoconutSteak", "상어 코코넛 스테이크", Tool.Pan, new ResourceCost(ResourceType.SharkMeat, 1), new ResourceCost(ResourceType.CoconutFlesh, 1)),
            Make("PerchSaltFry", "농어 소금구이", Tool.Pan, new ResourceCost(ResourceType.Perch, 1)),
            Make("SalmonBerrySteak", "연어 열매 스테이크", Tool.Pan, new ResourceCost(ResourceType.Salmon, 1), new ResourceCost(ResourceType.Berry, 1)),
        };

        // 대표 요리에는 모두 소금이 들어간다. 소금을 만들 이유가 되고, 아무렇게나 섞은 냄비와 구별된다.
        private static Dish Make(string id, string name, Tool tool, params ResourceCost[] needs) =>
            new Dish { Id = id, Name = name, Tool = tool, Salt = true, Needs = needs };

        /// <summary>넣은 재료로 되는 대표 요리. 적힌 재료를 모두 적힌 개수 이상 넣고 다른 종류는 섞지 않아야 한다. 없으면 null.</summary>
        public static Dish Find(IReadOnlyList<ResourceType> ingredients, bool salt, Tool tool)
        {
            foreach (var dish in All)
                if (dish.Tool == tool && (salt || !dish.Salt) && Matches(dish, ingredients)) return dish;
            return null;
        }

        /// <summary>이 날고기의 대표 요리. 없으면 null.</summary>
        public static Dish Of(ResourceType main)
        {
            foreach (var dish in All)
                if (dish.Main == main) return dish;
            return null;
        }

        /// <summary>지금 게임에서 만들 수 있는지. 프라이팬은 아직 없다.</summary>
        public static bool CanMake(Dish dish) => dish.Tool == Tool.Pot;

        /// <summary>"토끼고기 + 열매 + 소금"처럼 재료를 한 줄로.</summary>
        public static string NeedsText(Dish dish)
        {
            var text = new System.Text.StringBuilder();
            foreach (var need in dish.Needs)
            {
                if (text.Length > 0) text.Append(" + ");
                text.Append(ResourceTypeNames.Korean(need.Type));
                if (need.Amount > 1) text.Append(' ').Append(need.Amount);
            }
            if (dish.Salt) text.Append(" + ").Append(ResourceTypeNames.Korean(ResourceType.Salt));
            return text.ToString();
        }

        private static bool Matches(Dish dish, IReadOnlyList<ResourceType> ingredients)
        {
            int used = 0;
            foreach (var need in dish.Needs)
            {
                int have = 0;
                // 독 열매를 넣었다고 이름이 달라지면 독을 알아챌 수 있어 열매로 센다.
                foreach (var type in ingredients)
                    if ((type == ResourceType.PoisonBerry ? ResourceType.Berry : type) == need.Type) have++;
                if (have < need.Amount) return false;
                used += have;
            }
            return used == ingredients.Count;
        }
    }
}
