using UnityEngine;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 멀티에서 연료통 부탁을 방장에게 보내는 곳(LocalMulti가 구현). 없으면(혼자 플레이) 바로 적용한다.
    /// 방장이 판정한 결과는 <see cref="EscapeFuel"/>의 Apply 메서드로 모든 PC에 적용된다.
    /// </summary>
    public interface IEscapeFuelNet
    {
        /// <summary>이 PC가 방장인지. 떠나기는 방장만 고른다.</summary>
        bool IsHost { get; }

        void RequestPickUp(int index);

        /// <summary>ground는 통 바닥이 닿을 땅 위 점, yaw는 통이 볼 방향(도). deckId가 0이 아니면 둘 다 그 뗏목 기준.</summary>
        void RequestPutDown(int index, Vector3 ground, float yaw, long deckId);

        void RequestPour(int index);

        /// <summary>방장: 떠나기 결과를 참가자 모두에게 알린다(방장 자신은 EscapeFuel이 바로 적용).</summary>
        void BroadcastDepart(bool success);

        /// <summary>탈출 성공 뒤 방에서 나온다. 방장이면 모두 내보내고 방을 닫는다.</summary>
        void LeaveToLobby();
    }
}
