using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>재료 수급(나무 베기·줍기) 동작을 하는 캐릭터.</summary>
    public interface IGatherWorker
    {
        Transform WorkerTransform { get; }
        bool IsBusy { get; }
        void BeginChop(Vector3 lookAt);
        void StopChop();

        /// <summary>
        /// 도끼질 동작에서 날이 줄기·바위에 닿은 횟수(12-15). 늘어날 때마다 한 번 찍은 것으로 친다.
        /// 동작으로 셀 수 없는 작업자는 -1을 돌려주고, 그러면 채집 쪽이 일정한 간격으로 대신 센다.
        /// </summary>
        int ChopStrikes => -1;

        /// <summary>줍기 동작을 재생하고 동작 길이(초)를 돌려줍니다.</summary>
        float PlayPickup(Vector3 lookAt);

        /// <summary>삽질 동작을 시작합니다(lookAt = 파는 땅). 따로 구현하지 않으면 벌목 동작으로 대신합니다.</summary>
        void BeginDig(Vector3 lookAt) => BeginChop(lookAt);

        void StopDig() => StopChop();
    }
}
