using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 섬 땅을 파는 곳(섬 생성 WorldGen이 구현). 삽(인벤토리)·동기화(LocalMulti)·방장 판정(HostAuthority)이
    /// 지형 구현을 몰라도 되도록 Core에 둡니다. 보통은 직접 부르지 않고 <see cref="TerrainDig"/>를 거칩니다.
    /// 판 자리는 평면 위치(x, z)로 다룹니다. 판 결과(높이)가 그때 땅에 따라 달라지므로 판 자리를 순서대로 적어 두고 같은 순서로 다시 팝니다.
    /// </summary>
    public interface ITerrainDigger
    {
        /// <summary>섬이 다 만들어져 바로 팔 수 있으면 true. 아니면 판 것은 줄 세워 두었다가 섬이 생기면 판다.</summary>
        bool Ready { get; }

        /// <summary>center(x, z)를 지금 팔 수 있는지(물가·깊이·건물 등). 못 파면 reason에 화면 안내.</summary>
        bool CanDig(Vector3 center, out string reason);

        /// <summary>판정 없이 판다(방장이 허락한 것·저장본을 되살릴 때). 모든 PC가 같은 순서로 부르면 같은 땅이 된다.</summary>
        void Dig(Vector2 center);

        /// <summary>지금까지 판 자리(x, z)를 순서대로. 저장·늦게 들어온 사람에게 보낼 때 쓴다.</summary>
        IReadOnlyList<Vector2> Digs { get; }

        /// <summary>판 땅을 모두 되돌리고 digs를 순서대로 다시 판다(저장본 되살리기·늦게 들어왔을 때).</summary>
        void ReplaceAll(IReadOnlyList<Vector2> digs);
    }
}
