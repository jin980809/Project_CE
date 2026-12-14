using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 나무·돌무더기·천 꾸러미처럼 재료를 얻는 곳. 다 쓰면 숨겼다가 일정 시간 뒤 다시 나타납니다.
    /// 나무는 도끼질(_chopSeconds)이 필요하고, 나머지는 바로 줍습니다.
    /// </summary>
    public class ResourceNode : MonoBehaviour
    {
        private static readonly List<ResourceNode> Nodes = new List<ResourceNode>();
        // 섬 전체 채집물을 매 프레임 다 훑으면 무거워서, 가까운 칸만 찾도록 4m 격자로 나눠 둔다.
        // 채집물은 섬에 놓인 뒤 수평으로 움직이지 않으므로(시작 캠프는 높이만 맞춤) 켜질 때(OnEnable) 한 번만 칸을 정한다.
        private const float CellSize = 4f;
        private static readonly Dictionary<Vector2Int, List<ResourceNode>> Grid = new Dictionary<Vector2Int, List<ResourceNode>>();
        // 격자 검색 반경에 더해 줄 가장 큰 _interactRadius(DistanceTo가 반경을 빼므로).
        private static float LargestRadius;
        [SerializeField] private ResourceType _type;
        [SerializeField, Min(1)] private int _amount = 1;
        [SerializeField, Min(0)] private float _chopSeconds;
        // 12-08: 작은 나무는 빨리, 큰 나무는 오래 벤다. 같은 종류(나무끼리) 중 키가 가장 작은 것은 _chopSeconds × 최소 배율,
        // 가장 큰 것은 × 최대 배율이고 그 사이는 키에 비례한다. 섬에 놓인 크기(배율 포함)로 재므로 나무 모양·크기 종류가 늘어도 저절로 맞는다.
        [SerializeField] private bool _chopBySize = true;
        [SerializeField, Min(.1f)] private float _smallestChopScale = .5f;
        [SerializeField, Min(.1f)] private float _largestChopScale = 2f;
        [SerializeField, Min(0)] private float _respawnSeconds = 10f;
        // 나무를 베면 남는 그루터기. 없으면 아무것도 남기지 않습니다.
        // 12-11: 벨 수 있는 나무는 이 모델 대신 나무 모델 자체의 아랫부분을 남긴다(_stumpFromModel). 잘라 만들지 못하면 이걸 쓴다.
        [SerializeField] private GameObject _depletedVisual;
        // 따로 만든 그루터기 모델은 나무마다 굵기·기울기·방향이 안 맞아 어색해서, 베인 나무 모델을 땅에서 _stumpHeight(m) 높이로 잘라 남긴다.
        [SerializeField] private bool _stumpFromModel = true;
        [SerializeField, Min(.05f)] private float _stumpHeight = .45f;
        [SerializeField, Min(.1f)] private float _interactRadius = .6f;
        private Renderer[] _renderers;
        private Collider[] _colliders;
        // 보이는 줄기 모양으로 만든 충돌체(TrunkColliders). 없으면 null.
        private Collider[] _trunk;
        private Vector3 _trunkCenter;
        private float _trunkCenterAt = float.NaN;
        private float _chopProgress;
        // 키에 맞춘 베는 시간. 섬에 놓인 뒤 크기가 정해지므로 처음 벨 때 잰다(0 = 아직 안 잼).
        private float _sizedChopSeconds;
        private float _height = -1f;
        private float _respawnAt = -1f;
        private Vector2Int _cell;
        // 나무 모델에서 잘라 만든 그루터기. 처음 베일 때 한 번 만든다.
        private GameObject _cutStump;
        private bool _cutStumpTried;

        public static IReadOnlyList<ResourceNode> All => Nodes;

        /// <summary>
        /// 이 PC에서 누가 캤을 때(Harvest). 멀티에서는 이 소식을 다른 PC에 보내 같은 채집물을 숨긴다.
        /// 다른 PC가 캔 것을 적용할 때(<see cref="ApplyRemoteHarvest"/>)는 오지 않는다.
        /// </summary>
        public static event System.Action<ResourceNode> Harvested;
        public ResourceType Type => _type;
        public int Amount => _amount;
        public bool RequiresChop => _chopSeconds > 0f;
        /// <summary>이 나무를 다 베는 데 걸리는 시간(초). 크기에 따라 다르다.</summary>
        public float ChopSeconds => RequiresChop ? SizedChopSeconds() : 0f;
        public float ChopProgress => _chopProgress;
        public bool Available => _respawnAt < 0f;
        /// <summary>다시 나타날 때까지 남은 시간(초). 있으면 0.</summary>
        public float RespawnRemaining => Available ? 0f : Mathf.Max(0f, _respawnAt - Time.time);
        public float InteractRadius => _interactRadius;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry()
        {
            Nodes.Clear();
            Grid.Clear();
            LargestRadius = 0f;
            Harvested = null;
        }

        private void Awake()
        {
            var renderers = new List<Renderer>();
            var colliders = new List<Collider>();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (!IsDepletedPart(r.transform)) renderers.Add(r);
            foreach (var c in GetComponentsInChildren<Collider>(true))
                if (!IsDepletedPart(c.transform)) colliders.Add(c);
            _renderers = renderers.ToArray();
            _colliders = colliders.ToArray();
            FitTrunk();
            if (_depletedVisual != null) _depletedVisual.SetActive(false);
        }

        // 벨 나무는 충돌체를 보이는 줄기 모양으로 바꾼다. 만들지 못하면 원래 충돌체를 그대로 쓴다.
        private void FitTrunk()
        {
            if (!RequiresChop) return;
            var trunk = TrunkColliders.Build(StumpSources());
            if (trunk == null) return;
            var kept = new List<Collider>(trunk);
            foreach (var c in _colliders)
            {
                // 트리거는 상호작용용일 수 있어 둔다.
                if (c.isTrigger) { kept.Add(c); continue; }
                c.enabled = false;
                Destroy(c);
            }
            _colliders = kept.ToArray();
            _trunk = trunk;
        }

        private bool IsDepletedPart(Transform t) => _depletedVisual != null && t.IsChildOf(_depletedVisual.transform);

        private void OnDestroy()
        {
            if (_cutStump != null && _cutStump.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null)
                Destroy(filter.sharedMesh);
        }

        private void OnEnable()
        {
            Nodes.Add(this);
            _cell = CellOf(transform.position);
            if (!Grid.TryGetValue(_cell, out var cell)) Grid[_cell] = cell = new List<ResourceNode>();
            cell.Add(this);
            LargestRadius = Mathf.Max(LargestRadius, _interactRadius);
        }

        private void OnDisable()
        {
            Nodes.Remove(this);
            if (Grid.TryGetValue(_cell, out var cell)) cell.Remove(this);
        }

        private static Vector2Int CellOf(Vector3 position) =>
            new Vector2Int(Mathf.FloorToInt(position.x / CellSize), Mathf.FloorToInt(position.z / CellSize));

        /// <summary>
        /// position에서 가장자리까지 수평 거리(<see cref="DistanceTo"/>)가 reach 안일 수 있는 채집물을 results에 담는다(먼저 비움).
        /// 격자의 가까운 칸만 보므로 섬 전체를 훑지 않는다. 정확한 거리 판정은 부르는 쪽에서 한다.
        /// </summary>
        public static void Near(Vector3 position, float reach, List<ResourceNode> results)
        {
            results.Clear();
            float r = reach + LargestRadius;
            var min = CellOf(new Vector3(position.x - r, 0f, position.z - r));
            var max = CellOf(new Vector3(position.x + r, 0f, position.z + r));
            for (int x = min.x; x <= max.x; x++)
                for (int y = min.y; y <= max.y; y++)
                    if (Grid.TryGetValue(new Vector2Int(x, y), out var cell)) results.AddRange(cell);
        }

        // 다시 나타날 자리를 팠으면 기다렸다가 다시 본다(판 땅은 메워지지 않으므로 사실상 다시 안 자람).
        private const float RegrowRetry = 60f;
        private float _nextDugCheck;

        private void Update()
        {
            if (_respawnAt < 0f) return;
            // 그루터기 밑을 파면 그루터기가 떠 있게 되므로 치운다(12-11). 판 자리는 자주 안 바뀌니 1초마다만 본다.
            var stump = StumpVisual;
            if (stump != null && stump.activeSelf && Time.time >= _nextDugCheck)
            {
                _nextDugCheck = Time.time + 1f;
                if (DugHere()) stump.SetActive(false);
            }
            if (Time.time < _respawnAt) return;
            if (DugHere()) _respawnAt = Time.time + RegrowRetry;
            else SetAvailable(true);
        }

        // 베거나 캔 자리 둘레를 삽으로 팠는지(Core TerrainDig). 팠으면 나무·바위가 구덩이에 떠 있거나 묻히므로 다시 나타나지 않는다.
        private bool DugHere() => TerrainDig.DugNear(transform.position, _interactRadius);

        /// <summary>도끼질을 진행하고, 다 베면 true를 돌려줍니다.</summary>
        public bool AdvanceChop(float seconds)
        {
            if (!Available || !RequiresChop) return false;
            _chopProgress = Mathf.Min(1f, _chopProgress + seconds / SizedChopSeconds());
            return _chopProgress >= 1f;
        }

        private float SizedChopSeconds()
        {
            if (!_chopBySize) return _chopSeconds;
            if (_sizedChopSeconds > 0f) return _sizedChopSeconds;
            // 같은 종류의 베는 채집물 중 가장 작은 키·가장 큰 키 사이에서 이 나무가 어디쯤인지.
            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            foreach (var node in Nodes)
            {
                if (node._type != _type || !node.RequiresChop || !node._chopBySize) continue;
                float h = node.Height();
                if (h <= 0f) continue;
                min = Mathf.Min(min, h);
                max = Mathf.Max(max, h);
            }
            float mine = Height();
            // 크기가 다 같거나 잴 수 없으면 가운데 값.
            float t = mine > 0f && max - min > .1f ? Mathf.InverseLerp(min, max, mine) : .5f;
            _sizedChopSeconds = _chopSeconds * Mathf.Lerp(_smallestChopScale, _largestChopScale, t);
            return _sizedChopSeconds;
        }

        // 그루터기를 뺀 모양 전체의 키(m). 숨겨 둔 동안에도 렌더러 크기는 그대로라 잴 수 있다.
        private float Height()
        {
            if (_height >= 0f) return _height;
            if (_renderers == null || _renderers.Length == 0) return 0f;
            var bounds = _renderers[0].bounds;
            for (int i = 1; i < _renderers.Length; i++) bounds.Encapsulate(_renderers[i].bounds);
            _height = bounds.size.y;
            return _height;
        }

        /// <summary>재료를 내주고 사라집니다. 얻은 개수를 돌려줍니다.</summary>
        public int Harvest()
        {
            if (!Available) return 0;
            SetAvailable(false);
            Harvested?.Invoke(this);
            return _amount;
        }

        /// <summary>
        /// 다른 PC에서 캔 것을 이 PC에도 적용한다(재료는 내주지 않음). respawnSeconds가 0 이상이면 그 시간 뒤 다시 나타난다
        /// (늦게 들어온 사람이 방장에게 받은 남은 시간). 음수면 원래 재생 시간.
        /// </summary>
        public void ApplyRemoteHarvest(float respawnSeconds = -1f)
        {
            if (Available) SetAvailable(false);
            if (respawnSeconds >= 0f) _respawnAt = Time.time + respawnSeconds;
        }

        /// <summary>
        /// 방장이 이 PC의 채집을 거절했다(멀리서 캠 등). 이 PC에서만 숨긴 것을 다시 보이게 한다.
        /// 되돌리지 않으면 방장·다른 사람 섬에는 남아 있는데 이 PC에서만 사라져 다시 캘 수도 없다.
        /// </summary>
        public void ApplyRemoteRestore()
        {
            if (!Available) SetAvailable(true);
        }

        public Vector3 ChopTarget(Vector3 playerPosition)
        {
            Vector3 probe = playerPosition + Vector3.up * 1.1f;
            if (_trunk != null && TrunkTarget(probe, out var bark)) return bark;
            Vector3 target = transform.position;
            float nearest = float.PositiveInfinity;
            foreach (var collider in _colliders)
            {
                if (!collider.enabled || collider.isTrigger) continue;
                // ClosestPoint supports primitive colliders and convex meshes.
                Vector3 point = collider is BoxCollider || collider is CapsuleCollider || collider is SphereCollider
                    || collider is MeshCollider mesh && mesh.convex
                    ? collider.ClosestPoint(probe) : collider.bounds.ClosestPoint(probe);
                float distance = (point - probe).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                var horizontal = Vector3.ProjectOnPlane(point - probe, Vector3.up);
                target = horizontal.sqrMagnitude > .001f ? point : collider.bounds.center;
            }
            return target;
        }

        // 줄기 메시는 ClosestPoint를 못 쓰므로, 손 높이에서 줄기 가운데 쪽으로 선을 쏘아 닿는 나무껍질을 쓴다.
        private bool TrunkTarget(Vector3 probe, out Vector3 point)
        {
            point = default;
            // 가운데를 재려면 정점을 다 훑으므로 높이가 눈에 띄게 달라졌을 때만 다시 잰다.
            if (!(Mathf.Abs(probe.y - _trunkCenterAt) < .25f))
            {
                _trunkCenterAt = probe.y;
                if (!TrunkColliders.TryCenter(_trunk, probe.y, out _trunkCenter)) _trunkCenter = new Vector3(transform.position.x, float.NaN, transform.position.z);
            }
            if (float.IsNaN(_trunkCenter.y)) return false;
            var center = new Vector3(_trunkCenter.x, probe.y, _trunkCenter.z);
            var way = center - probe;
            float distance = way.magnitude;
            point = center;
            if (distance < .05f) return true;
            var ray = new Ray(probe, way / distance);
            float nearest = distance;
            foreach (var c in _trunk)
            {
                if (!c.enabled || !c.Raycast(ray, out var hit, nearest)) continue;
                nearest = hit.distance;
                point = hit.point;
            }
            return true;
        }

        public float DistanceTo(Vector3 position)
        {
            Vector3 delta = position - transform.position;
            return Mathf.Max(0f, new Vector2(delta.x, delta.z).magnitude - _interactRadius);
        }

        private void SetAvailable(bool available)
        {
            _respawnAt = available ? -1f : Time.time + _respawnSeconds;
            _chopProgress = 0f;
            // 나무 렌더러를 끄기 전에 만든다(꺼진 렌더러는 LOD 판정에서 빠질 수 있어서).
            if (!available) EnsureCutStump();
            foreach (var r in _renderers) r.enabled = available;
            foreach (var c in _colliders) c.enabled = available;
            var stump = StumpVisual;
            if (stump != null) stump.SetActive(!available && !DugHere());
        }

        private GameObject StumpVisual => _cutStump != null ? _cutStump : _depletedVisual;

        private void EnsureCutStump()
        {
            if (_cutStumpTried || !_stumpFromModel || !RequiresChop) return;
            _cutStumpTried = true;
            var sources = StumpSources();
            if (sources.Count == 0) return;
            // 땅에 묻힌 나무는 모델 맨 아래가 기준점보다 낮을 수 있으므로, 기준점과 모델 맨 아래 중 높은 쪽에서 잰다.
            float bottom = float.PositiveInfinity;
            foreach (var r in sources) bottom = Mathf.Min(bottom, r.bounds.min.y);
            float ground = Mathf.Max(transform.position.y, bottom);
            _cutStump = TreeStumpBuilder.Build(transform, sources, ground + _stumpHeight);
        }

        // 가장 자세한 모양(LOD0)만 자른다. 멀리서 쓰는 낮은 LOD·빌보드는 겹쳐 보이므로 쓰지 않는다.
        private List<Renderer> StumpSources()
        {
            var sources = new List<Renderer>();
            var lodGroup = GetComponentInChildren<LODGroup>(true);
            if (lodGroup != null)
            {
                var lods = lodGroup.GetLODs();
                if (lods.Length > 0)
                    foreach (var r in lods[0].renderers)
                        if (r != null && !IsDepletedPart(r.transform)) sources.Add(r);
            }
            if (sources.Count == 0) sources.AddRange(_renderers);
            return sources;
        }
    }
}
