using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 섬 땅을 파고 쌓는 곳(섬 생성 WorldGen이 구현). 삽·흙(인벤토리)·동기화(LocalMulti)·방장 판정(HostAuthority)이
    /// 지형 구현을 몰라도 되도록 Core에 둡니다. 보통은 직접 부르지 않고 <see cref="TerrainDig"/>를 거칩니다.
    /// 바꾼 자리는 평면 위치(x, z)로 다룹니다. 결과(높이)가 그때 땅에 따라 달라지므로 자리를 순서대로 적어 두고 같은 순서로 다시 바꿉니다.
    /// </summary>
    public interface ITerrainDigger
    {
        /// <summary>섬이 다 만들어져 바로 팔 수 있으면 true. 아니면 판 것은 줄 세워 두었다가 섬이 생기면 판다.</summary>
        bool Ready { get; }

        /// <summary>center(x, z)를 지금 팔 수 있는지(물가·깊이·건물 등). 못 파면 reason에 화면 안내.</summary>
        bool CanDig(Vector3 center, out string reason);

        /// <summary>center(x, z)에 지금 흙을 쌓을 수 있는지(물가·높이·건물 등). 못 쌓으면 reason에 화면 안내.</summary>
        bool CanFill(Vector3 center, out string reason);

        /// <summary>판정 없이 파거나 쌓는다(방장이 허락한 것·저장본을 되살릴 때). 모든 PC가 같은 순서로 부르면 같은 땅이 된다.</summary>
        void Dig(DigSpot spot);

        /// <summary>지금까지 파거나 쌓은 자리를 순서대로. 저장·늦게 들어온 사람에게 보낼 때 쓴다.</summary>
        IReadOnlyList<DigSpot> Digs { get; }

        /// <summary>바꾼 땅을 모두 되돌리고 digs를 순서대로 다시 한다(저장본 되살리기·늦게 들어왔을 때).</summary>
        void ReplaceAll(IReadOnlyList<DigSpot> digs);

        /// <summary>지금 땅 높이(월드 y). 섬이 아직 없으면 음의 무한대.</summary>
        float SurfaceAt(Vector3 position);

        /// <summary>at이 밭을 갈 수 있는 땅(흙·풀밭)인지(12-29). 모래·바위·물가면 false와 화면 안내.</summary>
        bool CanFarm(Vector3 at, out string reason)
        {
            reason = null;
            return true;
        }

        /// <summary>at 둘레 half(m) 안의 풀을 없앤다. 밭 위로 풀이 솟아 보이지 않게(12-29).</summary>
        void TrimGrass(Vector3 at, float half)
        {
        }

        /// <summary>TrimGrass로 없앤 풀을 되돌린다. 옆 밭이 아직 덮고 있거나 그사이 삽으로 판 자리는 그대로 둔다.</summary>
        void RestoreGrass(Vector3 at, float half)
        {
        }
    }
}
