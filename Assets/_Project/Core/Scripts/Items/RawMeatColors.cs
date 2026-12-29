using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>종류별 날고기와 구운 것의 대표 색. 가방 칸의 임시 색과 모닥불 꼬챙이의 날것 색이 같이 쓴다.</summary>
    public static class RawMeatColors
    {
        public static bool TryGet(ResourceType type, out Color color)
        {
            switch (type)
            {
                case ResourceType.RabbitMeat: color = new Color(.86f, .52f, .48f); return true;
                case ResourceType.Venison: color = new Color(.50f, .10f, .12f); return true;
                case ResourceType.BoarMeat: color = new Color(.74f, .25f, .24f); return true;
                case ResourceType.WolfMeat: color = new Color(.46f, .16f, .17f); return true;
                case ResourceType.BirdMeat: color = new Color(.72f, .36f, .33f); return true;
                case ResourceType.ChickenMeat: color = new Color(.94f, .72f, .60f); return true;
                case ResourceType.SharkMeat: color = new Color(.86f, .74f, .72f); return true;
                case ResourceType.Crab: color = new Color(.45f, .25f, .20f); return true;
                case ResourceType.RoastCrab: color = new Color(.88f, .34f, .14f); return true;
                case ResourceType.Perch: color = new Color(.50f, .55f, .28f); return true;
                case ResourceType.Pike: color = new Color(.33f, .44f, .30f); return true;
                case ResourceType.Salmon: color = new Color(.62f, .66f, .72f); return true;
                case ResourceType.RoastRabbit: color = new Color(.58f, .30f, .15f); return true;
                case ResourceType.RoastVenison: color = new Color(.36f, .17f, .10f); return true;
                case ResourceType.RoastBoar: color = new Color(.60f, .29f, .12f); return true;
                case ResourceType.RoastWolf: color = new Color(.32f, .19f, .13f); return true;
                case ResourceType.RoastBird: color = new Color(.55f, .30f, .13f); return true;
                case ResourceType.RoastChicken: color = new Color(.80f, .48f, .16f); return true;
                case ResourceType.RoastShark: color = new Color(.76f, .56f, .36f); return true;
                case ResourceType.RoastPerch: color = new Color(.66f, .47f, .20f); return true;
                case ResourceType.RoastPike: color = new Color(.50f, .38f, .17f); return true;
                case ResourceType.RoastSalmon: color = new Color(.82f, .45f, .27f); return true;
                default: color = default; return false;
            }
        }
    }
}
