using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 목책·벽·문으로 빈틈없이 둘러싸인 우리를 찾는 부분(12-29). 울타리 부품은 자유롭게 놓이므로 이어진 목록으로는 알 수 없어,
    // 자리에서 시작해 막히지 않은 쪽으로 땅을 칸칸이 넓혀 본다. 멀리까지 새어 나가면 트인 곳, 다 막히면 우리다.
    public sealed partial class IslandField
    {
        // 칸 크기(m), 우리로 치는 가장 먼 거리(m, 시작 자리에서)와 칸 수, 한 칸 사이에 넘을 수 없는 높이차(m).
        const float PenCell = .5f, PenReach = 15f, PenRise = 1f;
        const int PenCells = 900;
        // 한 번 찾은 결과를 다시 쓰는 시간(초). 목책을 짓거나 부순 것은 이만큼 늦게 알아챈다.
        const float PenFresh = 5f;

        static readonly Vector2Int[] PenSides = { Vector2Int.right, Vector2Int.up, Vector2Int.left, Vector2Int.down };

        /// <summary>한 번 살펴본 결과. 막힌 우리면 안쪽 칸마다 땅 높이를 가진다.</summary>
        sealed class Pen
        {
            public readonly Dictionary<Vector2Int, float> Cells = new Dictionary<Vector2Int, float>();
            public Vector3 From;
            public bool Closed;
            public float Checked;

            public bool Contains(Vector3 at) => Cells.Count > 0 && NearCell(at, cell => Cells.TryGetValue(cell, out float y) ? y : (float?)null, out _);
        }

        readonly List<Pen> pens = new List<Pen>();
        readonly List<Vector2Int> penEdge = new List<Vector2Int>();

        static Vector2Int CellOf(Vector3 at) => new Vector2Int(Mathf.RoundToInt(at.x / PenCell), Mathf.RoundToInt(at.z / PenCell));

        static Vector3 CellPoint(Vector2Int cell, float y) => new Vector3(cell.x * PenCell, y, cell.y * PenCell);

        // at이 든 칸, 또는 목책에 바싹 붙어 칸 가운데가 목책 너머면 목책 이쪽의 이웃 칸.
        static bool NearCell(Vector3 at, System.Func<Vector2Int, float?> height, out Vector2Int found)
        {
            var middle = CellOf(at);
            for (int ring = 0; ring <= 1; ring++)
                for (int x = -ring; x <= ring; x++)
                    for (int z = -ring; z <= ring; z++)
                    {
                        if (ring == 1 && x == 0 && z == 0) continue;
                        found = middle + new Vector2Int(x, z);
                        if (height(found) is float y && Mathf.Abs(y - at.y) < PenRise * 1.5f && !Barred(at, CellPoint(found, y))) return true;
                    }
            found = middle;
            return false;
        }

        /// <summary>at이 빈틈없이 막힌 우리 안이면 그 우리, 아니면 null. fresh: 저장한 결과를 쓰지 않고 지금 다시 본다.</summary>
        Pen ClosedPenAt(Vector3 at, bool fresh = false)
        {
            for (int i = pens.Count - 1; i >= 0; i--)
            {
                var pen = pens[i];
                if (Time.time - pen.Checked > PenFresh) pens.RemoveAt(i);
                else if (fresh) continue;
                else if (pen.Closed && pen.Contains(at)) return pen;
                else if (!pen.Closed && FlatGap(pen.From, at) < .25f) return null;
            }
            var found = FloodPen(at);
            if (fresh) pens.Clear();
            pens.Add(found);
            return found.Closed ? found : null;
        }

        Pen FloodPen(Vector3 at)
        {
            var pen = new Pen { From = at, Checked = Time.time };
            float? Ground(Vector2Int cell) => FootAt(CellPoint(cell, at.y), at.y, out var point) ? point.y : (float?)null;
            if (!NearCell(at, Ground, out var start)) return pen;
            pen.Cells[start] = Ground(start).Value;
            penEdge.Clear();
            penEdge.Add(start);
            while (penEdge.Count > 0)
            {
                // 가장 먼 칸부터 넓힌다. 트인 곳이면 몇십 칸 만에 새어 나가 금방 끝난다.
                int pick = 0;
                for (int i = 1; i < penEdge.Count; i++)
                    if ((penEdge[i] - start).sqrMagnitude > (penEdge[pick] - start).sqrMagnitude) pick = i;
                var cell = penEdge[pick];
                penEdge[pick] = penEdge[penEdge.Count - 1];
                penEdge.RemoveAt(penEdge.Count - 1);
                var here = CellPoint(cell, pen.Cells[cell]);
                foreach (var side in PenSides)
                {
                    var next = cell + side;
                    if (pen.Cells.ContainsKey(next)) continue;
                    var to = CellPoint(next, here.y);
                    // 물이거나 절벽이면 울타리가 없어도 막힌 것으로 본다.
                    if (!FootAt(to, here.y, out var ground) || Mathf.Abs(ground.y - here.y) > PenRise || Barred(here, ground)) continue;
                    pen.Cells[next] = ground.y;
                    penEdge.Add(next);
                    if ((next - start).sqrMagnitude * PenCell * PenCell <= PenReach * PenReach && pen.Cells.Count <= PenCells) continue;
                    pen.Cells.Clear();
                    return pen;
                }
            }
            pen.Closed = true;
            return pen;
        }
    }
}
