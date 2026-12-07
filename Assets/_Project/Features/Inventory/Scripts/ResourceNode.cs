using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 나무·바위·돌무더기·천 꾸러미처럼 재료를 얻는 곳(C-01). 다 쓰면 숨겼다가 다시 나타납니다.
    /// 나무(돌도끼)와 바위(돌곡괭이)는 도구를 들고 캐야 하고(_chopSeconds), 나머지는 바로 줍습니다.
    /// 다시 나타나는 때: 섬 시간(WorldClock)이 돌고 있으면 다음 날 아침(그날 아침 이벤트 때 한꺼번에),
    /// 낮밤이 없는 테스트 씬에서는 _respawnSeconds 뒤.
    /// </summary>
    public class ResourceNode : MonoBehaviour
    {
        private static readonly List<ResourceNode> Nodes = new List<ResourceNode>();
        [SerializeField] private ResourceType _type;
        [SerializeField, Min(1)] private int _amount = 1;
        [SerializeField, Min(0)] private float _chopSeconds;
        [Tooltip("낮밤이 없는 씬에서 다시 나타나기까지 걸리는 시간(초)")]
        [SerializeField, Min(0)] private float _respawnSeconds = 10f;
        [Tooltip("섬 시간이 돌고 있으면 다음 날 아침에 다시 나타납니다(기획: 하루 단위 재생성). 끄면 늘 _respawnSeconds를 씁니다.")]
        [SerializeField] private bool _regrowNextMorning = true;
        // 나무를 베면 남는 그루터기. 없으면 아무것도 남기지 않습니다.
        [SerializeField] private GameObject _depletedVisual;
        [SerializeField, Min(.1f)] private float _interactRadius = .6f;
        private Renderer[] _renderers;
        private Collider[] _colliders;
        private float _chopProgress;
        private bool _depleted;
        private float _respawnAt = -1f;
        private int _regrowDay;

        public static IReadOnlyList<ResourceNode> All => Nodes;
        public ResourceType Type => _type;
        public int Amount => _amount;
        public bool RequiresChop => _chopSeconds > 0f;
        public float ChopSeconds => _chopSeconds;
        public float ChopProgress => _chopProgress;
        public bool Available => !_depleted;
        public float InteractRadius => _interactRadius;

        /// <summary>캐는 데 손에 들어야 하는 도구. 나무는 돌도끼, 그 밖에 캐야 하는 것(바위)은 돌곡괭이.</summary>
        public ResourceType RequiredTool => _type == ResourceType.Wood ? ResourceType.StoneAxe : ResourceType.StonePickaxe;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => Nodes.Clear();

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
            if (_depletedVisual != null) _depletedVisual.SetActive(false);
        }

        private bool IsDepletedPart(Transform t) => _depletedVisual != null && t.IsChildOf(_depletedVisual.transform);

        private void OnEnable()
        {
            Nodes.Add(this);
            WorldClock.MorningStarted += OnMorning;
        }

        private void OnDisable()
        {
            Nodes.Remove(this);
            WorldClock.MorningStarted -= OnMorning;
        }

        private void Update()
        {
            if (_depleted && _respawnAt >= 0f && Time.time >= _respawnAt) SetAvailable(true);
        }

        // 섬 시간 기준 재생성: 캔 날보다 뒤의 아침이 오면 다시 나타납니다.
        // 채집물은 아직 네트워크 오브젝트가 아니라 컴퓨터마다 따로 돕니다. 채집이 호스트 판정으로 옮겨질 때 여기서 IsAuthority를 확인합니다.
        private void OnMorning(int day)
        {
            if (_depleted && _respawnAt < 0f && day >= _regrowDay) SetAvailable(true);
        }

        /// <summary>도끼질·곡괭이질을 진행하고, 다 캐면 true를 돌려줍니다.</summary>
        public bool AdvanceChop(float seconds)
        {
            if (!Available || !RequiresChop) return false;
            _chopProgress = Mathf.Min(1f, _chopProgress + seconds / _chopSeconds);
            return _chopProgress >= 1f;
        }

        /// <summary>재료를 내주고 사라집니다. 얻은 개수를 돌려줍니다.</summary>
        public int Harvest()
        {
            if (!Available) return 0;
            SetAvailable(false);
            return _amount;
        }

        public float DistanceTo(Vector3 position)
        {
            Vector3 delta = position - transform.position;
            return Mathf.Max(0f, new Vector2(delta.x, delta.z).magnitude - _interactRadius);
        }

        private void SetAvailable(bool available)
        {
            _depleted = !available;
            _respawnAt = -1f;
            if (!available)
            {
                if (_regrowNextMorning && WorldClock.Running) _regrowDay = WorldClock.Day + 1;
                else _respawnAt = Time.time + _respawnSeconds;
            }
            _chopProgress = 0f;
            foreach (var r in _renderers) r.enabled = available;
            foreach (var c in _colliders) c.enabled = available;
            if (_depletedVisual != null) _depletedVisual.SetActive(!available);
        }
    }
}
