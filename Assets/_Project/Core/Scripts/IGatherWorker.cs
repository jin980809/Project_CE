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

        /// <summary>줍기 동작을 재생하고 동작 길이(초)를 돌려줍니다.</summary>
        float PlayPickup(Vector3 lookAt);
    }
}
