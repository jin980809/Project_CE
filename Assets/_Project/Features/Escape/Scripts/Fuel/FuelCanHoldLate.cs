using UnityEngine;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 내가 든 연료통을 손에 맞추는 시점만 맡는다. <see cref="FuelCarrier"/>는 E를 다른 기능보다 먼저 가져가야 해서 앞 순서로 돌고,
    /// 손에 매다는 것은 몸·팔 자세를 다듬는 다른 LateUpdate가 다 끝난 뒤여야 해서 순서를 나눴다(달릴 때 통이 손보다 늦게 따라오던 문제, 12-09).
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public sealed class FuelCanHoldLate : MonoBehaviour
    {
        private FuelCarrier _carrier;

        private void LateUpdate()
        {
            if (_carrier == null) _carrier = GetComponent<FuelCarrier>();
            if (_carrier != null) _carrier.HoldCarried();
        }
    }
}
