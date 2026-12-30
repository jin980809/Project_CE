using System.Collections.Generic;

namespace ProjectCE.Core
{
    /// <summary>
    /// 날고기 종류마다 하나씩 있는 대표 요리(12-29 사용자). 섬에서 구하는 재료만 쓴다.
    /// 냄비에는 아무 재료나 섞을 수 있고, 여기 적힌 조합이면 대표 요리가 되어 더 많이 회복한다(StewRules.DishBonus).
    /// 프라이팬은 물 없이 굽고, 여기 적힌 조합만 만들 수 있다. 모델 주문서는 Tools/Blender/model_requests.json이고 Id가 모델·그림의 파일 이름이다.
    /// </summary>
    public static class SignatureDishes
    {
        public enum Tool { Pot, Pan }

        /// <summary>먹을수록 줄어드는 모델·그림의 단계 수(가득 3 ~ 빈 그릇 0). Tools/Blender/dish_stages.py와 같다.</summary>
        public const int EatStages = 3;

        /// <summary>대표 요리가 아닌 냄비 요리에 같이 쓰는 모델·그림 이름.</summary>
        public const string PlainId = "PlainStew";

        public sealed class Dish
        {
            public string Id, Name;
            public Tool Tool;
            public bool Salt;
            /// <summary>필요한 재료와 최소 개수. 첫째가 대표 날고기.</summary>
            public ResourceCost[] Needs;
            /// <summary>조리 순서. 글자마다 한 단계: W 물, M 대표 날고기, O 다른 재료, S 소금, F 뒤집기, T 젓기·볶기, R 소스 졸이기, K 거품 걷기, B 기름 끼얹기, D 담기(CookingStep).</summary>
            public string Order;
            public ResourceType Main => Needs[0].Type;
        }

        public static readonly IReadOnlyList<Dish> All = new[]
        {
            Make("RabbitBerryStew", "토끼 열매 스튜", Tool.Pot, "WMKOSTD", new ResourceCost(ResourceType.RabbitMeat, 1), new ResourceCost(ResourceType.Berry, 1)),
            Make("WolfHotpot", "늑대 전골", Tool.Pot, "WMKTSTD", new ResourceCost(ResourceType.WolfMeat, 2)),
            Make("BirdBananaSoup", "새고기 바나나 수프", Tool.Pot, "WMOKSTD", new ResourceCost(ResourceType.BirdMeat, 1), new ResourceCost(ResourceType.Banana, 1)),
            Make("CoconutChickenStew", "코코넛 닭 스튜", Tool.Pot, "WMKSOTD", new ResourceCost(ResourceType.ChickenMeat, 1), new ResourceCost(ResourceType.CoconutFlesh, 1)),
            Make("CrabPot", "통게탕", Tool.Pot, "WSMKTD", new ResourceCost(ResourceType.Crab, 2)),
            Make("CoconutPikeSoup", "강꼬치 코코넛 수프", Tool.Pot, "WOMKSTD", new ResourceCost(ResourceType.Pike, 1), new ResourceCost(ResourceType.CoconutFlesh, 1)),
            Make("VenisonBerrySteak", "사슴 열매 스테이크", Tool.Pan, "MFSORD", new ResourceCost(ResourceType.Venison, 1), new ResourceCost(ResourceType.Berry, 1)),
            Make("BoarBananaFry", "멧돼지 바나나 볶음", Tool.Pan, "MTOSTD", new ResourceCost(ResourceType.BoarMeat, 1), new ResourceCost(ResourceType.Banana, 1)),
            Make("SharkCoconutSteak", "상어 코코넛 스테이크", Tool.Pan, "MSFOFD", new ResourceCost(ResourceType.SharkMeat, 1), new ResourceCost(ResourceType.CoconutFlesh, 1)),
            Make("PerchSaltFry", "농어 소금구이", Tool.Pan, "MSFBD", new ResourceCost(ResourceType.Perch, 1)),
            Make("SalmonBerrySteak", "연어 열매 스테이크", Tool.Pan, "MFSOBD", new ResourceCost(ResourceType.Salmon, 1), new ResourceCost(ResourceType.Berry, 1)),
        };

        // 대표 요리에는 모두 소금이 들어간다. 소금을 만들 이유가 되고, 아무렇게나 섞은 냄비와 구별된다.
        private static Dish Make(string id, string name, Tool tool, string order, params ResourceCost[] needs) =>
            new Dish { Id = id, Name = name, Tool = tool, Order = order, Salt = true, Needs = needs };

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

        /// <summary>요리할 때 쓰는 것의 이름.</summary>
        public static string ToolName(Tool tool) => tool == Tool.Pan ? "프라이팬" : "냄비";

        /// <summary>넣은 것이 이 재료로 치는지. 독 열매를 가려 내면 독을 알아챌 수 있어 열매로 센다.</summary>
        public static bool Counts(ResourceType item, ResourceType need) => (item == ResourceType.PoisonBerry ? ResourceType.Berry : item) == need;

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
                foreach (var type in ingredients)
                    if (Counts(type, need.Type)) have++;
                if (have < need.Amount) return false;
                used += have;
            }
            return used == ingredients.Count;
        }
    }
}
