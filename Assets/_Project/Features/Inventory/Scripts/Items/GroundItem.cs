using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 바닥에 떨어진 재료(기획서 5장 채집·줍기). 채집하거나 가방에서 버리면 생깁니다.
    /// 튀어 올랐다 땅에 떨어지고, 아무도 줍지 않으면 3분 뒤 사라집니다(죽어서 쏟은 가방은 5분). 가까이 있어도 합치지 않습니다.
    /// 누운 뒤에도 가끔 발밑을 살펴, 받치던 것(땅·판자·바위·통나무)이 없어지면 다시 떨어집니다(12-17).
    /// 깊은 물에서는 가라앉지 않고 수면에 떠 있습니다(12-28).
    /// 줍기는 ResourceGatherer가 반경 2m 안의 것을 자동으로 끌어당겨 가방에 넣습니다(12-21).
    /// 손에 드는 모델(나무는 바닥용 토막, <see cref="GroundItemLook"/>)을 땅 기울기대로 눕혀 보여 주고, 모델이 없으면 재료 색의 기본 도형으로 보여 줍니다.
    /// 풀에 묻히지 않게 작은 것은 최소 크기로 키우고, 땅에 닿으면 누운 채 멈춰 있습니다(12-28, 떠서 도는 것은 뺌). 보이는 모양만 바뀌고 줍기 거리·저장 위치는 그대로입니다.
    /// </summary>
    public class GroundItem : MonoBehaviour
    {
        private static readonly List<GroundItem> Items = new List<GroundItem>();
        private const float LifeSeconds = 180;
        private const float Gravity = 14, Bounce = .3f;
        // 줍힐 때 플레이어에게 날아가는 시간(초).
        private const float FlySeconds = .18f;
        // 가장 긴 쪽이 MinVisualSize(m)보다 작으면 거기까지 키운다. 열매처럼 아주 작은 것이 어색해지지 않게 MaxEnlarge배까지만.
        private const float MinVisualSize = .35f, MaxEnlarge = 3f;
        // 땅에 닿은 뒤 저절로 주워지기까지(초, 12-28 사용자: GDD의 1초는 늦게 느껴져 줄임).
        private const float SettleSeconds = .25f;
        // 이보다 가파른 면(법선의 위쪽 성분)에는 기울여 눕히지 않는다. 벽에 스친 순간 세로로 서 보이지 않게.
        private const float LieMinUp = .5f;
        // 받침을 살피는 간격(초), 이보다(m) 아래에 닿는 것이 없으면 떨어진다, 다시 떨어질 바닥을 찾는 깊이(m).
        private const float SupportEvery = .4f, SupportGap = .12f, FallReach = 80f;
        private static readonly int GroundMask = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);

        private Vector3 _velocity;
        // 보이는 모양의 뿌리. 크기를 키우는 것은 이쪽에만 한다.
        private Transform _visual;
        // 누운 자리의 기울기. 모양을 다시 만들어도(개수·종류가 바뀜) 그대로 입힌다.
        private Quaternion _lie = Quaternion.identity;
        private bool _landed;
        private float _landedAt;
        private float _nextSupport;
        private float _dieAt;
        private Transform _flyTo;
        private float _flyTime;
        private Vector3 _flyFrom;
        private object _blockedFor;
        private float _blockedAt;

        public static IReadOnlyList<GroundItem> All => Items;

        /// <summary>새 바닥 아이템이 생겼을 때(재료·튀어나가는 속도). 멀티에서는 다른 PC에도 같은 아이템을 만든다.</summary>
        public static event System.Action<GroundItem, Vector3> Spawned;

        /// <summary>
        /// 줍기 허락. 없으면(싱글) 바로 줍는다. 있으면 true일 때만 바로 줍고, false면 허락(<see cref="GrantPickup"/>)을 기다린다.
        /// 멀티에서 두 사람이 같은 아이템을 동시에 주워 재료가 늘어나지 않게 방장이 먼저 집은 사람을 정하려고 둔다.
        /// </summary>
        public static System.Func<GroundItem, bool> PickupGate;

        /// <summary>
        /// 코코넛 깨기 허락(12-21). 없으면(싱글) 바로 깬다. 있으면 true일 때만 바로 깨고, false면 방장의 답을 기다린다:
        /// 두 사람이 같은 코코넛을 함께 깨거나, 한 사람이 깨는 사이 다른 사람이 주워 늘어나지 않게.
        /// </summary>
        public static System.Func<GroundItem, bool> CrackGate;

        /// <summary>멀티에서 PC끼리 같은 아이템을 가리키는 번호. 0이면 이 PC에만 있는 것.</summary>
        public long NetId { get; set; }

        /// <summary>방장만 씀: 가방에서 이것을 버린 사람의 접속 번호. 버린 것이 아니면 -1. 옆에 다른 사람이 있으면 그 사람에게 먼저 준다.</summary>
        public int DroppedBy { get; set; } = -1;

        /// <summary>
        /// 흙에 덮여 사라질 때 멀티 동기화가 거는 문(12-22). true면 방장이 정하므로 여기서 지우지 않고 기다린다. 혼자면 false나 null.
        /// 아이템 자리가 PC마다 조금 달라 각자 지우면 한쪽에만 남을 수 있다.
        /// </summary>
        public static System.Func<GroundItem, bool> BuryGate;

        /// <summary>멀티: 아침에 상하는 것을 방장이 정해 알려 준다(LocalWorldSync). 각자 바꾸면 막 생긴 것의 종류가 PC마다 어긋날 수 있다.</summary>
        public static bool SpoiledByHost { get; set; }

        /// <summary>섬의 물(IslandField가 넣는다). 없으면 물이 없는 것으로 본다.</summary>
        public static System.Func<IWaterMap> Water;

        // 이보다(m) 깊은 물에서는 가라앉지 않고 수면에 뜬다(12-28 사용자, 무엇이든). 물속에서 떠오르는 빠르기(m/s), 수면에서 이만큼 아래까지는 뜬 것으로 본다.
        private const float FloatDepth = .3f, FloatRise = 2.5f, FloatSlack = .1f;
        // 떠서 천천히 흔들리는 높이(m)와 빠르기.
        private const float BobHeight = .03f, BobSpeed = 1.6f;
        private bool _floating;

        // 땅이 이만큼(m)보다 많이 올라와 덮이면 사라진다. 그보다 얕으면(쌓은 흙의 비탈 끝) 위로 올린다.
        private const float BuryDepth = .15f;
        // 방장 답을 기다리는 시간(초). 방장 쪽에서는 안 묻혔으면 답이 없으므로 그 뒤 위로 올린다.
        private const float BuryWait = 1f;
        private int _seenDigs;
        private float _buriedSince = -1f;

        // 줍기 허락을 기다리는 사람과 기다림을 그만둘 시각.
        private Transform _pendingPicker;
        private float _pendingUntil;
        public ResourceType Type { get; private set; }
        public int Amount { get; private set; }
        /// <summary>남은 내구도. 닳지 않는 아이템은 0.</summary>
        public int Durability { get; private set; }
        public bool Flying => _flyTo != null;
        // 날아가는 중이 아니고, 땅에 닿은 뒤에만 줍는다(튀어나오는 중에 바로 빨려 들지 않게).
        public bool Ready => _landed && !Flying;

        /// <summary>땅에 닿고 잠깐(SettleSeconds) 지났는지. 자동으로 줍는 것은 이때부터다.</summary>
        public bool Settled => Ready && Time.time - _landedAt >= SettleSeconds;

        /// <summary>사라질 때까지 남은 시간(초). 늦게 들어온 사람에게 같은 시각에 사라지도록 넘겨준다.</summary>
        public float RemainingLife => Mathf.Max(0, _dieAt - Time.time);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry()
        {
            Items.Clear();
            Spawned = null;
            PickupGate = null;
            CrackGate = null;
            BuryGate = null;
            SpoiledByHost = false;
            Water = null;
        }

        /// <summary>amount개를 한 칸에 쌓이는 만큼씩 나눠 놓는다. 한 묶음이 한 칸보다 크면 통째로 들어가지 않아 주울 수 없다.</summary>
        public static void SpawnStacks(ResourceType type, int amount, Vector3 at, float lifeSeconds = LifeSeconds, int durability = 0)
        {
            int stack = Mathf.Max(1, ResourceTypeNames.StackLimit(type, amount));
            for (; amount > 0; amount -= stack) Spawn(type, Mathf.Min(amount, stack), at, Vector3.up * 2, lifeSeconds: lifeSeconds, durability: durability);
        }

        /// <summary>묶음의 개수를 바꾼다(코코넛을 하나 깸). 0이면 없앤다.</summary>
        public void SetAmount(int amount)
        {
            if (amount <= 0)
            {
                // 지우는 것은 프레임 끝이라, 그 사이에 줍거나 또 깨지 못하게 먼저 끈다.
                gameObject.SetActive(false);
                Destroy(gameObject);
                return;
            }
            if (amount == Amount) return;
            Amount = amount;
            if (_visual != null) Destroy(_visual.gameObject);
            BuildVisual(amount);
        }

        /// <summary>날고기·날생선이면 상한 음식으로 바꾼다. 바뀌었으면 true. 남은 시간과 자리는 그대로다.</summary>
        public bool Spoil()
        {
            if (!Spoilage.Spoils(Type)) return false;
            Type = Spoilage.After(Type);
            name = "Ground_" + Type;
            if (_visual != null) Destroy(_visual.gameObject);
            BuildVisual(Amount);
            return true;
        }

        private void OnMorning()
        {
            if (!SpoiledByHost) Spoil();
        }

        /// <summary>at에서 튀어나오는 재료를 만듭니다. blockedFor가 있으면 그 사람에게는 잠깐 자동으로 줍히지 않습니다(내가 버린 것, <see cref="BlockFor"/>).</summary>
        public static GroundItem Spawn(ResourceType type, int amount, Vector3 at, Vector3 velocity, object blockedFor = null,
            float lifeSeconds = LifeSeconds, int durability = 0)
        {
            var go = new GameObject("Ground_" + type);
            go.transform.position = at;
            var item = go.AddComponent<GroundItem>();
            item.Type = type;
            item.Amount = amount;
            item.Durability = ItemDurability.Normalize(type, durability);
            item._velocity = velocity;
            item._dieAt = Time.time + lifeSeconds;
            item.BlockFor(blockedFor);
            item._seenDigs = DigCount;

            item.BuildVisual(amount);
            Spawned?.Invoke(item, velocity);
            return item;
        }

        /// <summary>
        /// 다른 PC에서 생긴 아이템을 이 PC에도 만든다(Spawned는 부르지 않음).
        /// lifeSeconds: 원래 PC에서 남은 시간. 늦게 들어온 사람에게 새로 3분을 주면 방장 PC에서는 이미 사라진 것을
        /// 계속 주우려 하게 되어서, 남은 시간을 받아 같은 때 사라지게 한다. 0 이하면 기본 시간.
        /// </summary>
        public static GroundItem SpawnRemote(long netId, ResourceType type, int amount, Vector3 at, Vector3 velocity, float lifeSeconds = 0, int durability = 0)
        {
            var handler = Spawned;
            Spawned = null;
            try
            {
                var item = Spawn(type, amount, at, velocity, lifeSeconds: lifeSeconds > 0 ? lifeSeconds : LifeSeconds, durability: durability);
                item.NetId = netId;
                return item;
            }
            finally
            {
                Spawned = handler;
            }
        }

        /// <summary>
        /// picker가 이 아이템을 주우려 한다. 허락이 필요 없으면 바로 날아가기 시작하고 true.
        /// 허락을 기다리는 중이면 false(ResourceGatherer가 다음 프레임에 다시 묻지 않게 Pending이 true가 됨).
        /// </summary>
        public bool TryBeginPickup(Transform picker)
        {
            if (Flying) return false;
            if (Pending) return false;
            if (PickupGate == null || PickupGate(this))
            {
                FlyTo(picker);
                return true;
            }
            _pendingPicker = picker;
            _pendingUntil = Time.time + 1.5f;
            return false;
        }

        /// <summary>허락을 기다리는 중(답이 1.5초 안에 안 오면 다시 물을 수 있음).</summary>
        public bool Pending => _pendingPicker != null && Time.time < _pendingUntil;

        /// <summary>방장이 이 PC가 줍도록 허락했다. 기다리던 사람에게 날아간다. 기다리던 사람이 없으면 fallback에게.</summary>
        public void GrantPickup(Transform fallback)
        {
            var to = _pendingPicker != null ? _pendingPicker : fallback;
            _pendingPicker = null;
            if (to != null && !Flying) FlyTo(to);
        }

        /// <summary>picker가 방금 버린 것인지. 그동안은 자동으로 줍지 않는다(E로는 주울 수 있다).</summary>
        public bool BlockedFor(object picker) => _blockedFor != null && picker == _blockedFor;

        /// <summary>
        /// picker가 자동으로 줍지 못하게 한다. 버리자마자 도로 들어오지 않고 옆 사람이 먼저 줍게 하려는 것이라, 잠깐 뒤나 멀어지면 푼다(<see cref="Unblock"/>, ResourceGatherer).
        /// 멀티에서 내가 버린 것을 방장이 대신 만들어 보내 주면(방장 판정) 내 PC의 사본에는 Spawn의 blockedFor가 없어서, 받은 뒤 이걸로 막는다.
        /// </summary>
        public void BlockFor(object picker)
        {
            _blockedFor = picker;
            _blockedAt = Time.time;
        }

        /// <summary>막은 뒤 지난 시간(초).</summary>
        public float BlockedSeconds => Time.time - _blockedAt;

        /// <summary>버린 사람도 이제 자동으로 줍는다.</summary>
        public void Unblock() => _blockedFor = null;

        /// <summary>target 쪽으로 날아가기 시작합니다. 도착하면 Arrived가 true.</summary>
        public void FlyTo(Transform target)
        {
            _flyTo = target;
            _flyFrom = transform.position;
            _flyTime = 0;
        }

        public bool Arrived => Flying && _flyTime >= FlySeconds;

        private void OnEnable()
        {
            Items.Add(this);
            WorldMorning.Came += OnMorning;
        }

        private void OnDisable()
        {
            Items.Remove(this);
            WorldMorning.Came -= OnMorning;
        }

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
            // 줍기 허락을 기다리는 사이에 사라지면, 방장이 허락한 것을 받지 못하고 잃는다.
            if (Time.time >= _dieAt && !Pending)
            {
                Destroy(gameObject);
                return;
            }
            // 땅이 바뀌었으면 다음 살핌을 기다리지 않고 바로 본다. 튀는 중에 묻히면 땅 밑으로 끝없이 떨어지므로 그때도 본다.
            if (_seenDigs != DigCount)
            {
                _seenDigs = DigCount;
                if (Buried()) return;
            }
            if (_landed)
            {
                if (Time.time >= _nextSupport) CheckSupport();
                if (_floating && _visual != null)
                    _visual.localPosition = Vector3.up * (Mathf.Sin(Time.time * BobSpeed + transform.position.x + transform.position.z) * BobHeight);
                return;
            }
            bool overWater = TryWater(out float water);
            // 물속에서는(잠수해서 버린 것, 물에 잠겨 있던 것) 떨어지지 않고 떠오른다.
            if (overWater && transform.position.y <= water)
            {
                var up = transform.position;
                up.y = Mathf.MoveTowards(up.y, water, FloatRise * dt);
                transform.position = up;
                if (up.y >= water) Float();
                return;
            }
            _velocity += Vector3.down * Gravity * dt;
            var step = _velocity * dt;
            var from = transform.position + Vector3.up * .05f;
            if (_velocity.y < 0 && Physics.Raycast(from, step.normalized, out var hit, step.magnitude + .05f, GroundMask, QueryTriggerInteraction.Ignore)
                && (!overWater || hit.point.y > water - FloatSlack))
            {
                transform.position = hit.point;
                // 한 번만 살짝 튀고 멈춘다.
                if (_velocity.y < -2.5f) _velocity = new Vector3(_velocity.x * .5f, -_velocity.y * Bounce, _velocity.z * .5f);
                else
                {
                    Lie(hit.normal);
                    Land();
                }
                return;
            }
            transform.position += step;
            if (overWater && transform.position.y <= water)
            {
                transform.position = new Vector3(transform.position.x, water, transform.position.z);
                Float();
                return;
            }
            // 땅 밑으로 빠졌거나 바다로 떨어지면 거기서 멈춘다.
            if (transform.position.y < -20) Land();
        }

        private void Land()
        {
            _landed = true;
            _landedAt = Time.time;
        }

        // 비탈과 바위에서 긴 토막의 한쪽 끝이 묻히고 반대쪽이 뜨지 않게 보이는 모양만 면을 따라 기울인다. 줍는 자리는 그대로다.
        private void Lie(Vector3 normal)
        {
            _lie = normal.y >= LieMinUp ? Quaternion.FromToRotation(Vector3.up, normal) : Quaternion.identity;
            if (_visual != null) _visual.localRotation = _lie;
        }

        private void Float()
        {
            _floating = true;
            Lie(Vector3.up);
            Land();
        }

        // 받치던 것이 없어졌거나 물에 잠겼다. 다시 떨어지거나 떠오른다.
        private void Unland()
        {
            _landed = _floating = false;
            _velocity = Vector3.zero;
            if (_visual != null) _visual.localPosition = Vector3.zero;
        }

        // 이 자리가 뜰 만큼 깊은 물이면 수면 높이. 연못·강을 먼저 본다(바다보다 낮은 바닥의 연못도 수면은 따로다).
        private bool TryWater(out float surface)
        {
            surface = 0f;
            var map = Water?.Invoke();
            if (map == null) return false;
            var at = transform.position;
            return (map.TryGetPondColumn(at, out surface, out float depth) || map.TryGetWaterColumn(at, out surface, out depth)) && depth > FloatDepth;
        }

        private static int DigCount => TerrainDig.Current?.Digs?.Count ?? 0;

        // 쌓은 흙에 묻혔으면 없애거나(깊음) 위로 올리고(얕음) true.
        private bool Buried()
        {
            if (!TerrainDig.TryBuried(transform.position, out float surface))
            {
                _buriedSince = -1f;
                return false;
            }
            if (surface - transform.position.y > BuryDepth)
            {
                if (BuryGate == null || !BuryGate(this))
                {
                    gameObject.SetActive(false);
                    Destroy(gameObject);
                    return true;
                }
                if (_buriedSince < 0) _buriedSince = Time.time;
                if (Time.time - _buriedSince < BuryWait)
                {
                    // 기다리는 동안 더 떨어지지 않게 멈춰 둔다.
                    if (!_landed) Land();
                    return true;
                }
            }
            _buriedSince = -1f;
            transform.position = new Vector3(transform.position.x, surface, transform.position.z);
            return true;
        }

        // 물리 몸체(Rigidbody)를 쓰지 않는 까닭: 굴러간 자리가 PC마다 달라져 멀티에서 줍는 자리가 어긋난다. 곧장 아래로만 떨어뜨린다.
        private void CheckSupport()
        {
            // 한꺼번에 떨어진 아이템들이 같은 프레임에 몰리지 않게 조금씩 어긋나게 한다.
            _nextSupport = Time.time + SupportEvery * Random.Range(.8f, 1.2f);
            if (Buried()) return;
            if (TryWater(out float water) && transform.position.y <= water + FloatSlack)
            {
                // 물에 잠겨 있으면(저장본에서 가라앉아 있던 것) 떠오르게 한다.
                if (transform.position.y < water - FloatSlack) Unland();
                return;
            }
            var from = transform.position + Vector3.up * .1f;
            // 아래에 바닥이 전혀 없으면(땅에 묻혔거나 섬이 아직 없음) 끝없이 떨어지므로 그대로 둔다.
            if (!Physics.Raycast(from, Vector3.down, out var hit, FallReach, GroundMask, QueryTriggerInteraction.Ignore)) return;
            if (hit.distance <= .1f + SupportGap)
            {
                _floating = false;
                Lie(hit.normal);
                return;
            }
            Unland();
        }

        private void BuildVisual(int amount)
        {
            _visual = new GameObject("Visual").transform;
            _visual.SetParent(transform, false);
            BuildShape();
            bool sized = GroundItemLook.TrySize(Type, out float size);
            // 버린 묶음(여러 개)은 조금 크게 보인다. 크기를 정해 둔 재료는 몇 개든 그 크기다(12-29 사용자).
            float grow = amount > 1 && !sized ? 1 + Mathf.Min(1, amount / 20f) * .6f : 1f;
            if (TryLocalBox(_visual, out var box))
            {
                float longest = Mathf.Max(box.size.x, box.size.y, box.size.z);
                if (longest > 0) grow *= sized ? Mathf.Min(size / longest, MaxEnlarge) : Mathf.Clamp(MinVisualSize / longest, 1, MaxEnlarge);
            }
            _visual.localScale = Vector3.one * grow;
            _visual.localRotation = _lie;
        }

        private void BuildShape()
        {
            if (BuildModel() || BuildAnimal()) return;
            if (Type == ResourceType.Banana)
            {
                BananaModel.Hand(_visual);
                return;
            }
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
                case ResourceType.Soil: shape = PrimitiveType.Sphere; size = new Vector3(.34f, .18f, .3f); break;
                case ResourceType.Carrot: shape = PrimitiveType.Sphere; size = new Vector3(.09f, .09f, .24f); break;
                case ResourceType.Tomato: shape = PrimitiveType.Sphere; size = Vector3.one * .14f; break;
                case ResourceType.Potato: shape = PrimitiveType.Sphere; size = new Vector3(.13f, .11f, .18f); break;
                case ResourceType.CarrotSeed:
                case ResourceType.TomatoSeed:
                case ResourceType.PotatoSeed: shape = PrimitiveType.Sphere; size = new Vector3(.1f, .06f, .1f); break;
                case ResourceType.Lasso: shape = PrimitiveType.Sphere; size = new Vector3(.36f, .07f, .36f); break;
                case ResourceType.CaughtRabbit:
                case ResourceType.CaughtChicken:
                case ResourceType.CaughtDeer: shape = PrimitiveType.Cube; size = new Vector3(.4f, .3f, .55f); break;
                default: shape = PrimitiveType.Cube; size = Vector3.one * .15f; break;
            }
            var body = RuntimeMaterials.CreatePrimitive(shape);
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(_visual, false);
            body.transform.localScale = size;
            body.transform.localPosition = Vector3.up * size.y * (shape == PrimitiveType.Cylinder ? 1 : .5f);
            body.transform.localRotation = shape == PrimitiveType.Cylinder ? Quaternion.Euler(90, Random.Range(0f, 180f), 0) : Quaternion.Euler(0, Random.Range(0f, 360f), 0);
            if (shape == PrimitiveType.Cylinder) body.transform.localPosition = Vector3.up * size.x * .5f;
            body.GetComponent<Renderer>().material.color = color;
        }

        // 잡은 동물(12-29)은 옆으로 뉘인 그 동물 모습으로 보인다. 섬이 아직 준비되지 않았으면 false(임시 도형).
        private bool BuildAnimal()
        {
            if (!Crops.IsCaughtAnimal(Type)) return false;
            var figure = Livestock.Yard?.Figure(Type);
            if (figure == null) return false;
            foreach (var collider in figure.GetComponentsInChildren<Collider>()) Destroy(collider);
            var holder = new GameObject("Animal").transform;
            holder.SetParent(_visual, false);
            figure.transform.SetParent(holder, false);
            figure.transform.localRotation = Quaternion.Euler(0, 0, 90);
            // 뼈로 움직이는 모델이라 메시 상자(TryLocalBox) 대신 렌더러가 차지한 자리를 보고 바닥에 붙인다.
            var renderers = figure.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return true;
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            figure.transform.position += holder.position - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            return true;
        }

        // 바닥용 모델(GroundItemLook)이나 손에 드는 모델(ItemHeldModels)이 있으면 그것을 바닥에 눕혀 놓는다. 없으면 false(위의 임시 도형).
        // 모델마다 가져오기 축이 달라서, 가장 얇은 축을 위로 세우고(눕힘) 가장 긴 축을 앞으로 둔 뒤 바닥에 붙인다.
        private bool BuildModel()
        {
            var prefab = GroundItemLook.Model(Type);
            bool own = prefab != null;
            if (!own)
            {
                var data = ItemHeldModels.Load();
                if (data == null || !data.TryGet(Type, out var entry) || entry.Prefab == null) return false;
                prefab = entry.Prefab;
            }

            var holder = new GameObject("Model").transform;
            holder.SetParent(_visual, false);
            var visual = Instantiate(prefab, holder, false).transform;
            if (own) GroundItemLook.Dress(visual.gameObject);
            else ItemHeldModels.Dress(visual.gameObject, Type);
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            // 줍기는 거리로 판정하므로 모델의 부딪힘은 끈다(플레이어가 걸려 넘어지지 않게).
            foreach (var collider in visual.GetComponentsInChildren<Collider>()) Destroy(collider);

            if (!TryLocalBox(holder, out var box))
            {
                Destroy(holder.gameObject);
                return false;
            }
            var size = box.size;
            int thin = size.x <= size.y && size.x <= size.z ? 0 : size.y <= size.z ? 1 : 2;
            int a1 = (thin + 1) % 3, a2 = (thin + 2) % 3;
            int length = size[a1] >= size[a2] ? a1 : a2;
            Vector3 up = Vector3.zero, forward = Vector3.zero;
            up[thin] = 1;
            forward[length] = 1;
            visual.localRotation = Quaternion.Inverse(Quaternion.LookRotation(forward, up));

            // 돌린 뒤 다시 재서, 한가운데를 원점 위에 두고 바닥면을 땅(y 0)에 붙인다.
            TryLocalBox(holder, out box);
            visual.localPosition = new Vector3(-box.center.x, -box.min.y, -box.center.z);
            holder.localRotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
            return true;
        }

        // root 기준 모든 메시를 감싸는 상자(메시 bounds 여덟 모서리로 어림).
        private static bool TryLocalBox(Transform root, out Bounds box)
        {
            bool any = false;
            box = new Bounds();
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                var b = mesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    var p = root.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    if (!any) box = new Bounds(p, Vector3.zero);
                    else box.Encapsulate(p);
                    any = true;
                }
            }
            return any;
        }
    }
}
