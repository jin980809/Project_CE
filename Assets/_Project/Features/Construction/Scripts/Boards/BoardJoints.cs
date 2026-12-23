using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>
    /// 이음부 마감 자리 계산(12-23 사용자). 벽은 바닥 바로 바깥 통나무 칸 줄에 서므로(BoardSlots), 바닥 두께만큼의 줄과 벽끼리 만나는 모서리 칸이 빈다.
    /// 그 빈 칸을 채울 통나무를 부품 배치만 보고 뽑는다. 이미 부품이 있는 칸에는 넣지 않아 겹치지 않는다.
    /// - 가로: 위에 서거나 아래에서 받치는 벽이 있는 바닥 옆 줄(1칸 단위로 본다)과 그 모서리.
    /// - 세로: 직각인 두 벽이 모서리 칸을 사이에 두고 만나는 곳.
    /// 부품 배치에서만 나오므로 모든 PC가 같은 결과를 내고 따로 보내지 않는다. 물리를 쓰지 않는 계산만 둔다.
    /// </summary>
    internal static class BoardJoints
    {
        private const float T = PlacedBoard.Thickness;
        private const float Near = .06f;
        private const float Unit = 1f / 3f;
        private const float Beside = BoardSlots.Beside;

        /// <summary>마감 통나무 하나. Owner는 붙어 다닐 부품의 번호, From·To는 가운데 선의 두 끝.</summary>
        public struct Joint
        {
            public int Owner;
            public Vector3 From, To;
        }

        public static void Collect(List<BoardSlots.Piece> pieces, List<Joint> joints)
        {
            joints.Clear();
            var cells = new Dictionary<Vector2Int, List<int>>();
            for (int i = 0; i < pieces.Count; i++)
            {
                var key = CellOf(pieces[i].Center);
                if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<int>();
                list.Add(i);
            }
            var near = new List<int>();
            // 마감이 채운 칸. 한 칸에는 하나만 넣는다(좁은 틈을 사이에 둔 두 바닥이 같은 칸을 채우려 하기도 한다).
            var used = new HashSet<Vector3Int>();
            for (int i = 0; i < pieces.Count; i++)
            {
                if (pieces[i].Upright) continue;
                Gather(cells, pieces[i].Center, near);
                Edges(pieces, near, i, used, joints);
            }
            FillCorners(pieces, cells, near, used, joints);
            for (int i = 0; i < pieces.Count; i++)
            {
                if (!pieces[i].Upright || !pieces[i].AlongX) continue;
                Gather(cells, pieces[i].Center, near);
                Corners(pieces, near, i, used, joints);
            }
        }

        private static void Gather(Dictionary<Vector2Int, List<int>> cells, Vector3 around, List<int> near)
        {
            near.Clear();
            var c = CellOf(around);
            for (int x = -2; x <= 2; x++)
                for (int z = -2; z <= 2; z++)
                    if (cells.TryGetValue(new Vector2Int(c.x + x, c.y + z), out var list)) near.AddRange(list);
        }

        private static Vector2Int CellOf(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z));

        private static void Edges(List<BoardSlots.Piece> pieces, List<int> near, int floor, HashSet<Vector3Int> used, List<Joint> joints)
        {
            var f = pieces[floor];
            for (int s = 0; s < 4; s++)
            {
                bool alongX = s >= 2;
                var line = BoardSlots.Line(alongX);
                var row = f.Center + BoardSlots.Normal(alongX) * ((s & 1) == 0 ? Beside : -Beside);
                int from = 0, count = 0;
                for (int k = 0; k < 4; k++)
                {
                    var cell = row + line * ((k - 1) * Unit);
                    if (k < 3 && Trimmed(pieces, near, f, cell, alongX) && used.Add(KeyOf(cell)))
                    {
                        if (count++ == 0) from = k;
                        continue;
                    }
                    if (count > 0) joints.Add(new Joint { Owner = floor, From = row + line * (from * Unit - .5f), To = row + line * ((from + count) * Unit - .5f) });
                    count = 0;
                }
            }
        }

        // 바닥 옆 1칸을 채울지: 비어 있고, 바로 위나 밑에 그 줄을 따라 선 벽이 있을 때.
        private static bool Trimmed(List<BoardSlots.Piece> pieces, List<int> near, in BoardSlots.Piece floor, Vector3 cell, bool alongX)
        {
            if (Filled(pieces, near, cell)) return false;
            foreach (int i in near)
            {
                var o = pieces[i];
                if (!o.Upright || o.AlongX != alongX || Across(o, cell) > Near || Along(o, cell) > .5f) continue;
                if (Mathf.Abs(o.Bottom - floor.Top) < Near || Mathf.Abs(o.Top - floor.Bottom) < Near) return true;
            }
            return false;
        }

        // x로 이어지는 벽 끝 너머 1칸이 비었고, z로 이어지는 벽이 그 칸에서 시작되면 두 벽 높이가 겹치는 만큼 기둥을 세운다.
        private static void Corners(List<BoardSlots.Piece> pieces, List<int> near, int wall, HashSet<Vector3Int> used, List<Joint> joints)
        {
            var w = pieces[wall];
            for (int s = -1; s <= 1; s += 2)
            {
                var corner = w.Center + Vector3.right * (s * Beside);
                foreach (int i in near)
                {
                    var o = pieces[i];
                    if (!o.Upright || o.AlongX || Mathf.Abs(o.Center.x - corner.x) > Near || Mathf.Abs(Mathf.Abs(o.Center.z - corner.z) - Beside) > Near) continue;
                    float bottom = Mathf.Max(w.Bottom, o.Bottom), top = Mathf.Min(w.Top, o.Top);
                    if (top - bottom < Near || !Free(pieces, near, used, corner, bottom, top)) continue;
                    joints.Add(new Joint { Owner = wall, From = new Vector3(corner.x, bottom, corner.z), To = new Vector3(corner.x, top, corner.z) });
                }
            }
        }

        // 모서리 칸의 이 높이 구간이 통째로 비었으면 채운 것으로 적고 true.
        private static bool Free(List<BoardSlots.Piece> pieces, List<int> near, HashSet<Vector3Int> used, Vector3 corner, float bottom, float top)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt((top - bottom) / Unit));
            float step = (top - bottom) / count;
            for (int pass = 0; pass < 2; pass++)
                for (int k = 0; k < count; k++)
                {
                    var cell = new Vector3(corner.x, bottom + step * (k + .5f), corner.z);
                    if (pass == 1) used.Add(KeyOf(cell));
                    else if (used.Contains(KeyOf(cell)) || Filled(pieces, near, cell)) return false;
                }
            return true;
        }

        // 이 칸(가운데 점)을 이미 차지한 부품이 있는지.
        private static bool Filled(List<BoardSlots.Piece> pieces, List<int> near, Vector3 cell)
        {
            foreach (int i in near)
            {
                var o = pieces[i];
                if (Mathf.Abs(cell.y - o.Center.y) > o.Height * .5f - .01f) continue;
                if (o.Upright ? Across(o, cell) < T * .5f && Along(o, cell) < .5f : Mathf.Abs(cell.x - o.Center.x) < .5f && Mathf.Abs(cell.z - o.Center.z) < .5f) return true;
            }
            return false;
        }

        private static float Across(in BoardSlots.Piece wall, Vector3 at) => Mathf.Abs(wall.AlongX ? at.z - wall.Center.z : at.x - wall.Center.x);

        private static float Along(in BoardSlots.Piece wall, Vector3 at) => Mathf.Abs(wall.AlongX ? at.x - wall.Center.x : at.z - wall.Center.z);

        // 직각인 두 가로 통나무 사이에 빈 모서리 칸은 x로 누운 쪽을 1칸 늘려 채운다(둘 다 늘리면 겹친다).
        private static void FillCorners(List<BoardSlots.Piece> pieces, Dictionary<Vector2Int, List<int>> cells, List<int> near, HashSet<Vector3Int> used, List<Joint> joints)
        {
            var ends = new HashSet<Vector3Int>();
            foreach (var j in joints)
            {
                if (Kind(j) != 2) continue;
                ends.Add(KeyOf(Next(j.To, j.From)));
                ends.Add(KeyOf(Next(j.From, j.To)));
            }
            for (int i = 0; i < joints.Count; i++)
            {
                var j = joints[i];
                if (Kind(j) != 1) continue;
                Vector3 before = Next(j.To, j.From), after = Next(j.From, j.To), step = (j.To - j.From).normalized * Unit;
                Gather(cells, pieces[j.Owner].Center, near);
                if (ends.Contains(KeyOf(before)) && !Filled(pieces, near, before) && used.Add(KeyOf(before))) j.From -= step;
                if (ends.Contains(KeyOf(after)) && !Filled(pieces, near, after) && used.Add(KeyOf(after))) j.To += step;
                joints[i] = j;
            }
        }

        // from에서 to로 가는 통나무가 끝난 다음 칸의 가운데.
        private static Vector3 Next(Vector3 from, Vector3 to) => to + (to - from).normalized * (Unit * .5f);

        // 1 = x로 누움, 2 = z로 누움, 0 = 세로.
        private static int Kind(in Joint j)
        {
            var d = j.To - j.From;
            return Mathf.Abs(d.y) > .01f ? 0 : Mathf.Abs(d.x) > Mathf.Abs(d.z) ? 1 : 2;
        }

        // 자리는 1/6m 배수라 그 단위로 나누면 같은 점만 한 칸에 모인다.
        private static Vector3Int KeyOf(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 6f), Mathf.RoundToInt(p.y * 6f), Mathf.RoundToInt(p.z * 6f));
    }
}
