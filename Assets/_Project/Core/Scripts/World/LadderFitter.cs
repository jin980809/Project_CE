using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 사다리를 벽에 딱 맞추는 계산. 꼭대기를 벽 가장자리에 걸치고, 기울기대로 내려가 땅에 발을 놓고, 벽에 닿을 때까지 밀어 붙인다.
    /// 윗부분이 벽에서 뜨거나, 기둥이 바위에 걸리거나, 올라설 곳이 없으면 놓지 않는다.
    /// 섬이 미리 정하는 자리(WorldGen)와 사람이 벽 앞에서 놓는 자리(Hunting)가 같은 모양이 되도록 Core에서 같이 쓴다.
    /// </summary>
    public static class LadderFitter
    {
        public struct Fit
        {
            public LadderAnchor Anchor;
            /// <summary>윗부분(위 60%)과 벽 사이 평균 틈(m).</summary>
            public float UpperGap;
            /// <summary>땅(지형)에서 바로 오르는지. 아니면 바위 턱에서 이어 오른다.</summary>
            public bool FromGround;
        }

        /// <summary>벽 앞에서 찾을 때 좌우로 옮겨 보는 거리(m). 정면부터 차례로 TryFindAt에 넣는다.</summary>
        public static readonly IReadOnlyList<float> Sides = new[] { 0f, .7f, -.7f, 1.4f, -1.4f, 2.1f, -2.1f };

        /// <summary>사람 발에서 사다리 발까지 허용하는 거리(m, 평면).</summary>
        public const float Reach = 3f;

        private const int Mask = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);
        // 걸친 곳 바로 아래 벽을 건너뛰고 재기 시작하는 거리, 기둥 좌우 간격의 절반(m).
        private const float LadderProbeStart = .25f, LadderRailHalfGap = .22f;
        // 벽에 붙였을 때 남기는 틈, 꼭대기와 벽 사이로 봐주는 틈, 윗부분 틈의 평균 한도(m). 넘으면 사다리가 공중에 떠 보인다(12-14 사용자).
        private const float LadderContact = .1f, LadderTopGap = .35f, LadderUpperGap = .55f;
        private const float LadderGapStep = .3f, LadderGapReach = 3f;
        // 바위 속인지 볼 때 위로 살피는 높이(m). 가장 높은 돌산 기둥보다 높다.
        private const float LadderSkyHeight = 80f;
        // 올라설 자리를 찾는 거리(사다리에서 벽 안쪽으로, 그리고 좌우로, m). 가까운 곳부터 본다.
        private static readonly float[] LandingBacks = { .6f, .9f, 1.2f, 1.6f, 2.1f, 2.6f };
        private static readonly float[] LandingSides = { 0f, .5f, -.5f };
        // 벽 앞에서 찾을 때: 벽을 재는 높이, 벽 방향에서 돌려 보는 각도, 벽 안쪽으로 윗면을 찾는 거리, 시도하는 기울기.
        private static readonly float[] WallHeights = { .5f, 1f, 1.6f, 2.2f };
        private static readonly float[] WallTurns = { 0f, 25f, -25f };
        private static readonly float[] TopBacks = { .35f, .9f, 1.6f, 2.4f, 3.3f };
        private static readonly float[] Leans = { 3f, 7f, 11f, 15f, 19f, 23f, 27f };
        private const float WallReach = 2.8f, MinWallRise = 1.5f;
        // 위에서 내려 놓을 때 가장자리가 발에서 이만큼(m, 평면) 안이어야 한다. 사다리 발이 Reach(3m) 안에 오게 한다.
        private const float TopEdgeReach = 2f;
        private const int MaxEdges = 12;
        // 사람 쪽으로 걸어 나올 때 한 걸음(.2m)에 이만큼(m) 낮아지면 가장자리로 본다. 바위 끝은 둥글어서 뚝 끊기지 않는다.
        private const float EdgeDrop = .35f;

        private struct Edge
        {
            public Vector3 Point, Front;
            public int Turn;
        }

        private static readonly List<Edge> Edges = new List<Edge>();
        // 나무에는 사다리를 놓지 않는다(12-14 사용자). 무엇이 나무인지는 섬 생성이 알려 준다.
        private static readonly HashSet<Collider> Trees = new HashSet<Collider>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Trees.Clear();

        /// <summary>사다리를 걸치거나 올라설 수 없는 나무 콜라이더. 섬을 만들 때마다 통째로 바꾼다.</summary>
        public static void SetTrees(IEnumerable<Collider> trees)
        {
            Trees.Clear();
            Trees.UnionWith(trees);
        }

        /// <summary>
        /// feet에 서서 look(수평)을 보는 사람 앞 벽에 놓을 자리를 찾는다. 오를 수 있는 가장 높은 가장자리부터 맞춰 본다.
        /// side는 사람에서 옆으로 옮긴 거리(Sides). 레이를 많이 쏘므로 한 프레임에 하나씩만 부른다.
        /// </summary>
        public static bool TryFindAt(Vector3 feet, Vector3 look, float side, out LadderAnchor spot)
        {
            spot = default;
            var across = Vector3.Cross(Vector3.up, look);
            var origin = feet + across * side;
            // 벽까지의 거리와 벽이 보는 방향. 바위 면이 울퉁불퉁해 여러 곳의 평균을 쓴다.
            var normals = Vector3.zero;
            float wall = float.MaxValue;
            foreach (float height in WallHeights)
                for (int s = -1; s <= 1; s += 2)
                {
                    var from = origin + Vector3.up * height + across * (s * .3f);
                    if (!Physics.Raycast(from, look, out var hit, WallReach, Mask, QueryTriggerInteraction.Ignore) || Mathf.Abs(hit.normal.y) > .75f
                        || Trees.Contains(hit.collider)) continue;
                    var n = new Vector3(hit.normal.x, 0f, hit.normal.z).normalized;
                    if (Vector3.Dot(n, look) > -.2f) continue;
                    normals += n;
                    wall = Mathf.Min(wall, hit.distance);
                }
            if (wall > WallReach) return false;
            var facing = normals.sqrMagnitude > 1e-4f ? normals.normalized : -look;
            FindEdges(feet, look, origin + look * wall, facing);
            // 높은 가장자리부터. 높이가 비슷하면 벽을 똑바로 보는 쪽.
            Edges.Sort((a, b) => Rank(b).CompareTo(Rank(a)));
            for (int i = 0; i < Edges.Count && i < MaxEdges; i++)
            {
                float best = float.MaxValue;
                foreach (float lean in Leans)
                {
                    if (!TryFit(Edges[i].Point + Edges[i].Front * .4f, Edges[i].Front, lean, MinWallRise, out var fit, feet) || fit.UpperGap >= best) continue;
                    best = fit.UpperGap;
                    spot = fit.Anchor;
                }
                if (best < float.MaxValue) return true;
            }
            return false;
        }

        /// <summary>
        /// feet에 서서 look(수평)으로 절벽 아래를 내려다보는 사람 앞 가장자리에 사다리를 걸쳐 아래로 내려 놓을 자리를 찾는다(12-16 사용자).
        /// 위에 올라선 뒤 내려갈 길을 만들 때 쓴다. 가장자리에서 아래로 맞추는 방법은 벽 앞에서 놓을 때(TryFindAt)와 같다.
        /// side는 사람에서 옆으로 옮긴 거리(Sides).
        /// </summary>
        public static bool TryFindFromTop(Vector3 feet, Vector3 look, float side, out LadderAnchor spot)
        {
            spot = default;
            var origin = feet + Vector3.Cross(Vector3.up, look) * side;
            // 서 있는(옆으로 옮긴) 자리의 땅에서 바라보는 쪽으로 걸어 나가 끊기는 곳.
            if (!Physics.Raycast(origin + Vector3.up * .8f, Vector3.down, out var ground, 1.6f, Mask, QueryTriggerInteraction.Ignore)
                || ground.normal.y < .65f || Trees.Contains(ground.collider)) return false;
            if (!WalkToEdge(ground.point, look, out var edge)) return false;
            var gap = edge - feet;
            if (gap.x * gap.x + gap.z * gap.z > TopEdgeReach * TopEdgeReach) return false;
            float best = float.MaxValue;
            foreach (float lean in Leans)
            {
                if (!TryFit(edge + look * .4f, look, lean, MinWallRise, out var fit) || fit.UpperGap >= best) continue;
                best = fit.UpperGap;
                spot = fit.Anchor;
            }
            return best < float.MaxValue;
        }

        private static float Rank(in Edge edge) => Mathf.Round(edge.Point.y / .4f) * .4f - (edge.Turn == 0 ? 0f : .05f);

        // 벽 위쪽 면들을 위에서 내려다보며 찾고, 사람 쪽으로 걸어 나와 끊기는 가장자리를 모은다.
        private static void FindEdges(Vector3 feet, Vector3 look, Vector3 wall, Vector3 facing)
        {
            Edges.Clear();
            for (int turn = 0; turn < WallTurns.Length; turn++)
            {
                var front = Quaternion.Euler(0f, WallTurns[turn], 0f) * facing;
                if (Vector3.Dot(front, look) > -.35f) continue;
                foreach (float back in TopBacks)
                {
                    var from = wall - front * back;
                    from.y = feet.y + LadderAnchor.MaxRise + 1f;
                    // 바위가 겹쳐 있으면 윗면이 여러 층이다.
                    for (int layer = 0; layer < 4; layer++)
                    {
                        float depth = from.y - feet.y - 1f;
                        if (depth <= 0f || !Physics.Raycast(from, Vector3.down, out var hit, depth, Mask, QueryTriggerInteraction.Ignore)) break;
                        from.y = hit.point.y - .05f;
                        if (hit.normal.y < .65f || Trees.Contains(hit.collider)) continue;
                        if (WalkToEdge(hit.point, front, out var edge) && edge.y - feet.y >= LadderAnchor.MinRise && !Known(edge, turn))
                            Edges.Add(new Edge { Point = edge, Front = front, Turn = turn });
                    }
                }
            }
        }

        private static bool WalkToEdge(Vector3 from, Vector3 front, out Vector3 edge)
        {
            edge = from;
            for (int step = 1; step < 20; step++)
            {
                var at = from + front * (.2f * step);
                at.y = edge.y + .8f;
                if (!Physics.Raycast(at, Vector3.down, out var hit, 1.85f, Mask, QueryTriggerInteraction.Ignore)) return true;
                if (hit.point.y - edge.y > .6f) return false;
                if (edge.y - hit.point.y > EdgeDrop) return true;
                edge = hit.point;
            }
            return false;
        }

        private static bool Known(Vector3 edge, int turn)
        {
            foreach (var other in Edges)
                if (other.Turn == turn && (other.Point - edge).sqrMagnitude < .16f) return true;
            return false;
        }

        /// <summary>걸친 곳(top)에서 기울기대로 내려가 발 놓을 땅을 찾고, 벽에 닿게 밀어 붙인 뒤 올라설 수 있는지 봅니다. near를 주면 발이 그 근처여야 한다.</summary>
        public static bool TryFit(Vector3 top, Vector3 front, float lean, float minRise, out Fit fit, Vector3? near = null)
        {
            float a = lean * Mathf.Deg2Rad;
            var down = front * Mathf.Sin(a) + Vector3.down * Mathf.Cos(a);
            var right = Vector3.Cross(Vector3.up, front);
            fit = default;
            if (!StandLadder(top, down, right, minRise, out var foot, out _) || !Within(foot, near)) return false;
            MeasureGaps(top, foot, down, front, right, out float nearest, out _, out _);
            top -= front * (nearest - LadderContact);
            // 밀어 붙인 자리에서 다시 세워 본다.
            if (!StandLadder(top, down, right, minRise, out foot, out bool fromGround) || !Within(foot, near)) return false;
            MeasureGaps(top, foot, down, front, right, out _, out float topGap, out float upperGap);
            if (topGap > LadderTopGap || upperGap > LadderUpperGap) return false;
            // 바위 틈에 갇혀 사람이 다가갈 수 없는 자리.
            if (Physics.Raycast(foot + Vector3.up, front, 1.2f, Mask, QueryTriggerInteraction.Ignore)) return false;
            // 겹친 바위 속에 묻힌 자리. 메시 콜라이더는 안쪽에서 쏜 레이에 맞지 않아 위의 검사로는 걸러지지 않는다.
            if (InsideRock(foot + front * .6f) || InsideRock(top + front * .15f)) return false;
            if (!FindLanding(top, front, right, out var landing)) return false;
            fit = new Fit
            {
                Anchor = new LadderAnchor { Foot = foot, Top = top, Landing = landing, Front = front },
                UpperGap = upperGap,
                FromGround = fromGround,
            };
            return true;
        }

        private static bool Within(Vector3 foot, Vector3? near)
        {
            if (!near.HasValue) return true;
            var gap = foot - near.Value;
            return Mathf.Abs(gap.y) <= 1.5f && gap.x * gap.x + gap.z * gap.z <= Reach * Reach;
        }

        /// <summary>사다리 꼭대기 안쪽에서 사람이 설 만한 평평한 자리를 찾습니다. 나무나 다른 바위가 겹쳐 있으면 안 됩니다.</summary>
        private static bool FindLanding(Vector3 top, Vector3 front, Vector3 right, out Vector3 landing)
        {
            landing = top;
            foreach (float back in LandingBacks)
                foreach (float side in LandingSides)
                {
                    var from = top - front * back + right * side + Vector3.up * 1.5f;
                    if (!Physics.Raycast(from, Vector3.down, out var stand, 2.8f, Mask, QueryTriggerInteraction.Ignore)
                        || stand.normal.y < .65f || Trees.Contains(stand.collider) || Mathf.Abs(stand.point.y - top.y) > 1.2f) continue;
                    var at = stand.point;
                    if (!HasFloor(at, front) || !HasFloor(at, -front) || !HasFloor(at, right) || !HasFloor(at, -right)) continue;
                    if (Physics.CheckCapsule(at + Vector3.up * .5f, at + Vector3.up * 1.6f, .28f, Mask, QueryTriggerInteraction.Ignore) || InsideRock(at)) continue;
                    landing = at;
                    return true;
                }
            return false;
        }

        private static bool HasFloor(Vector3 at, Vector3 side) =>
            Physics.Raycast(at + side * .35f + Vector3.up, Vector3.down, out var floor, 1.6f, Mask, QueryTriggerInteraction.Ignore)
            && floor.normal.y >= .5f && Mathf.Abs(floor.point.y - at.y) <= .5f;

        /// <summary>
        /// 이 점이 바위 속인지. 머리 위의 윗면(위에서 쏴 맞는 면)과 아랫면(아래에서 쏴 맞는 면) 수를 비교한다.
        /// 튀어나온 바위 아래처럼 밖이면 둘이 같고, 속이면 윗면이 더 많다.
        /// </summary>
        private static bool InsideRock(Vector3 at)
        {
            at.y += .3f;
            return CountFaces(at + Vector3.up * LadderSkyHeight, Vector3.down) > CountFaces(at, Vector3.up);
        }

        private static int CountFaces(Vector3 from, Vector3 direction)
        {
            int count = 0;
            float left = LadderSkyHeight;
            while (count < 24 && left > 0f && Physics.Raycast(from, direction, out var hit, left, Mask, QueryTriggerInteraction.Ignore))
            {
                count++;
                // 맞은 면을 지나 그다음 면을 센다.
                from = hit.point + direction * .02f;
                left -= hit.distance + .02f;
            }
            return count;
        }

        /// <summary>top에서 down으로 내려가 발 놓을 땅을 찾고, 양쪽 기둥이 바위에 걸리지 않는지 봅니다.</summary>
        private static bool StandLadder(Vector3 top, Vector3 down, Vector3 right, float minRise, out Vector3 foot, out bool fromGround)
        {
            foot = top;
            fromGround = false;
            var start = top + down * LadderProbeStart;
            if (!Physics.Raycast(start, down, out var ground, LadderAnchor.MaxRise / -down.y + 1f, Mask, QueryTriggerInteraction.Ignore)
                || ground.normal.y < .6f || Trees.Contains(ground.collider)) return false;
            foot = ground.point;
            fromGround = ground.collider is TerrainCollider;
            float rise = top.y - foot.y;
            if (rise < minRise || rise > LadderAnchor.MaxRise) return false;
            // 발 근처는 땅 높이가 조금 달라도 봐준다.
            float clear = ground.distance + LadderProbeStart - .9f;
            for (int side = -1; side <= 1; side += 2)
                if (clear > 0f && Physics.Raycast(start + right * (side * LadderRailHalfGap), down, clear, Mask, QueryTriggerInteraction.Ignore)) return false;
            return true;
        }

        /// <summary>사다리를 따라 벽까지의 수평 거리를 잽니다: 가장 가까운 곳, 꼭대기, 윗부분(위 60%) 평균.</summary>
        private static void MeasureGaps(Vector3 top, Vector3 foot, Vector3 down, Vector3 front, Vector3 right,
            out float nearest, out float topGap, out float upperGap)
        {
            float length = Vector3.Distance(top, foot);
            nearest = topGap = LadderGapReach;
            float sum = 0f;
            int count = 0;
            for (float along = LadderProbeStart; along < Mathf.Max(.5f, length - .6f); along += LadderGapStep)
            {
                float gap = LadderGapReach;
                for (int side = -1; side <= 1; side++)
                    if (Physics.Raycast(top + down * along + right * (side * LadderRailHalfGap), -front, out var wall, LadderGapReach, Mask, QueryTriggerInteraction.Ignore))
                        gap = Mathf.Min(gap, wall.distance);
                nearest = Mathf.Min(nearest, gap);
                if (count == 0) topGap = gap;
                if (count > 0 && along > length * .6f) continue;
                sum += gap;
                count++;
            }
            upperGap = sum / Mathf.Max(1, count);
        }
    }
}
