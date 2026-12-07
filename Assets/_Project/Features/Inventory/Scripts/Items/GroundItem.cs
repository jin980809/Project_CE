using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 바닥에 떨어진 재료(기획서 5장 채집·줍기). 채집하거나 가방에서 버리면 생깁니다.
    /// 튀어 올랐다 땅에 떨어지고, 아무도 줍지 않으면 3분 뒤 사라집니다(죽어서 쏟은 가방은 5분). 가까이 있어도 합치지 않습니다.
    /// 줍기는 ResourceGatherer가 반경 2m 안의 것을 끌어당겨 가방에 넣습니다.
    /// 모델이 없어서 재료 색의 작은 기본 도형으로 보여 줍니다.
    /// </summary>
    public class GroundItem : MonoBehaviour
    {
        private static readonly List<GroundItem> Items = new List<GroundItem>();
        private const float LifeSeconds = 180;
        private const float Gravity = 14, Bounce = .3f;
        // 줍힐 때 플레이어에게 날아가는 시간(초).
        private const float FlySeconds = .18f;
        private static readonly int GroundMask = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);

        private Vector3 _velocity;
        private bool _landed;
        private float _dieAt;
        private Transform _flyTo;
        private float _flyTime;
        private Vector3 _flyFrom;
        private object _blockedFor;
        private float _blockedUntil;

        public static IReadOnlyList<GroundItem> All => Items;
        public ResourceType Type { get; private set; }
        public int Amount { get; private set; }
        public bool Flying => _flyTo != null;
        // 날아가는 중이 아니고, 땅에 닿은 뒤에만 줍는다(튀어나오는 중에 바로 빨려 들지 않게).
        public bool Ready => _landed && !Flying;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => Items.Clear();

        /// <summary>at에서 튀어나오는 재료를 만듭니다. blockedFor가 있으면 그 줍는 이가 blockSeconds 동안 줍지 못합니다(내가 버린 것).</summary>
        public static GroundItem Spawn(ResourceType type, int amount, Vector3 at, Vector3 velocity, object blockedFor = null, float blockSeconds = 0,
            float lifeSeconds = LifeSeconds)
        {
            var go = new GameObject("Ground_" + type);
            go.transform.position = at;
            var item = go.AddComponent<GroundItem>();
            item.Type = type;
            item.Amount = amount;
            item._velocity = velocity;
            item._dieAt = Time.time + lifeSeconds;
            item._blockedFor = blockedFor;
            item._blockedUntil = Time.time + blockSeconds;
            item.BuildVisual(amount);
            return item;
        }

        public bool BlockedFor(object picker) => picker == _blockedFor && Time.time < _blockedUntil;

        /// <summary>target 쪽으로 날아가기 시작합니다. 도착하면 Arrived가 true.</summary>
        public void FlyTo(Transform target)
        {
            _flyTo = target;
            _flyFrom = transform.position;
            _flyTime = 0;
        }

        public bool Arrived => Flying && _flyTime >= FlySeconds;

        private void OnEnable() => Items.Add(this);
        private void OnDisable() => Items.Remove(this);

        private void Update()
        {
            float dt = Time.deltaTime;
            if (Flying)
            {
                _flyTime += dt;
                float t = Mathf.Clamp01(_flyTime / FlySeconds);
                var to = _flyTo.position + Vector3.up * .9f;
                transform.position = Vector3.Lerp(_flyFrom, to, t * t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * .4f);
                transform.localScale = Vector3.one * Mathf.Lerp(1, .4f, t);
                return;
            }
            if (Time.time >= _dieAt)
            {
                Destroy(gameObject);
                return;
            }
            if (_landed) return;
            _velocity += Vector3.down * Gravity * dt;
            var step = _velocity * dt;
            var from = transform.position + Vector3.up * .05f;
            if (_velocity.y < 0 && Physics.Raycast(from, step.normalized, out var hit, step.magnitude + .05f, GroundMask, QueryTriggerInteraction.Ignore))
            {
                transform.position = hit.point;
                // 한 번만 살짝 튀고 멈춘다.
                if (_velocity.y < -2.5f) _velocity = new Vector3(_velocity.x * .5f, -_velocity.y * Bounce, _velocity.z * .5f);
                else _landed = true;
                return;
            }
            transform.position += step;
            // 땅 밑으로 빠졌거나 바다로 떨어지면 거기서 멈춘다.
            if (transform.position.y < -20) _landed = true;
        }

        private void BuildVisual(int amount)
        {
            PrimitiveType shape;
            Vector3 size;
            Color color = ItemColors.Of(Type);
            switch (Type)
            {
                case ResourceType.Wood: shape = PrimitiveType.Cylinder; size = new Vector3(.12f, .18f, .12f); break;
                case ResourceType.Stone: shape = PrimitiveType.Sphere; size = new Vector3(.2f, .15f, .18f); break;
                case ResourceType.Cloth: shape = PrimitiveType.Cube; size = new Vector3(.22f, .08f, .18f); break;
                case ResourceType.Herb: shape = PrimitiveType.Cube; size = new Vector3(.22f, .03f, .12f); break;
                case ResourceType.Berry:
                case ResourceType.PoisonBerry: shape = PrimitiveType.Sphere; size = Vector3.one * .1f; break;
                case ResourceType.Mushroom:
                case ResourceType.PoisonMushroom: shape = PrimitiveType.Sphere; size = new Vector3(.14f, .07f, .14f); break;
                default: shape = PrimitiveType.Cube; size = Vector3.one * .15f; break;
            }
            // 버린 묶음(여러 개)은 조금 크게 보인다.
            if (amount > 1) size *= 1 + Mathf.Min(1, amount / 20f) * .6f;
            var body = GameObject.CreatePrimitive(shape);
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(transform, false);
            body.transform.localScale = size;
            body.transform.localPosition = Vector3.up * size.y * (shape == PrimitiveType.Cylinder ? 1 : .5f);
            body.transform.localRotation = shape == PrimitiveType.Cylinder ? Quaternion.Euler(90, Random.Range(0f, 180f), 0) : Quaternion.Euler(0, Random.Range(0f, 360f), 0);
            if (shape == PrimitiveType.Cylinder) body.transform.localPosition = Vector3.up * size.x * .5f;
            body.GetComponent<Renderer>().material.color = color;
        }
    }
}
