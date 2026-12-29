using System;

namespace ProjectCE.Core
{
    /// <summary>
    /// 짐승·물고기 종류마다 따로 있는 날고기 11종(12-29 사용자). 이름과 모양만 다르고, 굽기·수치·상하기는 모두 짝이 되는 원래 날것을 따른다.
    /// 구운 것도 종류마다 따로 있고(Roasted), 수치는 짝이 되는 구운 고기·구운 생선과 같다. 게는 통게째 구워 구운 통게가 되고, 수치는 구운 작은 고기와 같다. 원래 날고기·작은 날고기·날생선은 옛 저장에 남아 있을 수 있어 그대로 둔다.
    /// 서버 테스트도 이 파일을 함께 컴파일하므로 UnityEngine을 쓰지 않는다.
    /// </summary>
    public static class RawMeats
    {
        /// <summary>종류별 날고기 11종.</summary>
        public static readonly ResourceType[] Kinds =
        {
            ResourceType.RabbitMeat, ResourceType.Venison, ResourceType.BoarMeat, ResourceType.WolfMeat, ResourceType.BirdMeat,
            ResourceType.ChickenMeat, ResourceType.SharkMeat, ResourceType.Crab, ResourceType.Perch, ResourceType.Pike, ResourceType.Salmon,
        };

        /// <summary>종류별 날고기면 수치가 같은 원래 날것(날고기·작은 날고기·날생선), 종류별 구운 것이면 원래 구운 것, 아니면 그대로.</summary>
        public static ResourceType Original(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.RabbitMeat:
                case ResourceType.Venison:
                case ResourceType.BoarMeat:
                case ResourceType.WolfMeat:
                case ResourceType.BirdMeat:
                case ResourceType.ChickenMeat:
                case ResourceType.SharkMeat: return ResourceType.Meat;
                case ResourceType.Crab: return ResourceType.SmallMeat;
                case ResourceType.RoastCrab: return ResourceType.SmallRoastMeat;
                case ResourceType.RoastRabbit:
                case ResourceType.RoastVenison:
                case ResourceType.RoastBoar:
                case ResourceType.RoastWolf:
                case ResourceType.RoastBird:
                case ResourceType.RoastChicken:
                case ResourceType.RoastShark: return ResourceType.RoastMeat;
                case ResourceType.RoastPerch:
                case ResourceType.RoastPike:
                case ResourceType.RoastSalmon: return ResourceType.RoastFish;
                case ResourceType.Perch:
                case ResourceType.Pike:
                case ResourceType.Salmon: return ResourceType.Fish;
                default: return type;
            }
        }

        /// <summary>날고기·날생선인지(원래 3종과 종류별 11종). 굽지 않으면 배탈이 나고 밤을 넘기면 상한다.</summary>
        public static bool Is(ResourceType type) =>
            Original(type) is ResourceType.Meat or ResourceType.SmallMeat or ResourceType.Fish;

        /// <summary>날것을 모닥불에 구우면 나오는 것.</summary>
        public static ResourceType Roasted(ResourceType raw)
        {
            switch (raw)
            {
                case ResourceType.Crab: return ResourceType.RoastCrab;
                case ResourceType.RabbitMeat: return ResourceType.RoastRabbit;
                case ResourceType.Venison: return ResourceType.RoastVenison;
                case ResourceType.BoarMeat: return ResourceType.RoastBoar;
                case ResourceType.WolfMeat: return ResourceType.RoastWolf;
                case ResourceType.BirdMeat: return ResourceType.RoastBird;
                case ResourceType.ChickenMeat: return ResourceType.RoastChicken;
                case ResourceType.SharkMeat: return ResourceType.RoastShark;
                case ResourceType.Perch: return ResourceType.RoastPerch;
                case ResourceType.Pike: return ResourceType.RoastPike;
                case ResourceType.Salmon: return ResourceType.RoastSalmon;
                // 종류를 모르는 옛 날고기.
                case ResourceType.SmallMeat: return ResourceType.SmallRoastMeat;
                case ResourceType.Fish: return ResourceType.RoastFish;
                default: return ResourceType.RoastMeat;
            }
        }

        /// <summary>날생선인지.</summary>
        public static bool IsFish(ResourceType type) => Original(type) == ResourceType.Fish;

        /// <summary>모든 날것(원래 3종 + 종류별 11종)에 차례로 한다.</summary>
        public static void ForEach(Action<ResourceType> each)
        {
            each(ResourceType.Meat);
            each(ResourceType.SmallMeat);
            each(ResourceType.Fish);
            foreach (var kind in Kinds) each(kind);
        }
    }
}
