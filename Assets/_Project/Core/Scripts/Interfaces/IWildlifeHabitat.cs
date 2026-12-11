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

        /// <summary>
        /// 섬 생성이 정한 멧돼지·늑대 서식지(L02). 늑대는 늑대 서식지에서만, 멧돼지는 서식지에 무리가 상주합니다.
        /// 비어 있으면 사냥 쪽이 예전처럼 서식지 점에서 영역을 고릅니다.
        /// </summary>
        IReadOnlyList<WildlifeZone> Zones { get; }
    }
}
