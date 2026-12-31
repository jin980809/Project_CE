using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>옮기는 요리의 부탁을 방장에게 보내는 쪽(로컬 멀티의 LocalDishSync). 없으면(혼자) 바로 적용한다.</summary>
    public interface IFieldDishNet
    {
        void RequestLift(long dish);

        /// <summary>모닥불 옆 side 자리의 요리를 들겠다고 한다.</summary>
        void RequestLift(ProcessStation station, int side);

        /// <summary>deckId가 0이 아니면 ground·yaw는 그 뗏목 기준이다.</summary>
        void RequestPutDown(long dish, Vector3 ground, float yaw, long deckId);

        void RequestBowl(long dish);
    }
}
