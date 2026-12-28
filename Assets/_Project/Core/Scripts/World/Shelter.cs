using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 쉼터 안인지 본다(GDD 7-1): 머리 위에 지붕이 있고 둘레 4면 중 3면 이상이 플레이어가 지은 것으로 막힌 곳.
    /// 체온(쉼터 +1.0°C), 침대 놓기, 동료 살리기(HP 100%)가 함께 쓴다. 나무·바위 밑은 쉼터가 아니다.
    /// </summary>
    public static class Shelter
    {
        /// <summary>feet(바닥 점)에 선 사람이 쉼터 안에 있는지. 날씨·체온과 같은 기준(<see cref="WeatherCover"/>)을 쓴다.</summary>
        public static bool Inside(Vector3 feet) => WeatherCover.At(feet, 1.6f, 1.3f) == CoverKind.Shelter;

        /// <summary>플레이어가 지은 것(다 지은 건설 부품이나 회수할 수 있는 시설)의 충돌체인지.</summary>
        public static bool IsBuilt(Collider c)
        {
            var part = c.GetComponentInParent<IConstructionTraversal>();
            return part != null ? part.IsSolidConstruction : c.GetComponentInParent<IDemolishable>() != null;
        }
    }
}
