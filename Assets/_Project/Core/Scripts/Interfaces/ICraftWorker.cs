using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>제작 동작을 하는 캐릭터. 제작은 시작하면 끝까지 해야 하므로(기획서 5-8) 그동안 움직이지 못하게 합니다.</summary>
    public interface ICraftWorker
    {
        /// <summary>다른 일(건설·채집·줍기·조준 등)을 하고 있어 제작을 시작할 수 없음.</summary>
        bool IsBusy { get; }

        /// <summary>쓰러지거나 죽어서 하던 제작을 이어 갈 수 없음.</summary>
        bool IsDown { get; }

        /// <summary>atBench: 작업대에서 만드는 제작이면 true(서서 망치질), 맨손 제작·시설 설치는 false(바닥에서).</summary>
        void BeginCraft(Vector3 lookAt, bool atBench = false);
        void EndCraft();
    }
}
