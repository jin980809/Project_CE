using UnityEngine;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 멀티에서 연료통 부탁을 방장에게 보내는 곳(LocalMulti가 구현). 없으면(혼자 플레이) 바로 적용한다.
    /// 방장이 판정한 결과는 <see cref="EscapeFuel"/>의 Apply 메서드로 모든 PC에 적용된다.
    /// </summary>
    public interface IEscapeFuelNet
    {
        void RequestPickUp(int index);

        /// <summary>ground는 통 바닥이 닿을 땅 위 점, yaw는 통이 볼 방향(도).</summary>
        void RequestPutDown(int index, Vector3 ground, float yaw);

        void RequestPour(int index);
    }
}
