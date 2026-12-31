using UnityEngine;

namespace ProjectCE.Core
{
    public interface IConstructionWorker
    {
        Transform WorkerTransform { get; }

        /// <summary>나무 베기·줍기 등 다른 동작 중이면 true. 그동안은 건설을 시작하지 않습니다.</summary>
        bool IsBusy { get; }

        /// <summary>스태미나가 바닥나 힘쓰는 일을 할 수 없는지(12-31). 하던 일은 멈추고, 다시 찰 때까지 시작하지 않는다.</summary>
        bool Tired => false;
        void BeginConstruction(Vector3 lookAt);
        void StopConstruction();
    }
}
