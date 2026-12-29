using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>
    /// 목책 사이에 판자를 놓을 수 있는 자리(가이드)를 계산합니다. 판자는 자동으로 생기지 않고,
    /// 플레이어가 가이드를 골라 따로 짓습니다(ConstructionController 5번).
    /// 짓는 중인 목책도 가이드 계산에 넣고, 이미 지은 판자는 고정 연결로 먼저 반영합니다.
    /// 목책을 세우거나 허물 때 새로 생길 가이드는 초록, 없어질 가이드·판자는 빨강으로 미리 보여 줍니다.
    /// </summary>
    public class FenceConnections : MonoBehaviour
    {
        [SerializeField, Min(.5f)] private float _connectionDistance = 3f;
        [SerializeField, Range(1, 8)] private int _maximumNeighbors = 4;
        // 한 목책에서 나가는 판자끼리 이 각도보다 좁으면 겹쳐 보이므로 잇지 않습니다.
        [SerializeField, Range(0, 90)] private float _minimumAngle = 30f;
        [SerializeField, Min(0)] private float _maximumHeightDifference = .45f;
        // 가이드·미리보기용 판자 모양(완성 판자 프리팹과 같은 것을 씁니다).
        [SerializeField] private GameObject _guidePrefab;
        [SerializeField, Min(.2f)] private float _guidePickDistance = 1.2f;
        // 강조·빨강 표시는 실제 판자와 겹쳐도 보이도록 길이·두께 방향으로만 조금 키웁니다(높이 축은 판자 높이가 바뀌므로 그대로).
        private static readonly Vector3 Thick = new Vector3(1.02f, 1f, 1.7f);

        // 두 판자의 높이 차가 이보다(m) 크면 서로 닿지 않는다.
        private const float StoreyGap = 1.3f;

        private class Node
        {
            public ConstructionSite Site;
            public Vector3 Position;
            public int Order;
            public int Degree;
            public readonly List<Vector3> Directions = new List<Vector3>();
        }

        private struct Edge
        {
            public Node A;
            public Node B;
            public float Distance;
            public bool Forced;
        }

        private struct Plank
        {
            public ConstructionSite Site;
            public ConstructionSite A;
            public ConstructionSite B;
        }

        /// <summary>판자를 놓을 수 있는 목책 한 쌍.</summary>
        public struct Guide
        {
            public ConstructionSite A;
            public ConstructionSite B;
            public Vector3 PositionA;
            public Vector3 PositionB;

            public bool Matches(ConstructionSite a, ConstructionSite b) => (A == a && B == b) || (A == b && B == a);
        }

        private readonly List<ConstructionSite> _posts = new List<ConstructionSite>();
        private readonly List<Plank> _planks = new List<Plank>();
        private readonly List<Guide> _guides = new List<Guide>();
        private readonly List<Node> _nodePool = new List<Node>();
        private readonly List<Node> _nodes = new List<Node>();
        private readonly List<Edge> _candidates = new List<Edge>();
        private readonly List<Edge> _accepted = new List<Edge>();
        private readonly Collider[] _obstacles = new Collider[64];
        private readonly Node _previewNode = new Node { Order = int.MaxValue };
        private readonly List<GameObject> _previewRails = new List<GameObject>();
        private readonly List<Material> _previewRailMaterials = new List<Material>();
        private ConstructionSite _excluded;
        private int _version;
        private int _previewVersion = -1;
        private int _previewKind;
        private Vector3 _previewPosition;
        private Object _previewTarget;
        private Transform _previewRoot;
        private bool _quitting;

        public IReadOnlyList<Guide> Guides => _guides;

        public void Register(ConstructionSite post)
        {
            if (post == null || !post.Blueprint.IsFencePost || _posts.Contains(post)) return;
            _posts.Add(post);
            Rebuild();
        }

        public void Unregister(ConstructionSite post)
        {
            if (!_posts.Remove(post)) return;
            // 목책이 사라지면 거기 붙은 판자도 같이 없앱니다(재료 반환은 ConstructionController가 먼저 처리).
            for (int i = _planks.Count - 1; i >= 0; i--)
            {
                if (_planks[i].A != post && _planks[i].B != post) continue;
                var plank = _planks[i].Site;
                _planks.RemoveAt(i);
                if (plank != null) Destroy(plank.gameObject);
            }
            // 씬을 내릴 때는 다시 계산할 필요가 없습니다.
            if (_quitting || !gameObject.scene.isLoaded) return;
            Rebuild();
        }

        public void RegisterPlank(ConstructionSite plank, ConstructionSite a, ConstructionSite b)
        {
            _planks.Add(new Plank { Site = plank, A = a, B = b });
            Rebuild();
        }

        public void UnregisterPlank(ConstructionSite plank)
        {
            int index = _planks.FindIndex(p => p.Site == plank);
            if (index < 0) return;
            _planks.RemoveAt(index);
            if (_quitting || !gameObject.scene.isLoaded) return;
            Rebuild();
        }

        /// <summary>post에 붙은 판자 현장들을 list에 담습니다.</summary>
        public void CollectPlanks(ConstructionSite post, List<ConstructionSite> list)
        {
            foreach (var plank in _planks)
                if ((plank.A == post || plank.B == post) && plank.Site != null) list.Add(plank.Site);
        }

        /// <summary>목책이 바닥과 함께 떨어질 때 걸린 판자를 두 목책 사이에 맞춘다.</summary>
        internal void FollowPost(ConstructionSite post)
        {
            foreach (var plank in _planks)
            {
                if (plank.Site == null || plank.A == null || plank.B == null || plank.A != post && plank.B != post) continue;
                SpanPose(plank.A.transform.position, plank.B.transform.position, out var position, out var rotation, out _);
                plank.Site.transform.SetPositionAndRotation(position, rotation);
            }
        }

        public void Refresh()
        {
            if (!_quitting) Rebuild();
        }

        private void Rebuild()
        {
            _version++;
            _guides.Clear();
            Solve(null, null);
            foreach (Edge edge in _accepted)
            {
                if (edge.Forced) continue;
                _guides.Add(new Guide { A = edge.A.Site, B = edge.B.Site, PositionA = edge.A.Position, PositionB = edge.B.Position });
            }
        }

        // ---------------- 미리보기 ----------------

        /// <summary>목책을 position에 세웠을 때 새로 생길 가이드(초록)와 없어질 가이드(빨강).</summary>
        public void ShowPlacementPreview(Vector3 position, Material added, Material removed)
        {
            if (IsCached(1, position, null)) return;
            _previewNode.Site = null;
            _previewNode.Position = position;
            Solve(_previewNode, null);
            DrawDifference(added, removed, null);
        }

        /// <summary>site를 허물었을 때 같이 사라질 판자·가이드(빨강)와 새로 생길 가이드(초록).</summary>
        public void ShowDemolishPreview(ConstructionSite site, Material added, Material removed)
        {
            if (IsCached(2, Vector3.zero, site)) return;
            Solve(null, site);
            DrawDifference(added, removed, site);
        }

        /// <summary>point에 가장 가까운 가이드를 고릅니다. 없으면 index = -1.</summary>
        public bool PickGuide(Vector3 point, out Guide picked, out int index)
        {
            picked = default;
            index = -1;
            float best = float.PositiveInfinity;
            for (int i = 0; i < _guides.Count; i++)
            {
                float distance = DistanceToSegment(point, _guides[i].PositionA, _guides[i].PositionB);
                if (distance >= _guidePickDistance) continue;
                // 위아래 층에 겹쳐 있으면 가리킨 높이에 가까운 쪽을 고른다.
                distance += Mathf.Max(0f, Mathf.Abs(point.y - (_guides[i].PositionA.y + _guides[i].PositionB.y) * .5f) - .5f) * .25f;
                if (distance >= best) continue;
                best = distance;
                index = i;
            }
            if (index >= 0) picked = _guides[index];
            return index >= 0;
        }

        /// <summary>판자를 놓을 수 있는 가이드를 모두 보여 주고, pickedIndex 가이드만 hovered 재질로 강조합니다.</summary>
        public void ShowPlankGuides(int pickedIndex, Material normal, Material hovered)
        {
            if (IsCached(3, new Vector3(pickedIndex, 0, 0), hovered)) return;
            int used = 0;
            for (int i = 0; i < _guides.Count; i++)
            {
                bool isPicked = i == pickedIndex;
                DrawRails(ref used, isPicked ? hovered : normal, _guides[i].PositionA, _guides[i].PositionB, isPicked ? Thick : Vector3.one);
            }
            HideFrom(used);
        }

        public void HidePreview()
        {
            HideFrom(0);
            _previewVersion = -1;
        }

        private bool IsCached(int kind, Vector3 position, Object target)
        {
            bool same = _previewVersion == _version && _previewKind == kind && _previewTarget == target
                        && (position - _previewPosition).sqrMagnitude < .0004f;
            _previewVersion = _version;
            _previewKind = kind;
            _previewTarget = target;
            _previewPosition = position;
            return same;
        }

        private void DrawDifference(Material added, Material removed, ConstructionSite excluded)
        {
            int used = 0;
            foreach (Edge edge in _accepted)
            {
                if (edge.Forced) continue;
                bool touchesPreview = edge.A == _previewNode || edge.B == _previewNode;
                if (!touchesPreview && _guides.Exists(g => g.Matches(edge.A.Site, edge.B.Site))) continue;
                DrawRails(ref used, added, edge.A.Position, edge.B.Position, Vector3.one);
            }
            foreach (Guide guide in _guides)
            {
                if (_accepted.Exists(e => !e.Forced && e.A != _previewNode && e.B != _previewNode && guide.Matches(e.A.Site, e.B.Site))) continue;
                DrawRails(ref used, removed, guide.PositionA, guide.PositionB, Vector3.one);
            }
            if (excluded != null)
            {
                // 허물 목책에 붙은 판자는 같이 사라지므로 빨갛게 덧그립니다.
                foreach (var plank in _planks)
                {
                    if (plank.Site == null || (plank.A != excluded && plank.B != excluded)) continue;
                    DrawRails(ref used, removed, plank.A.transform.position, plank.B.transform.position, Thick);
                }
            }
            HideFrom(used);
        }

        // ---------------- 계산 ----------------

        // 이미 지은 판자를 먼저 고정 연결로 넣고, 나머지는 가까운 쌍부터 최대 연결 수·최소 각도·교차·장애물을 검사합니다.
        // extra는 아직 세우지 않은 목책, excluded는 허물 예정인 목책이나 판자입니다.
        private void Solve(Node extra, ConstructionSite excluded)
        {
            _excluded = excluded;
            _nodes.Clear();
            _candidates.Clear();
            _accepted.Clear();
            _posts.RemoveAll(p => p == null);
            _planks.RemoveAll(p => p.Site == null || p.A == null || p.B == null);
            int poolIndex = 0;
            foreach (var post in _posts)
            {
                if (post == excluded) continue;
                if (_nodePool.Count <= poolIndex) _nodePool.Add(new Node());
                var node = _nodePool[poolIndex++];
                node.Site = post;
                node.Position = post.transform.position;
                node.Order = post.GetInstanceID();
                _nodes.Add(node);
            }
            if (extra != null) _nodes.Add(extra);
            foreach (var node in _nodes)
            {
                node.Degree = 0;
                node.Directions.Clear();
            }

            foreach (var plank in _planks)
            {
                if (plank.Site == excluded) continue;
                Node a = FindNode(plank.A), b = FindNode(plank.B);
                if (a == null || b == null) continue;
                Accept(new Edge { A = a, B = b, Forced = true });
            }

            for (int a = 0; a < _nodes.Count; a++)
            {
                for (int b = a + 1; b < _nodes.Count; b++)
                {
                    Vector3 delta = _nodes[b].Position - _nodes[a].Position;
                    float distance = new Vector2(delta.x, delta.z).magnitude;
                    if (distance < .45f || distance > _connectionDistance || Mathf.Abs(delta.y) > _maximumHeightDifference) continue;
                    if (HasForced(_nodes[a], _nodes[b])) continue;
                    _candidates.Add(new Edge { A = _nodes[a], B = _nodes[b], Distance = distance });
                }
            }
            _candidates.Sort((x, y) =>
            {
                int distance = x.Distance.CompareTo(y.Distance);
                if (distance != 0) return distance;
                int first = x.A.Order.CompareTo(y.A.Order);
                return first != 0 ? first : x.B.Order.CompareTo(y.B.Order);
            });

            foreach (Edge edge in _candidates)
            {
                if (edge.A.Degree >= _maximumNeighbors || edge.B.Degree >= _maximumNeighbors) continue;
                Vector3 ab = Flat(edge.B.Position - edge.A.Position);
                if (TooNarrow(edge.A, ab) || TooNarrow(edge.B, -ab)) continue;
                if (CrossesExisting(edge) || IsBlocked(edge)) continue;
                Accept(edge);
            }
            _excluded = null;
        }

        private void Accept(Edge edge)
        {
            Vector3 ab = Flat(edge.B.Position - edge.A.Position);
            _accepted.Add(edge);
            edge.A.Degree++;
            edge.B.Degree++;
            edge.A.Directions.Add(ab);
            edge.B.Directions.Add(-ab);
        }

        private Node FindNode(ConstructionSite site)
        {
            foreach (var node in _nodes) if (node.Site == site) return node;
            return null;
        }

        private bool HasForced(Node a, Node b)
        {
            foreach (var edge in _accepted)
                if (edge.Forced && ((edge.A == a && edge.B == b) || (edge.A == b && edge.B == a))) return true;
            return false;
        }

        private bool TooNarrow(Node node, Vector3 direction)
        {
            foreach (Vector3 existing in node.Directions)
                if (Vector3.Angle(existing, direction) < _minimumAngle) return true;
            return false;
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z).normalized;

        private bool IsBlocked(Edge edge)
        {
            Vector3 a = edge.A.Position;
            Vector3 b = edge.B.Position;
            Vector3 delta = b - a;
            Quaternion rotation = Quaternion.FromToRotation(Vector3.right, delta.normalized);
            int count = Physics.OverlapBoxNonAlloc((a + b) * .5f + Vector3.up * .7f,
                new Vector3(Mathf.Max(.05f, delta.magnitude * .5f - .16f), .42f, .08f),
                _obstacles, rotation, ~(1 << 2), QueryTriggerInteraction.Ignore);
            if (count == _obstacles.Length) return true;
            for (int i = 0; i < count; i++)
            {
                var col = _obstacles[i];
                if (BuildSurface.Is(col) || col is CharacterController) continue;
                var site = col.GetComponentInParent<ConstructionSite>();
                // 판자끼리 만나는 건 교차·각도 검사에서 따로 막습니다.
                if (site != null && (site == edge.A.Site || site == edge.B.Site || site == _excluded || site.Blueprint.IsPlank)) continue;
                return true;
            }
            return false;
        }

        private bool CrossesExisting(Edge edge)
        {
            foreach (Edge existing in _accepted)
            {
                if (edge.A == existing.A || edge.A == existing.B || edge.B == existing.A || edge.B == existing.B) continue;
                Vector3 a = edge.A.Position, b = edge.B.Position;
                Vector3 c = existing.A.Position, d = existing.B.Position;
                // 다른 층의 판자와는 위에서 볼 때만 겹친다.
                if (Mathf.Abs(a.y + b.y - c.y - d.y) * .5f > StoreyGap) continue;
                if (Side(a, b, c) * Side(a, b, d) < 0 && Side(c, d, a) * Side(c, d, b) < 0) return true;
            }
            return false;
        }

        private static float Side(Vector3 a, Vector3 b, Vector3 p) => (b.x - a.x) * (p.z - a.z) - (b.z - a.z) * (p.x - a.x);

        private static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector2 p2 = new Vector2(p.x, p.z), a2 = new Vector2(a.x, a.z), b2 = new Vector2(b.x, b.z);
            Vector2 ab = b2 - a2;
            float t = Mathf.Clamp01(Vector2.Dot(p2 - a2, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
            return Vector2.Distance(p2, a2 + ab * t);
        }

        // ---------------- 그리기 ----------------

        /// <summary>두 목책 사이 판자 자리의 중심 위치와 회전(로컬 X가 판자 방향).</summary>
        public static void SpanPose(Vector3 a, Vector3 b, out Vector3 position, out Quaternion rotation, out float length)
        {
            Vector3 flat = new Vector3(b.x - a.x, 0f, b.z - a.z);
            length = Mathf.Max(.1f, flat.magnitude - .06f);
            position = (a + b) * .5f;
            rotation = Quaternion.LookRotation(Vector3.Cross(flat.normalized, Vector3.up), Vector3.up);
        }

        private void DrawRails(ref int used, Material material, Vector3 a, Vector3 b, Vector3 thickness)
        {
            SpanPose(a, b, out var position, out var rotation, out float length);
            var rail = PreviewRail(used++, material);
            rail.transform.SetPositionAndRotation(position, rotation);
            rail.transform.localScale = new Vector3(length * thickness.x, thickness.y, thickness.z);
        }

        private GameObject PreviewRail(int index, Material material)
        {
            while (_previewRails.Count <= index)
            {
                var rail = Instantiate(_guidePrefab, EnsureRoot());
                rail.name = "FenceGuide";
                ConstructionSite.SetGhost(rail, material);
                _previewRails.Add(rail);
                _previewRailMaterials.Add(material);
            }
            var result = _previewRails[index];
            if (_previewRailMaterials[index] != material)
            {
                ConstructionSite.SetGhost(result, material);
                _previewRailMaterials[index] = material;
            }
            result.SetActive(true);
            return result;
        }

        private void HideFrom(int index)
        {
            for (int i = index; i < _previewRails.Count; i++)
                if (_previewRails[i] != null) _previewRails[i].SetActive(false);
        }

        private Transform EnsureRoot()
        {
            if (_previewRoot != null) return _previewRoot;
            // 플레이어가 움직여도 가이드가 따라오지 않도록 월드에 둡니다.
            _previewRoot = new GameObject("FenceGuides").transform;
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(_previewRoot.gameObject, gameObject.scene);
            return _previewRoot;
        }

        private void OnApplicationQuit() => _quitting = true;

        private void OnDestroy()
        {
            _quitting = true;
            if (_previewRoot != null) Destroy(_previewRoot.gameObject);
        }
    }
}
