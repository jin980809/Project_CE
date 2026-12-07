using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 동물이 나타날 수 있는 자리 목록. 섬 생성(WorldGen)이 시드마다 계산하고, 사냥(Hunting)이 플레이어 근처의 자리를 골라 동물을 내보냅니다.
    /// 두 기능이 서로를 직접 참조하지 않도록 Core에 둡니다.
    /// </summary>
    public interface IWildlifeHabitat
    {
        /// <summary>섬이 만들어져 자리 목록을 읽을 수 있으면 true.</summary>
        bool HabitatReady { get; }

        /// <summary>월드 좌표의 지면 위 점. 숲 안쪽에 많고 해안 근처에는 거의 없습니다.</summary>
        IReadOnlyList<Vector3> HabitatPoints { get; }
    }
}
