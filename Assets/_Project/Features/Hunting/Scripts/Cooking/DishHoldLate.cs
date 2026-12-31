using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>내가 든 요리와 두 손을 맞추는 시점만 맡는다. 몸·팔 자세를 다듬는 다른 LateUpdate가 다 끝난 뒤여야 한다(연료통의 FuelCanHoldLate와 같은 까닭).</summary>
    [DefaultExecutionOrder(32000)]
    public sealed class DishHoldLate : MonoBehaviour
    {
        internal DishCarrier Carrier { get; set; }

        void LateUpdate()
        {
            if (Carrier != null) Carrier.Hold();
        }
    }
}
