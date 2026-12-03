using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 건설 모드의 철거(X)로 치울 수 있는, 건설 기능 밖에서 만든 시설(예: 작업대).
    /// 건설 쪽은 커서가 가리키는 충돌체에서 이 인터페이스를 찾아 강조하고, 좌클릭하면 Demolish를 부른다.
    /// </summary>
    public interface IDemolishable
    {
        string DisplayName { get; }
        Vector3 Position { get; }

        /// <summary>철거하려면 이 거리(m, 시설 가장자리에서) 안에 있어야 한다.</summary>
        float DistanceTo(Vector3 position);

        void SetHighlight(bool highlighted);

        /// <summary>시설을 없애고 돌려줄 재료를 돌려준다. 재료를 가방에 넣는 것은 부른 쪽이 한다.</summary>
        IReadOnlyList<ResourceCost> Demolish();
    }
}
