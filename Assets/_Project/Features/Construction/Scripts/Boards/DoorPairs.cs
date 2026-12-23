using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>
    /// 양문 짝짓기(12-23 사용자, 마인크래프트처럼). 같은 선·같은 높이로 나란히 붙은 문 둘을 한 쌍으로 보고, 경첩을 서로 바깥쪽에 둔다.
    /// 놓인 자리에서만 나오므로 먼저 놓은 문도 짝이 생기면 저절로 뒤집히고, 모든 PC가 같은 결과를 낸다(따로 보내지 않음).
    /// 물리를 쓰지 않는 계산만 둔다.
    /// </summary>
    internal static class DoorPairs
    {
        private const float Near = .06f;

        /// <summary>문마다 짝이 있는 쪽: 0 짝 없음, +1·-1 문이 이어지는 축(x 또는 z)의 +·- 쪽. 셋 이상이면 - 쪽 끝부터 둘씩 묶는다. partners는 짝의 번호(없으면 -1).</summary>
        public static void Collect(List<BoardSlots.Piece> doors, List<int> sides, List<int> partners)
        {
            sides.Clear();
            partners.Clear();
            for (int i = 0; i < doors.Count; i++)
            {
                sides.Add(0);
                partners.Add(-1);
            }
            for (int i = 0; i < doors.Count; i++)
            {
                if (Beside(doors, i, -1) >= 0) continue;
                for (int door = i; door >= 0;)
                {
                    int next = Beside(doors, door, 1);
                    if (next < 0) break;
                    sides[door] = 1;
                    sides[next] = -1;
                    partners[door] = next;
                    partners[next] = door;
                    door = Beside(doors, next, 1);
                }
            }
        }

        private static int Beside(List<BoardSlots.Piece> doors, int door, int side)
        {
            var d = doors[door];
            var at = d.Center + BoardSlots.Line(d.AlongX) * (side * PlacedBoard.Width);
            for (int i = 0; i < doors.Count; i++)
                if (i != door && doors[i].AlongX == d.AlongX && (doors[i].Center - at).sqrMagnitude < Near * Near) return i;
            return -1;
        }
    }
}
