using UnityEngine;

namespace ProjectCE.Core
{
    public interface IConstructionWorker
    {
        Transform WorkerTransform { get; }

        /// <summary>나무 베기·줍기 등 다른 동작 중이면 true. 그동안은 건설을 시작하지 않습니다.</summary>
        bool IsBusy { get; }
        void BeginConstruction(Vector3 lookAt);
        void StopConstruction();
    }
}
