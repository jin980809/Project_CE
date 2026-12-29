using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>
    /// 묶음 받침(12-10). 서로 맞닿은 묶음들을 한 덩어리로 보고, 덩어리 안 어느 묶음도 아래가 받쳐져 있지 않으면 덩어리째 떨어뜨린다.
    /// - 받쳐짐: 판 아랫면(세운 것은 아랫변) 바로 밑에 묶음가 아닌 단단한 것(땅·바위·건물)이 있다.
    ///   사람·동물·바닥에 떨어진 물건은 받침이 아니다. 옆에 바위가 붙어 있는 것만으로는 받치지 않는다.
    /// - 맞닿음: 판의 상자가 서로 닿거나 겹친다(옆 칸 바닥, 바닥 가장자리 위 벽, 벽 위 벽·덮개 등).
    /// - 떨어질 때는 덩어리 모양 그대로 곧장 아래로, 처음 무언가에 닿을 때까지 중력처럼 빨라지며 내려간다.
    ///   닿은 뒤 다시 판정해서, 다른 덩어리 위에 떨어졌으면 그 덩어리와 이어져 받쳐진다.
    /// 묶음가 생기거나 없어질 때(놓기·회수·다른 PC 소식) 다시 판정한다. 모든 PC가 같은 묶음·땅으로 같은 결과를 내므로 떨어진 자리는 보내지 않는다.
    /// </summary>
    internal sealed class BoardSupport : MonoBehaviour
    {
        // 판 아래 이 거리(m) 안에 단단한 것이 있으면 받쳐진 것. 땅에 놓을 때 높낮이 차를 0.3m까지 봐주므로 그보다 조금 넉넉하게.
        private const float RestGap = .35f;
        // 덩어리끼리 이 거리(m) 안이면 맞닿은 것으로 본다.
        private const float Touch = .03f;
        private const float Gravity = 9.8f;
        private const float MaxDrop = 80f;
        // 맞닿음을 찾을 때 나누는 칸 크기(가장 긴 문 길이보다 넉넉하게: 맞닿은 묶음은 가운데끼리 이보다 멀지 않아 이웃 칸까지만 보면 됨).
        private const float Cell = PlacedBoard.DoorLength + 1f;

        private sealed class Fall
        {
            public readonly List<PlacedBoard> Boards = new List<PlacedBoard>();
            // 위에 서서 같이 떨어지는 목책.
            public readonly List<ConstructionSite> Posts = new List<ConstructionSite>();
            public float Remaining;
            public float Speed;
        }

        private static BoardSupport _instance;
        private static bool _dirty;
        private readonly List<Fall> _falls = new List<Fall>();
        private readonly List<PlacedBoard> _boards = new List<PlacedBoard>();
        private readonly Dictionary<long, List<int>> _cells = new Dictionary<long, List<int>>();
        private readonly RaycastHit[] _hits = new RaycastHit[16];
        private readonly HashSet<PlacedBoard> _group = new HashSet<PlacedBoard>();
        private int[] _parent = new int[0];
        private readonly List<PlacedBoard> _doors = new List<PlacedBoard>();
        private readonly List<BoardSlots.Piece> _doorPieces = new List<BoardSlots.Piece>();
        private readonly List<int> _doorSides = new List<int>(), _doorPartners = new List<int>();

        /// <summary>묶음가 생겼다. 다음 프레임 끝에 다시 판정한다.</summary>
        public static void BoardAdded()
        {
            _dirty = true;
            if (_instance == null && Application.isPlaying) _instance = new GameObject("Board Support").AddComponent<BoardSupport>();
        }

        /// <summary>묶음가 없어졌다(씬을 닫는 중에도 불려서 여기서는 새로 만들지 않는다).</summary>
        public static void BoardRemoved() => _dirty = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
            _dirty = false;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void LateUpdate()
        {
            if (_falls.Count > 0)
            {
                Animate(Time.deltaTime);
                return;
            }
            if (!_dirty) return;
            _dirty = false;
            Evaluate();
        }

        // 떨어지는 덩어리를 내린다. 다 내려오면 다시 판정(다른 덩어리 위에 얹혔을 수 있음).
        private void Animate(float dt)
        {
            for (int f = _falls.Count - 1; f >= 0; f--)
            {
                var fall = _falls[f];
                fall.Speed += Gravity * dt;
                float step = Mathf.Min(fall.Speed * dt, fall.Remaining);
                fall.Remaining -= step;
                foreach (var board in fall.Boards)
                    if (board != null) board.transform.position += Vector3.down * step;
                foreach (var post in fall.Posts)
                    if (post != null) post.Drop(step);
                if (fall.Remaining > 1e-4f) continue;
                foreach (var post in fall.Posts)
                    if (post != null) post.Settle();
                _falls.RemoveAt(f);
                _dirty = true;
            }
        }

        private void Evaluate()
        {
            _boards.Clear();
            foreach (var board in PlacedBoard.All)
                if (board != null && board.isActiveAndEnabled) _boards.Add(board);
            int n = _boards.Count;
            if (n == 0) return;
            PairDoors();
            BoardJointView.Refresh(_boards);
            Physics.SyncTransforms();

            // 맞닿은 묶음끼리 이어 붙인다. 묶음 크기 칸으로 나눠 이웃 칸만 비교한다.
            if (_parent.Length < n) _parent = new int[n * 2];
            for (int i = 0; i < n; i++) _parent[i] = i;
            _cells.Clear();
            var bounds = new Bounds[n];
            for (int i = 0; i < n; i++)
            {
                bounds[i] = BoundsOf(_boards[i]);
                bounds[i].Expand(Touch * 2f);
                var c = _boards[i].transform.position;
                long key = CellKey(Mathf.FloorToInt(c.x / Cell), Mathf.FloorToInt(c.y / Cell), Mathf.FloorToInt(c.z / Cell));
                if (!_cells.TryGetValue(key, out var list)) _cells[key] = list = new List<int>();
                list.Add(i);
            }
            for (int i = 0; i < n; i++)
            {
                var c = _boards[i].transform.position;
                int cx = Mathf.FloorToInt(c.x / Cell), cy = Mathf.FloorToInt(c.y / Cell), cz = Mathf.FloorToInt(c.z / Cell);
                for (int dy = -1; dy <= 1; dy++)
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (!_cells.TryGetValue(CellKey(cx + dx, cy + dy, cz + dz), out var list)) continue;
                            foreach (int j in list)
                                if (j > i && bounds[i].Intersects(bounds[j]) && Meets(_boards[i], _boards[j])) Union(i, j);
                        }
            }

            // 덩어리마다 받쳐진 묶음가 하나라도 있는지.
            var supported = new bool[n];
            for (int i = 0; i < n; i++)
                if (Rests(_boards[i])) supported[Find(i)] = true;

            var groups = new Dictionary<int, Fall>();
            for (int i = 0; i < n; i++)
            {
                int root = Find(i);
                if (supported[root]) continue;
                if (!groups.TryGetValue(root, out var fall)) groups[root] = fall = new Fall();
                fall.Boards.Add(_boards[i]);
            }
            if (groups.Count == 0) return;
            foreach (var site in ConstructionSite.All)
            {
                var deck = site != null && site.isActiveAndEnabled ? site.Deck : null;
                int at = deck != null ? _boards.IndexOf(deck) : -1;
                if (at >= 0 && groups.TryGetValue(Find(at), out var fall)) fall.Posts.Add(site);
            }
            foreach (var fall in groups.Values)
            {
                fall.Remaining = DropDistance(fall);
                if (fall.Remaining > .005f) _falls.Add(fall);
            }
        }

        // 나란한 두 문의 경첩을 바깥쪽으로 옮긴다. 짝이 없으면 놓을 때 방향 그대로.
        private void PairDoors()
        {
            _doors.Clear();
            _doorPieces.Clear();
            foreach (var board in _boards)
            {
                if (!board.IsDoor) continue;
                _doors.Add(board);
                _doorPieces.Add(board.Piece);
            }
            DoorPairs.Collect(_doorPieces, _doorSides, _doorPartners);
            for (int i = 0; i < _doors.Count; i++)
            {
                var away = BoardSlots.Line(_doorPieces[i].AlongX) * -_doorSides[i];
                _doors[i].Door.SetHinge(Vector3.Dot(_doors[i].transform.right, away) > .5f);
                _doors[i].Door.Partner = _doorPartners[i] >= 0 ? _doors[_doorPartners[i]].Door : null;
            }
        }

        // 판 아래(아랫면 몇 군데)에 묶음가 아닌 단단한 것이 바로 붙어 있는지.
        private bool Rests(PlacedBoard board)
        {
            foreach (var point in BottomPoints(board, false))
            {
                int count = Physics.RaycastNonAlloc(point + Vector3.up * .05f, Vector3.down, _hits, RestGap + .05f, ~(1 << 2), QueryTriggerInteraction.Ignore);
                for (int k = 0; k < count; k++)
                {
                    var hit = _hits[k].collider;
                    if (Support(hit) && hit.GetComponentInParent<PlacedBoard>() == null && !OnDeck(hit)) return true;
                }
            }
            return false;
        }

        // 통나무 바닥 위의 목책과 거기 걸린 판자는 땅이 아니다(위층을 받친 것으로 치면 아래층이 없어도 떠 있게 된다).
        private static bool OnDeck(Collider hit)
        {
            var site = hit.GetComponentInParent<ConstructionSite>();
            return site != null && (site.Deck != null || site.PlankA != null && site.PlankA.Deck != null || site.PlankB != null && site.PlankB.Deck != null);
        }

        // 같이 떨어지는 목책이거나 거기 걸린 판자.
        private static bool Carried(Fall fall, Collider hit)
        {
            if (fall.Posts.Count == 0) return false;
            var site = hit.GetComponentInParent<ConstructionSite>();
            return site != null && (fall.Posts.Contains(site) || fall.Posts.Contains(site.PlankA) || fall.Posts.Contains(site.PlankB));
        }

        // 덩어리가 처음 무언가(덩어리 밖)에 닿을 때까지 내려갈 거리.
        private float DropDistance(Fall fall)
        {
            var boards = fall.Boards;
            _group.Clear();
            foreach (var board in boards) _group.Add(board);
            float best = float.PositiveInfinity;
            foreach (var board in boards)
                foreach (var point in BottomPoints(board, true))
                {
                    int count = Physics.RaycastNonAlloc(point + Vector3.up * .02f, Vector3.down, _hits, MaxDrop, ~(1 << 2), QueryTriggerInteraction.Ignore);
                    for (int k = 0; k < count; k++)
                    {
                        var hit = _hits[k].collider;
                        if (!Support(hit) || Carried(fall, hit)) continue;
                        var other = hit.GetComponentInParent<PlacedBoard>();
                        if (other != null && _group.Contains(other)) continue;
                        best = Mathf.Min(best, _hits[k].distance - .02f);
                    }
                }
            return float.IsPositiveInfinity(best) ? 0f : Mathf.Max(0f, best);
        }

        // 받침이 될 수 있는 것: 사람·동물·물건(Rigidbody)·허리 끈이 아닌 것.
        private static bool Support(Collider hit)
        {
            if (hit == null || hit.attachedRigidbody != null || hit is CharacterController) return false;
            if (hit.gameObject.layer == WorldLayers.Carried) return false;
            return hit.GetComponentInParent<CharacterController>() == null && hit.GetComponentInParent<Animator>() == null;
        }

        // 아랫면 점들: 눕힌 묶음은 가운데·양 끝 가운데·네 모서리 근처, 세운 묶음은 아랫변 가운데와 양 끝 근처(가장자리에서 .1m 안쪽).
        // 비스듬한 묶음은 오르막을 따라 세 줄. 아래 끝이 땅에 조금 묻히므로, 받침을 볼 때는 가운데 면에서 내려다보고 떨어질 거리만 아랫면(under)에서 잰다.
        private static IEnumerable<Vector3> BottomPoints(PlacedBoard board, bool under)
        {
            if (board.Sloped)
            {
                var slope = board.transform;
                var side = slope.right * (PlacedBoard.Width * .5f - .1f);
                float drop = under ? PlacedBoard.Thickness * .5f / Mathf.Max(.3f, Mathf.Abs(slope.up.y)) : 0f;
                for (int i = -1; i <= 1; i++)
                {
                    var middle = slope.position + slope.forward * (i * .4f * board.Span) + Vector3.down * drop;
                    yield return middle;
                    yield return middle + side;
                    yield return middle - side;
                }
                yield break;
            }
            var t = board.transform;
            var c = t.position;
            float bottom = board.Bottom;
            float w = PlacedBoard.Width * .5f - .1f;
            var across = t.right; // 폭 방향(눕혀도 세워도 수평)
            across.y = 0f;
            across.Normalize();
            var start = new Vector3(c.x, bottom, c.z);
            yield return start;
            yield return start + across * w;
            yield return start - across * w;
            if (board.Upright) yield break;
            float l = PlacedBoard.Length * .5f - .1f;
            var along = t.forward; // 길이 방향
            along.y = 0f;
            along.Normalize();
            for (int s = -1; s <= 1; s += 2)
            {
                yield return start + along * (s * l);
                yield return start + along * (s * l) + across * w;
                yield return start + along * (s * l) - across * w;
            }
        }

        // 묶음을 감싸는 상자. 비스듬한 것이 아니면 회전이 90° 단위라 묶음 자리와 같다. 충돌체로 재지 않는 건 문짝이 열려 돌아가도 문 자리는 그대로라서.
        private static Bounds BoundsOf(PlacedBoard board)
        {
            var rotation = board.transform.rotation;
            Vector3 x = rotation * Vector3.right * PlacedBoard.Width, y = rotation * Vector3.up * PlacedBoard.Thickness, z = rotation * Vector3.forward * board.Span;
            return new Bounds(board.transform.position, new Vector3(
                Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
                Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y),
                Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z)));
        }

        // 감싸는 상자가 닿은 두 묶음이 정말 맞닿았는지. 비스듬한 것은 감싸는 상자의 두 모서리가 비어 있어 기울어진 상자로 다시 본다.
        private static bool Meets(PlacedBoard a, PlacedBoard b) =>
            !a.Sloped && !b.Sloped || BoardSlope.Intersects(TouchBox(a), TouchBox(b));

        private static BoardSlope.Box TouchBox(PlacedBoard board) => BoardSlope.BoxOf(board.transform.position, board.transform.rotation,
            new Vector3(PlacedBoard.Width, PlacedBoard.Thickness, board.Span) * .5f + Vector3.one * Touch);

        private static long CellKey(int x, int y, int z) => ((long)(x & 0xFFFFF) << 40) | ((long)(y & 0xFFFFF) << 20) | (long)(z & 0xFFFFF);

        private int Find(int i)
        {
            while (_parent[i] != i)
            {
                _parent[i] = _parent[_parent[i]];
                i = _parent[i];
            }
            return i;
        }

        private void Union(int a, int b)
        {
            a = Find(a);
            b = Find(b);
            if (a != b) _parent[a] = b;
        }
    }
}
