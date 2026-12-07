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
        [SerializeField] private ResourceType _type;
        [SerializeField, Min(1)] private int _amount = 1;
        [SerializeField, Min(0)] private float _chopSeconds;
        [SerializeField, Min(0)] private float _respawnSeconds = 10f;
        // 나무를 베면 남는 그루터기. 없으면 아무것도 남기지 않습니다.
        [SerializeField] private GameObject _depletedVisual;
        [SerializeField, Min(.1f)] private float _interactRadius = .6f;
        private Renderer[] _renderers;
        private Collider[] _colliders;
        private float _chopProgress;
        private float _respawnAt = -1f;

        public static IReadOnlyList<ResourceNode> All => Nodes;

        /// <summary>
        /// 이 PC에서 누가 캤을 때(Harvest). 멀티에서는 이 소식을 다른 PC에 보내 같은 채집물을 숨긴다.
        /// 다른 PC가 캔 것을 적용할 때(<see cref="ApplyRemoteHarvest"/>)는 오지 않는다.
        /// </summary>
        public static event System.Action<ResourceNode> Harvested;
        public ResourceType Type => _type;
        public int Amount => _amount;
        public bool RequiresChop => _chopSeconds > 0f;
        public float ChopSeconds => _chopSeconds;
        public float ChopProgress => _chopProgress;
        public bool Available => _respawnAt < 0f;
        /// <summary>다시 나타날 때까지 남은 시간(초). 있으면 0.</summary>
        public float RespawnRemaining => Available ? 0f : Mathf.Max(0f, _respawnAt - Time.time);
        public float InteractRadius => _interactRadius;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry()
        {
            Nodes.Clear();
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
            if (_depletedVisual != null) _depletedVisual.SetActive(false);
        }

        private bool IsDepletedPart(Transform t) => _depletedVisual != null && t.IsChildOf(_depletedVisual.transform);

        private void OnEnable() => Nodes.Add(this);
        private void OnDisable() => Nodes.Remove(this);

        private void Update()
        {
            if (_respawnAt >= 0f && Time.time >= _respawnAt) SetAvailable(true);
        }

        /// <summary>도끼질을 진행하고, 다 베면 true를 돌려줍니다.</summary>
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

        public float DistanceTo(Vector3 position)
        {
            Vector3 delta = position - transform.position;
            return Mathf.Max(0f, new Vector2(delta.x, delta.z).magnitude - _interactRadius);
        }

        private void SetAvailable(bool available)
        {
            _respawnAt = available ? -1f : Time.time + _respawnSeconds;
            _chopProgress = 0f;
            foreach (var r in _renderers) r.enabled = available;
            foreach (var c in _colliders) c.enabled = available;
            if (_depletedVisual != null) _depletedVisual.SetActive(!available);
        }
    }
}
