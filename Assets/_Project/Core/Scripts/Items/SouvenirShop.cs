using System.Collections.Generic;

namespace ProjectCE.Core
{
    /// <summary>
    /// 선착장 기념품점의 물건·값·내 돈과, 산 물건을 섬까지 들고 가는 상자. 씬이 바뀌면 씬 오브젝트는 사라지므로 static으로 둔다.
    /// 선착장이 켜질 때 <see cref="Open"/>으로 비우고, 섬에서 기본 물건을 받을 때 <see cref="TakeAll"/>로 꺼낸다.
    /// 값은 도구를 하나 사면 다른 것 하나, 소모품만 사면 3~4개가 되게 맞췄다(시트에 표가 없어 여기 둔다).
    /// </summary>
    public static class SouvenirShop
    {
        public const int StartMoney = 10000;

        public readonly struct Ware
        {
            public readonly ResourceType Item;
            public readonly int Price;
            /// <summary>한 사람이 하나만 살 수 있는 것(도구·모자).</summary>
            public readonly bool Single;

            public Ware(ResourceType item, int price, bool single)
            {
                Item = item;
                Price = price;
                Single = single;
            }
        }

        /// <summary>진열대 왼쪽부터의 순서. 씬 빌더가 이 순서대로 자리와 가격표를 만든다.</summary>
        public static readonly IReadOnlyList<Ware> Wares = new[]
        {
            new Ware(ResourceType.SwissKnife, 6000, true),
            new Ware(ResourceType.TinPot, 6000, true),
            new Ware(ResourceType.BottlePureWater, 3000, false),
            new Ware(ResourceType.ChocoBar, 2500, false),
            new Ware(ResourceType.HatSouvenir, 4000, true),
            new Ware(ResourceType.FryingPan, 6000, true),
        };

        private static readonly List<ResourceType> Basket = new List<ResourceType>();

        public static int Money { get; private set; } = StartMoney;

        public static IReadOnlyList<ResourceType> Bought => Basket;

        /// <summary>새로 장을 본다: 돈을 채우고 바구니를 비운다.</summary>
        public static void Open()
        {
            Money = StartMoney;
            Basket.Clear();
        }

        /// <summary>살 수 없으면 그 까닭, 살 수 있으면 null.</summary>
        public static string WhyNot(Ware ware) =>
            ware.Single && Basket.Contains(ware.Item) ? "이미 샀어요" : Money < ware.Price ? "돈이 모자라요" : null;

        public static bool Buy(Ware ware)
        {
            if (WhyNot(ware) != null) return false;
            Money -= ware.Price;
            Basket.Add(ware.Item);
            return true;
        }

        /// <summary>산 것을 모두 꺼내고 비운다. 다음 섬에서 또 받지 않는다.</summary>
        public static List<ResourceType> TakeAll()
        {
            var all = new List<ResourceType>(Basket);
            Open();
            return all;
        }

#if UNITY_5_3_OR_NEWER
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => Open();
#endif
    }
}
